namespace SkinAuto.Client.Application.Ports;

public interface IDesktopNotifier
{
    void Notify(string title, string body);
}

public sealed class NullDesktopNotifier : IDesktopNotifier
{
    public void Notify(string title, string body)
    {
    }
}