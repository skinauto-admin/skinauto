using System.Security.Cryptography;
using System.Text;

namespace SkinAuto.Client.Shell.Configuration;

internal static class LocalApiSecurityConfiguration
{
    public static WebApplication UseLocalApiSecret(this WebApplication app)
    {
        var secret = app.Services.GetRequiredService<SharedSecret>();

        app.Use(async (context, next) =>
        {
            // Browsers can't set headers on a WebSocket handshake, so the hub (and only the hub)
            // accepts the secret via ?s=. Keeping it off /api avoids leaking the secret into
            // request logs for ordinary API calls, which always send the header.
            var isHub = context.Request.Path.StartsWithSegments("/hub");
            var guarded = isHub || context.Request.Path.StartsWithSegments("/api");
            if (guarded && !HasValidSecret(context, secret.Value, allowQuery: isHub))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next();
        });

        return app;
    }

    private static bool HasValidSecret(HttpContext context, string expected, bool allowQuery)
    {
        var provided = context.Request.Headers["X-Local-Secret"].ToString();
        if (provided.Length == 0 && allowQuery)
        {
            provided = context.Request.Query["s"].ToString();
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(expected));
    }
}