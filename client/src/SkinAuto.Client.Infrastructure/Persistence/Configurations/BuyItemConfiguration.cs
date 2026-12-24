using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

public sealed class BuyItemConfiguration : IEntityTypeConfiguration<BuyItem>
{
    public void Configure(EntityTypeBuilder<BuyItem> builder)
    {
        builder.ToTable("buy_items");
        builder.HasKey(w => w.Id);
        // Persisted as a string so appending a new venue to the enum can never silently repoint existing rows.
        builder.Property(w => w.Operator).HasConversion<string>().IsRequired();
        builder.Property(w => w.OperatorRef);
        builder.Property(w => w.Currency).IsRequired();
        builder.Property(w => w.Name).IsRequired();
        builder.Property(w => w.MarketHashName).IsRequired();
        builder.HasIndex(w => new { w.Operator, w.MarketHashName });
    }
}