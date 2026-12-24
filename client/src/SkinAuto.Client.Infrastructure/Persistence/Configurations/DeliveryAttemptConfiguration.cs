using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class DeliveryAttemptConfiguration : IEntityTypeConfiguration<DeliveryAttempt>
{
    // SQLite can't compare a DateTimeOffset — store as unix millis (matches trade_log).
    private static readonly ValueConverter<DateTimeOffset?, long?> Millis = new(
        v => v == null ? null : v.Value.ToUnixTimeMilliseconds(),
        v => v == null ? null : DateTimeOffset.FromUnixTimeMilliseconds(v.Value));

    public void Configure(EntityTypeBuilder<DeliveryAttempt> builder)
    {
        builder.ToTable("delivery_attempt");
        builder.HasKey(d => d.AssetId);
        builder.Property(d => d.AssetId).ValueGeneratedNever();
        builder.Property(d => d.TradeOfferId);
        builder.Property(d => d.Confirmed);
        builder.Property(d => d.SentAt).HasConversion(Millis);
        builder.Property(d => d.RefusedAt).HasConversion(Millis);
    }
}