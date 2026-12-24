using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain.Custody;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class SteamAuthenticatorConfiguration : IEntityTypeConfiguration<SteamAuthenticator>
{
    public void Configure(EntityTypeBuilder<SteamAuthenticator> builder)
    {
        builder.ToTable("steam_authenticator");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.SteamId);
        builder.Property(a => a.Linked);
        builder.Property(a => a.BackupsAcknowledged);
        builder.Property(a => a.LinkedAtUtc);
    }
}