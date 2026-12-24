using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Security;

internal static partial class ProtectedSecretStoreLog
{
    [LoggerMessage(EventId = 6401, Level = LogLevel.Warning, Message = "Secret {Name} cannot be decrypted on this machine; treating it as not set")]
    public static partial void Undecryptable(this ILogger logger, string name, Exception exception);
}