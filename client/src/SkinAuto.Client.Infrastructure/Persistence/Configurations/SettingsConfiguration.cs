using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

public sealed class SettingsConfiguration : IEntityTypeConfiguration<Settings>
{
    public void Configure(EntityTypeBuilder<Settings> builder)
    {
        builder.ToTable("settings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Language).IsRequired();
        // Existing installs must keep notifying after the upgrade, so the added column defaults to on.
        builder.Property(s => s.NotificationsEnabled).HasDefaultValue(true);
        // Same reasoning, and it is what a Windows install wants anyway: closing the window should not flatten the
        // book. Platforms with no tray ignore the column rather than reading a different default.
        builder.Property(s => s.KeepRunningOnClose).HasDefaultValue(true);

    }
}