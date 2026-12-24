namespace SkinAuto.Client.Infrastructure.Persistence;

internal sealed class ProtectedSecret
{
    public required string Name { get; set; }

    public required string Ciphertext { get; set; }
}