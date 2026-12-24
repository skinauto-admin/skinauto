namespace SkinAuto.Client.Domain.Custody;

// Single-row record of the linked Steam mobile authenticator. Secrets live in ProtectedSecrets, never here —
// this only tracks linked state, the (public) SteamID, and whether the user completed the backup gate.
public sealed class SteamAuthenticator
{
    // Single-account model: one row, fixed key.
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public ulong SteamId { get; set; }

    public bool Linked { get; set; }

    // Set only after the user confirmed the revocation code is saved off-device and exported the bundle
    public bool BackupsAcknowledged { get; set; }

    public DateTimeOffset LinkedAtUtc { get; set; }

    public static SteamAuthenticator Link(ulong steamId, bool backupsAcknowledged, DateTimeOffset at) =>
        new() { Id = SingletonId, SteamId = steamId, Linked = true, BackupsAcknowledged = backupsAcknowledged, LinkedAtUtc = at };

    public void RelinkTo(ulong steamId, bool backupsAcknowledged, DateTimeOffset at)
    {
        SteamId = steamId;
        Linked = true;
        BackupsAcknowledged = backupsAcknowledged;
        LinkedAtUtc = at;
    }
}