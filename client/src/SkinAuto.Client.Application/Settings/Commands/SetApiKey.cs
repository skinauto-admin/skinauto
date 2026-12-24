using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Settings.Commands;

public sealed record SetApiKeyCommand(OperatorId Venue, string ApiKey);

public sealed class SetApiKeyHandler(
    ISecretStore secrets,
    IOperatorRegistry operators,
    ISteamSessionManager session,
    AccountCurrencySync currencySync)
{
    public async Task HandleAsync(SetApiKeyCommand command, CancellationToken cancellationToken = default)
    {
        var venue = operators.Get(command.Venue);
        await ValidateAsync(venue, command.ApiKey, cancellationToken);

        await secrets.SetAsync(SecretNames.OperatorSecret(command.Venue, SecretNames.ApiKeySlot), command.ApiKey, cancellationToken);

        currencySync.ClearCache();
        await currencySync.EnsureAsync(venue, cancellationToken);
    }

    private async Task ValidateAsync(IOperator venue, string apiKey, CancellationToken cancellationToken)
    {
        if (venue is not IOperatorAccount account)
        {
            throw new DomainException(new DomainError("This venue doesn't take an API key.", "apiKey"));
        }

        ulong? keySteamId;
        try
        {
            keySteamId = await account.ResolveOwnerSteamIdAsync(apiKey, cancellationToken);
        }
        catch
        {
            throw new DomainException(new DomainError(
                "Couldn't reach the market to verify your key. Check the key and your connection.", "apiKey"));
        }

        if (keySteamId is null)
        {
            throw new DomainException(new DomainError("This market API key is invalid.", "apiKey"));
        }

        ulong? sessionSteamId;
        try
        {
            sessionSteamId = await session.GetSteamIdAsync(cancellationToken);
        }
        catch
        {
            // A corrupt/unreadable stored refresh token can't identify the Steam account; skip the same-account
            // cross-check rather than failing a valid key with a 500. The broken session surfaces elsewhere.
            sessionSteamId = null;
        }

        if (sessionSteamId is not null && sessionSteamId != keySteamId)
        {
            throw new DomainException(new DomainError(
                "This market key belongs to a different Steam account than the one you're signed into.", "apiKey"));
        }
    }
}