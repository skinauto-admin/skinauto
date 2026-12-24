using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Commands;

public sealed record UpdateOperatorSettingsCommand(
    OperatorId Operator, int PollIntervalSeconds, bool LiveFeedEnabled, bool Enabled);

// The fields every venue has, which is all a shared handler can honestly touch. A venue with settings of its own keeps
// them in its own table and writes them through its own endpoint.
public sealed class UpdateOperatorSettingsHandler(
    IOperatorRegistry operators, OperatorConfigs configs, GetOperatorHandler detail)
{
    public async Task<OperatorView> HandleAsync(UpdateOperatorSettingsCommand command, CancellationToken cancellationToken = default)
    {
        var venue = operators.Get(command.Operator);
        var config = await configs.ForAsync(venue, cancellationToken);

        config.PollEvery(TimeSpan.FromSeconds(command.PollIntervalSeconds));

        if (command.LiveFeedEnabled)
        {
            config.EnableLiveFeed();
        }
        else
        {
            config.DisableLiveFeed();
        }

        if (command.Enabled)
        {
            config.Enable();
        }
        else
        {
            config.Disable();
        }

        await configs.SaveAsync(config, cancellationToken);
        return await detail.HandleAsync(venue, cancellationToken);
    }
}