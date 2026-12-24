using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

public sealed class PurchaseLogConfiguration : IEntityTypeConfiguration<PurchaseLog>
{
    public void Configure(EntityTypeBuilder<PurchaseLog> builder)
    {
        builder.ToTable("purchase_logs");
        builder.HasKey(p => p.Id);
        // Nullable: the bot's own system rows belong to no venue.
        builder.Property(p => p.Operator).HasConversion<string>();
        builder.Property(p => p.OperatorRef);
        builder.Property(p => p.MarketHashName).IsRequired();
        builder.Property(p => p.CustomId).IsRequired();
        builder.Property(p => p.Status).IsRequired();
        builder.Property(p => p.Timestamp)
            .HasConversion(v => v.ToUnixTimeMilliseconds(), v => DateTimeOffset.FromUnixTimeMilliseconds(v));
    }
}