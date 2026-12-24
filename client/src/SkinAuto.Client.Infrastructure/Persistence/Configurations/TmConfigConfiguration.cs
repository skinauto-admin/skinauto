using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class TmConfigConfiguration : IEntityTypeConfiguration<TmConfig>
{
    public void Configure(EntityTypeBuilder<TmConfig> builder)
    {
        builder.ToTable("tm_config");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.PollIntervalSeconds).IsRequired();
    }
}