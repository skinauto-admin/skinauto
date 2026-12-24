using SkinAuto.Client.Application.Sending;

namespace SkinAuto.Client.Shell.Features.Sending.GetPendingConfirmations;

public sealed record PendingConfirmationResponse(
    string TradeOfferId,
    string? Headline,
    IReadOnlyList<string> Summary,
    string? Icon,
    DateTimeOffset? CreatedAt)
{
    public static PendingConfirmationResponse From(PendingConfirmation confirmation) =>
        new(confirmation.CreatorId, confirmation.Headline, confirmation.Summary ?? [], confirmation.Icon, confirmation.CreatedAt);
}