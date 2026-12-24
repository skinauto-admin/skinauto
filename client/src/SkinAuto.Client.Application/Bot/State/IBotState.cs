using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.State;

public interface IBotState
{
    BotStatus Current { get; }

    event Action? Changed;

    void StartBuying();

    void StopBuying();

    void StartSelling();

    void StopSelling();

    // The venue's last pass threw. Returns true only on the transition into failing, so the caller logs once instead of
    // once per tick. The coordinators own this, because they are what actually talks to the venue.
    bool ReportVenueFailed(OperatorId venue);

    // The venue's last pass went through. Returns true only when it had been failing, so the recovery is logged once too -
    // a first successful pass is not a recovery and gets no row.
    bool ReportVenuePassed(OperatorId venue);

    VenueActivity ActivityFor(OperatorId venue);

    void RecordListing();

    void Reset();
}