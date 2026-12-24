using DomainSettings = SkinAuto.Client.Domain.Settings;

namespace SkinAuto.Client.Application.Ports;

public interface ISettingsStore
{
    Task<DomainSettings> GetAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(DomainSettings settings, CancellationToken cancellationToken = default);
}