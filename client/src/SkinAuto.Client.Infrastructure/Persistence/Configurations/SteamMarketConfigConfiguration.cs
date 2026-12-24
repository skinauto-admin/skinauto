using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Infrastructure.Operators.Steam;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class SteamMarketConfigConfiguration : IEntityTypeConfiguration<SteamMarketConfig>
{
    public void Configure(EntityTypeBuilder<SteamMarketConfig> builder)
    {
        builder.ToTable("steam_market_config");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.PollIntervalSeconds).IsRequired();
        builder.Property(c => c.ConsentAcceptedAt);
        // Stated here as well as on the entity, because the column default is what an already-existing row gets when this
        // arrives - and a row defaulted to 0 would relist on any move at all, which is the thrashing it exists to prevent.
        builder.Property(c => c.RepriceHysteresisPercent).HasDefaultValue(2m);
    }
}