using Microsoft.AspNetCore.Diagnostics;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Shell.ExceptionHandlers;

internal sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            DomainException => (StatusCodes.Status422UnprocessableEntity, "Unprocessable entity", exception.Message),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Bad request", "The request could not be parsed."),
            _ => (StatusCodes.Status500InternalServerError, "Internal error", "An unexpected error occurred."),
        };

        ProblemError[] errors = exception is DomainException domain
            ? [.. domain.Errors.Select(e => new ProblemError(e.Message, e.Field))]
            : [];

        if (status == StatusCodes.Status500InternalServerError)
        {
            Log.Unhandled(logger, exception);
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(
            new ProblemResponse { Title = title, Detail = detail, Errors = errors },
            cancellationToken);

        return true;
    }
}