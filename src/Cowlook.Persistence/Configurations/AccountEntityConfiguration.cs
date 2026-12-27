using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class AccountEntityConfiguration : IEntityTypeConfiguration<AccountEntity>
{
    public void Configure(EntityTypeBuilder<AccountEntity> builder)
    {
        builder.ToTable("account", Schemas.Core);
        builder.HasKey(row => row.Id);
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);

        // Target of the composite foreign keys that tie a row to both its principal and its account.
        builder.HasAlternateKey(row => new { row.PrincipalId, row.Id });
        builder.HasIndex(row => new { row.PrincipalId, row.BackEndId, row.Subject }).IsUnique();
        builder.HasIndex(row => row.PrincipalId, "IX_account_primary").IsUnique().HasFilter("is_primary");

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.BackEndId).HasColumnName("back_end_id").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.BackEndType).HasColumnName("back_end_type");
        builder.Property(row => row.Subject).HasColumnName("subject").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Address).HasColumnName("address");
        builder.Property(row => row.DisplayName).HasColumnName("display_name");
        builder.Property(row => row.IsPrimary).HasColumnName("is_primary");
        builder.Property(row => row.SortOrder).HasColumnName("sort_order");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
    }
}
