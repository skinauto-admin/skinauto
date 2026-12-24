using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Commands;

// Accepting the terms is all it takes, because on this venue being switched on *is* the acknowledgement - there is no
// second flag to set, and so no way for the two to disagree.
public sealed class AcceptSteamTermsHandler(
    ISteamTradingConsent consent, IOperatorRegistry operators, GetOperatorHandler detail)
{
    public async Task<OperatorView> HandleAsync(CancellationToken cancellationToken = default)
    {
        await consent.AcceptAsync(cancellationToken);
        return await detail.HandleAsync(operators.Get(OperatorId.Steam), cancellationToken);
    }
}