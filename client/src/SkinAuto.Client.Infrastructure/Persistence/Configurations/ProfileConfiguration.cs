using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain.Accounts;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class ProfileConfiguration : IEntityTypeConfiguration<Profile>
{
    public void Configure(EntityTypeBuilder<Profile> builder)
    {
        builder.ToTable("profiles");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).IsRequired().HasMaxLength(Profile.NameMaxLength);
        // Partial: a profile pending deletion is already gone to the user, so its name is free for a new one.
        builder.HasIndex(p => p.Name).IsUnique().HasFilter("\"DeletionRequestedAt\" IS NULL");

        // Unix milliseconds, as the logs already do: SQLite cannot ORDER BY a DateTimeOffset, and both of these are
        // ordered on - the last viewed is the profile a restart opens, with the oldest breaking the tie.
        builder.Property(p => p.CreatedAt)
            .HasConversion(v => v.ToUnixTimeMilliseconds(), v => DateTimeOffset.FromUnixTimeMilliseconds(v));
        builder.Property(p => p.LastViewedAt)
            .HasConversion(v => v.ToUnixTimeMilliseconds(), v => DateTimeOffset.FromUnixTimeMilliseconds(v));
    }
}