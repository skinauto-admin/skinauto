namespace SkinAuto.Client.Shell.ExceptionHandlers;

internal sealed partial class GlobalExceptionHandler
{
    private static partial class Log
    {
        [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Unhandled exception")]
        public static partial void Unhandled(ILogger logger, Exception exception);
    }
}