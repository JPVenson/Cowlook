using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class FolderEntityConfiguration : IEntityTypeConfiguration<FolderEntity>
{
    public void Configure(EntityTypeBuilder<FolderEntity> builder)
    {
        builder.ToTable("folder", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Container).WithOne().HasForeignKey<FolderEntity>(row => new { row.AccountId, row.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FolderEntity>().WithMany().HasForeignKey(row => new { row.AccountId, row.ParentId })
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.ParentId).HasColumnName("parent_id");
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Total).HasColumnName("total");
        builder.Property(row => row.Unread).HasColumnName("unread");
        builder.Property(row => row.IsSelectable).HasColumnName("is_selectable");
        builder.Property(row => row.UpdatedChange).HasColumnName("updated_change");
    }
}
