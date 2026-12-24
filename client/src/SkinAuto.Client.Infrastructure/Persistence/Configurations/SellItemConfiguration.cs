using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

public sealed class SellItemConfiguration : IEntityTypeConfiguration<SellItem>
{
    public void Configure(EntityTypeBuilder<SellItem> builder)
    {
        builder.ToTable("sell_items");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Operator).HasConversion<string>().IsRequired();
        builder.Property(s => s.OperatorRef);
        builder.Property(s => s.Currency).IsRequired();
        builder.Property(s => s.Name).IsRequired();
        builder.Property(s => s.MarketHashName).IsRequired();
        // One sell config per skin (per-hash granularity); duplicate copies are repriced together.
        // Unique per sub-venue too: one operator can front several hosts quoting the same market_hash_name.
        builder.HasIndex(s => new { s.Operator, s.MarketHashName, s.OperatorRef }).IsUnique();
    }
}