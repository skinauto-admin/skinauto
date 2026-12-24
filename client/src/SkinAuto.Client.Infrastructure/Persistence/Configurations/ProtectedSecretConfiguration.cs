using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

internal sealed class ProtectedSecretConfiguration : IEntityTypeConfiguration<ProtectedSecret>
{
    public void Configure(EntityTypeBuilder<ProtectedSecret> builder)
    {
        builder.ToTable("protected_secrets");
        builder.HasKey(s => s.Name);
        builder.Property(s => s.Name).ValueGeneratedNever();
        builder.Property(s => s.Ciphertext).IsRequired();
    }
}