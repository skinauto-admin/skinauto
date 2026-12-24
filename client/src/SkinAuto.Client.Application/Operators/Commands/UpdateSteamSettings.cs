using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Commands;

public sealed record UpdateSteamSettingsCommand(int PollIntervalSeconds);

// The interval is the whole of what this venue configures. Not the shared handler: that one also switches a venue on and
// off, and here being on is the acknowledgement rather than a setting - so there is no flag to send and none to ignore.
public sealed class UpdateSteamSettingsHandler(
    IOperatorRegistry operators, OperatorConfigs configs, GetOperatorHandler detail)
{
    public async Task<OperatorView> HandleAsync(
        UpdateSteamSettingsCommand command, CancellationToken cancellationToken = default)
    {
        var venue = operators.Get(OperatorId.Steam);
        var config = await configs.ForAsync(venue, cancellationToken);
        config.PollEvery(TimeSpan.FromSeconds(command.PollIntervalSeconds));
        await configs.SaveAsync(config, cancellationToken);
        return await detail.HandleAsync(venue, cancellationToken);
    }
}