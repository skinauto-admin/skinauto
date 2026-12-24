using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class NameIdCacheConfiguration : IEntityTypeConfiguration<NameIdCache>
{
    public void Configure(EntityTypeBuilder<NameIdCache> builder)
    {
        builder.ToTable("tm_name_ids");
        builder.HasKey(n => new { n.Game, n.NameId });
        builder.Property(n => n.Game).HasConversion<string>();
        builder.Property(n => n.NameId).ValueGeneratedNever();
        builder.Property(n => n.MarketHashName).IsRequired();
        builder.HasIndex(n => n.MarketHashName);
    }
}