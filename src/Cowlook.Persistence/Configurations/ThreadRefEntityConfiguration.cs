using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class ThreadRefEntityConfiguration : IEntityTypeConfiguration<ThreadRefEntity>
{
    public void Configure(EntityTypeBuilder<ThreadRefEntity> builder)
    {
        builder.ToTable("thread_ref", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.RefKey });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.ThreadId });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.RefKey).HasColumnName("ref_key");
        builder.Property(row => row.ThreadId).HasColumnName("thread_id");
    }
}
