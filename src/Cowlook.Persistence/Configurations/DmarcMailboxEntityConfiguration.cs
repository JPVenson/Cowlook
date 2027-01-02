using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class DmarcMailboxEntityConfiguration : IEntityTypeConfiguration<DmarcMailboxEntity>
{
    public void Configure(EntityTypeBuilder<DmarcMailboxEntity> builder)
    {
        builder.ToTable("dmarc_mailbox", Schemas.Core, table => table.HasCheckConstraint("CK_dmarc_mailbox_after_reading", "after_reading IN ('keep', 'markRead', 'trash')"));
        builder.HasKey(row => row.AccountId);
        builder.HasOne(row => row.Account).WithOne().HasForeignKey<DmarcMailboxEntity>(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id").ValueGeneratedNever();
        builder.Property(row => row.Address).HasColumnName("address");
        builder.Property(row => row.AfterReading).HasColumnName("after_reading");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.LastRunAt).HasColumnName("last_run_at");
        builder.Property(row => row.LastMessageId).HasColumnName("last_message_id");
        builder.Property(row => row.Unreadable).HasColumnName("unreadable");
    }
}
