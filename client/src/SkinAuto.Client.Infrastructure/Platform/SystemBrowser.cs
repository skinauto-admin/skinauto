using SkinAuto.Client.Application.Ports;
using System.Diagnostics;

namespace SkinAuto.Client.Infrastructure.Platform;

internal sealed class SystemBrowser : IExternalBrowser
{
    public void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}