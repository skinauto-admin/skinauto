using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Persistence;
using System.Globalization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Selling on the Steam Community Market. Four venue facts shape all of it.
//
// sellitem takes the seller's NET, so this is the one write in the venue that converts out of the gross the domain prices
// in. There is no reprice primitive: a price change is remove-then-list, and the relist raises a fresh mobile
// confirmation, which is why a move smaller than the hysteresis is refused rather than made. A sold listing leaves
// mylistings entirely, so sales are reported from history rather than from a listing status. And sellitem hands back no
// listing id, so the confirmation it demands has to be matched through mylistings - creator_id on a listing confirmation
// is the listing id, which restores the same unforgeable match trades get.
//
// ⚠ The row shapes this reads are unverified against a live listing (see SteamSellContracts). The Steam Market probes keep that
// verification as its own step; until it runs, treat every field name here as an assumption, not a measurement.
internal sealed class SteamListings(
    SteamMarketClient market,
    SteamMarketConfigStore settings,
    ISteamConfirmations confirmations,
    SelfHandledConfirmations selfHandled,
    ILogger<SteamListings> logger)
{
    public async Task<IReadOnlyList<SaleListing>> GetListingsAsync(
        IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken)
    {
        // Two account-wide requests however many items are in play: what is on sale, and what has sold since.
        var wanted = inPlay.Select(i => (SteamApps.Require(i.OperatorRef), i.MarketHashName)).ToHashSet();
        var listings = (await market.GetOwnListingsAsync(cancellationToken))
            .Where(l => wanted.Contains((l.AppId, l.MarketHashName)))
            // Status 1 is what the sell sweep reads as actively listed, and everything here is up on the market whatever
            // code Steam put on the row. Keyed on the asset id, since that is what a relist and the ledger both address.
            .Select(l => new SaleListing(l.AssetId, l.MarketHashName, l.Gross, 1, 0, SteamApps.Ref(l.AppId)))
            .ToList();

        foreach (var sale in await market.GetSalesAsync(cancellationToken))
        {
            if (wanted.Contains((sale.AppId, sale.MarketHashName)))
            {
                // Status 2 is what the sell sweep reads as sold. The gross, as everywhere: it is what the buyer paid and
                // what the listing was priced at, and the payout is derived for display rather than recorded here.
                listings.Add(new SaleListing(sale.ItemId, sale.MarketHashName, sale.Gross, 2, 0, SteamApps.Ref(sale.AppId), sale.OccurredAt));
            }
        }

        return listings;
    }

    public async Task ListAsync(IReadOnlyList<SaleAdd> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            await ListOneAsync(SteamApps.Require(item.OperatorRef), item.AssetId, item.Price, cancellationToken);
        }
    }

    // Steam's missing reprice, as the port's contract allows: remove, then list the same copy again at the new price. The
    // hysteresis is what keeps that affordable - each relist raises a mobile confirmation, so the threshold exists to stop
    // the bot buzzing the user's phone over noise rather than to save the two requests.
    public async Task<bool> RepriceAsync(ItemRef item, decimal price, CancellationToken cancellationToken)
    {
        var appId = SteamApps.Require(item.OperatorRef);
        var threshold = await ThresholdAsync(price, cancellationToken);
        // A copy still at its old price because Steam would not take the removal is a refusal the caller has to hear
        // about. One inside the hysteresis is not: that one is already where it should be.
        // Seen separately from settled because an own-listings read that comes back empty is not the same as a reprice
        // with nothing left to do: the caller only asks when it believes copies are listed, so no rows means the read
        // failed, and answering true there would arm the cooldown and bank a price no listing holds.
        var settled = true;
        var seen = false;
        foreach (var listing in await MineAsync(appId, item.MarketHashName, cancellationToken))
        {
            seen = true;
            if (Math.Abs(listing.Gross - price) < threshold)
            {
                logger.RepriceSkipped(item.MarketHashName, listing.Gross, price, threshold);
                continue;
            }

            // Only relist what actually came down. A removal Steam refused means the copy sold or is already gone, and
            // listing it again would be listing something we no longer own.
            if (await market.RemoveListingAsync(listing.ListingId, cancellationToken))
            {
                await ListOneAsync(appId, listing.AssetId, price, cancellationToken);
            }
            else
            {
                settled = false;
            }
        }

        return seen && settled;
    }

    public async Task RemoveAsync(ItemRef item, CancellationToken cancellationToken)
    {
        var appId = SteamApps.Require(item.OperatorRef);
        foreach (var listing in await MineAsync(appId, item.MarketHashName, cancellationToken))
        {
            await RemoveOneAsync(listing.ListingId, item.MarketHashName, cancellationToken);
        }
    }

    public async Task<int> RemoveAllAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken)
    {
        var wanted = inPlay.Select(i => (SteamApps.Require(i.OperatorRef), i.MarketHashName)).ToHashSet();
        var cleared = 0;
        foreach (var listing in await market.GetOwnListingsAsync(cancellationToken))
        {
            if (wanted.Contains((listing.AppId, listing.MarketHashName))
                && await RemoveOneAsync(listing.ListingId, listing.MarketHashName, cancellationToken))
            {
                cleared++;
            }
        }

        return cleared;
    }

    private async Task<bool> RemoveOneAsync(string listingId, string marketHashName, CancellationToken cancellationToken)
    {
        var removed = await market.RemoveListingAsync(listingId, cancellationToken);
        logger.ListingRemoved(marketHashName, listingId, removed);
        return removed;
    }

    private async Task ListOneAsync(int appId, long assetId, decimal gross, CancellationToken cancellationToken)
    {
        var wallet = await market.GetWalletAsync(cancellationToken)
            ?? throw new InvalidOperationException("Steam did not return a wallet, so a listing cannot be priced.");

        var net = Net(gross, wallet);
        if (net < wallet.MarketMinimumMinor)
        {
            logger.ListingBelowMinimum(assetId, gross, SteamUnits.ToMajor(wallet.MarketMinimumMinor));
            return;
        }

        using var writing = selfHandled.Writing();
        var response = await market.SellItemAsync(appId, assetId, net, cancellationToken);
        if (response.NeedsEmailConfirmation)
        {
            throw new InvalidOperationException(
                "This Steam account confirms by email, which cannot be automated. Move it to the mobile authenticator "
                + "before selling here.");
        }

        if (!response.Listed)
        {
            throw new InvalidOperationException(
                $"Steam refused to list asset {assetId}: {response.Message ?? "it gave no reason"}.");
        }

        logger.Listed(assetId, gross, SteamUnits.ToMajor(net));
        market.ForgetListings();

        if (response.RequiresConfirmation != 0 || response.NeedsMobileConfirmation)
        {
            await ConfirmAsync(assetId, cancellationToken);
        }
    }

    // The listing exists but is not published until confirmed, and sellitem told us nothing that identifies it - so it is
    // found by the asset we just listed, and then confirmed by the id Steam files that listing under. Fail-closed: an
    // unmatched confirmation is left for the user rather than approximated by headline or price.
    private async Task ConfirmAsync(long assetId, CancellationToken cancellationToken)
    {
        var asset = assetId.ToString(CultureInfo.InvariantCulture);
        var pending = await market.GetListingsToConfirmAsync(cancellationToken);
        if (pending.FirstOrDefault(l => l.Asset?.Id == asset)?.ListingId is not { Length: > 0 } listingId)
        {
            logger.ListingConfirmationNotFound(assetId);
            return;
        }

        // Claimed by listing id, because that is the creator_id the poller will see - it has no idea of the confirmation's
        // own id yet, and filing our own in-flight listing as "needs review" is what this prevents.
        selfHandled.Claim(listingId);
        try
        {
            if (await confirmations.FetchPendingAsync(cancellationToken) is not { } confs)
            {
                logger.ConfirmationsUnavailable(listingId);
                return;
            }

            // creator_id on a listing confirmation is the listing id, which makes this the same unforgeable match a trade
            // confirmation gets - not a heuristic.
            if (confs.FirstOrDefault(c => string.Equals(c.CreatorId, listingId, StringComparison.Ordinal)) is not { } conf)
            {
                logger.ListingConfirmationNotPending(listingId);
                return;
            }

            logger.ListingConfirmed(listingId, await confirmations.ConfirmAsync(conf, cancellationToken));
            market.ForgetListings();
        }
        finally
        {
            selfHandled.Release(listingId);
        }
    }

    // Re-read rather than trusting a ledger: the listing id a removal is addressed by only exists on Steam's side, and a
    // copy that sold since the last sweep must not be relisted from a stale row.
    private async Task<IReadOnlyList<SteamOwnListing>> MineAsync(
        int appId, string marketHashName, CancellationToken cancellationToken) =>
        [.. (await market.GetOwnListingsAsync(cancellationToken))
            .Where(l => l.AppId == appId && string.Equals(l.MarketHashName, marketHashName, StringComparison.Ordinal))];

    // Configurable, defaulting to 2% of the price being moved to, and never below one tick: below a tick there is no
    // different price to move to, so a smaller threshold would let the bot relist at the price it already has.
    private async Task<decimal> ThresholdAsync(decimal price, CancellationToken cancellationToken)
    {
        var wallet = await market.GetWalletAsync(cancellationToken);
        var tick = wallet?.PriceTick ?? 0.01m;
        var percent = await settings.RepriceHysteresisPercentAsync(cancellationToken);
        return Math.Max(price * percent / 100m, tick);
    }

    // Rounded UP to the wallet's increment, which is the opposite of the bid side and for the same reason: this is the
    // second rounding a sell goes through, and NetFrom of an on-tick gross is routinely off-tick (22400 gross is 19499
    // net on the measured wallet, because the fee is a staircase). Down would put the listing under the floor the rule
    // clamped it to; up overshoots the target by under a tick and cannot lose money. Whether Steam demands the increment
    // here at all is ⚠ unverified - rounding up is the choice that is harmless either way.
    private static long Net(decimal gross, SteamWallet wallet)
    {
        var increment = Math.Max(1, wallet.IncrementMinor);
        var net = new SteamFees(wallet).NetFrom(SteamUnits.ToMinor(gross));
        return (net + increment - 1) / increment * increment;
    }
}