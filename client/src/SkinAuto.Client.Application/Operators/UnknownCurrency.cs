using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators;

// Why a market cannot price anything yet, said in that market's own terms. The old wording told everyone to save a key,
// which only market.com has: a Steam user was sent looking for a field that does not exist. The real condition is broader
// than a missing key either way - a market that is switched off, or whose balance could not be read, lands here too.
public static class UnknownCurrency
{
    public static string Explain(OperatorId venue) => venue == OperatorId.Steam
        ? "We could not read your Steam wallet, so we don't know which currency this market prices in. Switch Steam on and make sure it's signed in, then try again."
        : "We could not read your market.com balance, so we don't know which currency this market prices in. Save your API key and switch the market on, then try again.";
}