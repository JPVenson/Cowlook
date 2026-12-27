using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

public sealed class PrincipalEntityConfiguration : IEntityTypeConfiguration<PrincipalEntity>
{
    public void Configure(EntityTypeBuilder<PrincipalEntity> builder)
    {
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.Name).IsUnique();
        builder.Property(row => row.Name).HasMaxLength(320).IsRequired();
        builder.HasMany(row => row.Accounts)
            .WithOne(row => row.Principal)
            .HasForeignKey(row => row.PrincipalId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
