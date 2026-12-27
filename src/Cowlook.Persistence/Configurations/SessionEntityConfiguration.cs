using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

public sealed class SessionEntityConfiguration : IEntityTypeConfiguration<SessionEntity>
{
    public void Configure(EntityTypeBuilder<SessionEntity> builder)
    {
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.SecretHash).IsUnique();
        builder.HasIndex(row => row.PrincipalId);
        builder.Property(row => row.SecretHash).HasMaxLength(64).IsRequired();
    }
}
