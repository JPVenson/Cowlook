using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

/// <remarks>
/// The unique index over the MD5 of <c>remote_key</c> is raw SQL in the migration, because EF Core cannot model an
/// index over an expression.
/// </remarks>
internal sealed class ContainerEntityConfiguration : IEntityTypeConfiguration<ContainerEntity>
{
    public void Configure(EntityTypeBuilder<ContainerEntity> builder)
    {
        builder.ToTable("container", Schemas.Core, table =>
            table.HasCheckConstraint("CK_container_kind", "kind IN ('mailFolder', 'calendar', 'addressBook')"));
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.Kind, row.Role }).IsUnique();

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Kind).HasColumnName("kind");
        builder.Property(row => row.RemoteKey).HasColumnName("remote_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Role).HasColumnName("role");
        builder.Property(row => row.SortOrder).HasColumnName("sort_order");
        builder.Property(row => row.Position).HasColumnName("position");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.MissingSince).HasColumnName("missing_since");
    }
}
