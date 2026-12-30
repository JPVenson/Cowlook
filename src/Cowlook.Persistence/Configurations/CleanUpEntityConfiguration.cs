using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CleanUpEntityConfiguration : IEntityTypeConfiguration<CleanUpEntity>
{
    public void Configure(EntityTypeBuilder<CleanUpEntity> builder)
    {
        builder.ToTable("clean_up", Schemas.Core, table => table.HasCheckConstraint("CK_clean_up_kind", "kind IN ('older', 'newest')"));
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.FolderId).HasColumnName("folder_id");
        builder.Property(row => row.Kind).HasColumnName("kind");
        builder.Property(row => row.Sender).HasColumnName("sender");
        builder.Property(row => row.Days).HasColumnName("days");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.LastRunAt).HasColumnName("last_run_at");
        builder.Property(row => row.Removed).HasColumnName("removed");
    }
}
