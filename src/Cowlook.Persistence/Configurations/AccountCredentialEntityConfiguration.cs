using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class AccountCredentialEntityConfiguration : IEntityTypeConfiguration<AccountCredentialEntity>
{
    public void Configure(EntityTypeBuilder<AccountCredentialEntity> builder)
    {
        builder.ToTable("account_credential", Schemas.Core);
        builder.HasKey(row => row.AccountId);
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id").ValueGeneratedNever();
        builder.Property(row => row.GrantId).HasColumnName("grant_id").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.ProtectedSecret).HasColumnName("protected_secret");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.RefusedAt).HasColumnName("refused_at");
    }
}
