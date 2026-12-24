using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Buying.Commands;

public sealed record OpenMarketLinkCommand(string Url);

public sealed class OpenMarketLinkHandler(IExternalBrowser browser)
{
    // One host per venue this app trades on. Steam was missing, so every Steam row's "open on market" button was refused
    // here and - because the caller swallows the failure - looked simply broken.
    private static readonly string[] AllowedHosts = ["csgo.com", "dota2.net", "rust.tm", "tf2.tm", "steamcommunity.com"];

    public void Handle(OpenMarketLinkCommand command)
    {
        if (!Uri.TryCreate(command.Url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !AllowedHosts.Any(h => uri.Host == h || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException(new DomainError("Only market item links can be opened.", "url"));
        }

        browser.Open(uri.ToString());
    }
}