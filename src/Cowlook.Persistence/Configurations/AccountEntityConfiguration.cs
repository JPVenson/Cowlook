using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

public sealed class AccountEntityConfiguration : IEntityTypeConfiguration<AccountEntity>
{
    public void Configure(EntityTypeBuilder<AccountEntity> builder)
    {
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.PrincipalId, row.Address }).IsUnique();
        builder.Property(row => row.BackendId).HasMaxLength(128).IsRequired();
        builder.Property(row => row.BackendType).HasMaxLength(64).IsRequired();
        builder.Property(row => row.Address).HasMaxLength(320).IsRequired();
        builder.HasMany(row => row.Folders)
            .WithOne(row => row.Account)
            .HasForeignKey(row => row.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
