using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Help;

public enum HelpLink
{
    Docs,
    Faq,
    Support,
}

internal sealed class OpenHelpLinkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/help/open/{target}", Handle).WithTags("Help");

    // The page never sends a URL, only which of these it wants: the shell owns the address, so a page
    // that got compromised cannot turn the desktop app into a launcher for arbitrary links.
    private static Results<NoContent, BadRequest, StatusCodeHttpResult> Handle(
        string target, IConfiguration configuration, IExternalBrowser browser)
    {
        if (!Enum.TryParse<HelpLink>(target, ignoreCase: true, out var link))
        {
            return TypedResults.BadRequest();
        }

        var docs = configuration["Help:DocsUrl"];
        var url = link switch
        {
            HelpLink.Support => configuration["Help:IssuesUrl"],
            _ when string.IsNullOrEmpty(docs) => null,
            HelpLink.Faq => $"{docs.TrimEnd('/')}/faq",
            _ => $"{docs.TrimEnd('/')}/docs",
        };
        if (string.IsNullOrWhiteSpace(url))
        {
            // Nothing to open, and silence would look like a dead button: the UI says so instead.
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        browser.Open(url);
        return TypedResults.NoContent();
    }
}