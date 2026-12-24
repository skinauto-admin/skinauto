using Microsoft.Extensions.FileProviders;

namespace SkinAuto.Client.Shell.Configuration;

internal static class SpaConfiguration
{
    public static WebApplication UseClientSpa(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            return app;
        }

        var provider = ResolveSpaProvider(app.Environment.ContentRootPath);
        if (provider == null)
        {
            return app;
        }

        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = provider });
        app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = provider });

        return app;
    }

    private static IFileProvider? ResolveSpaProvider(string contentRoot)
    {
        try
        {
            var embedded = new ManifestEmbeddedFileProvider(typeof(SpaConfiguration).Assembly, "EmbeddedSpa");
            if (embedded.GetFileInfo("index.html").Exists)
            {
                return embedded;
            }
        }
        catch (InvalidOperationException)
        {
            // No embedded manifest in this build (Debug) — fall back to the on-disk dist.
        }

        var dist = Path.GetFullPath(Path.Combine(contentRoot, "..", "SkinAuto.Client.Frontend", "dist"));
        return File.Exists(Path.Combine(dist, "index.html")) ? new PhysicalFileProvider(dist) : null;
    }
}