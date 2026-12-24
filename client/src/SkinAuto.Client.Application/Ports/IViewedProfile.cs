namespace SkinAuto.Client.Application.Ports;

// Which profile the user is looking at - not which ones are trading, because they all are. The selector moves this and
// nothing else.
public interface IViewedProfile
{
    Guid? Current { get; }

    void Switch(Guid profileId);
}