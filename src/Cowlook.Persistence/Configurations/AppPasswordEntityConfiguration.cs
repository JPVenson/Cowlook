using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class AppPasswordEntityConfiguration : IEntityTypeConfiguration<AppPasswordEntity>
{
    public void Configure(EntityTypeBuilder<AppPasswordEntity> builder)
    {
        builder.ToTable("app_password", Schemas.Auth);
        builder.HasKey(row => row.GrantId);
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => row.AccountId).IsUnique();

        builder.Property(row => row.GrantId).HasColumnName("grant_id").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.ProtectedSecret).HasColumnName("protected_secret");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.IsWithdrawn).HasColumnName("is_withdrawn");
    }
}
