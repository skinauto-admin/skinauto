using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class TradeLogConfiguration : IEntityTypeConfiguration<TradeLog>
{
    public void Configure(EntityTypeBuilder<TradeLog> builder)
    {
        builder.ToTable("trade_log");
        builder.HasKey(t => t.TradeOfferId);
        builder.Property(t => t.TradeOfferId).ValueGeneratedNever();
        builder.Property(t => t.Kind).HasConversion<string>();
        builder.Property(t => t.Headline);
        builder.Property(t => t.Summary);
        builder.Property(t => t.Icon);
        builder.Property(t => t.Partner);
        builder.Property(t => t.Direction);
        builder.Property(t => t.Operator).HasConversion<string>();
        builder.Property(t => t.Status).IsRequired();
        // SQLite can't ORDER BY a DateTimeOffset — store as unix millis (matches PurchaseLog).
        builder.Property(t => t.UpdatedAt)
            .HasConversion(v => v.ToUnixTimeMilliseconds(), v => DateTimeOffset.FromUnixTimeMilliseconds(v));
    }
}