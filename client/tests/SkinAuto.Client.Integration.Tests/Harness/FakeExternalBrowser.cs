using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Integration.Tests.Harness;

// The real one shells out to the OS, which would open a browser window per test run.
public sealed class FakeExternalBrowser : IExternalBrowser
{
    private readonly List<string> _opened = [];

    public IReadOnlyList<string> Opened => _opened;

    public bool OpenedHome { get; private set; }

    public void Open(string url) => _opened.Add(url);

    public void OpenHome() => OpenedHome = true;

    public void Clear()
    {
        _opened.Clear();
        OpenedHome = false;
    }
}