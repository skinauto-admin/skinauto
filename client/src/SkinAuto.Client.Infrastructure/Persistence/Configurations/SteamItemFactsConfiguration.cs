using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Infrastructure.Operators.Steam;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class SteamItemFactsConfiguration : IEntityTypeConfiguration<SteamItemFacts>
{
    public void Configure(EntityTypeBuilder<SteamItemFacts> builder)
    {
        builder.ToTable("steam_item_facts");
        builder.HasKey(f => new { f.AppId, f.MarketHashName });
        builder.Property(f => f.BucketGroupId).IsRequired();
        builder.Property(f => f.Filters).IsRequired();
    }
}