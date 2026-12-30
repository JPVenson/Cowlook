using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class MessageEntityConfiguration : IEntityTypeConfiguration<MessageEntity>
{
    public void Configure(EntityTypeBuilder<MessageEntity> builder)
    {
        builder.ToTable("message", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Folder).WithMany().HasForeignKey(row => new { row.AccountId, row.FolderId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Detail).WithOne().HasForeignKey<MessageDetailEntity>(row => new { row.AccountId, row.MessageId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.FolderId, row.Uid }).IsUnique();
        builder.HasIndex(row => new { row.AccountId, row.FolderId, row.ReceivedAt, row.Id }).IsDescending(false, false, true, true)
            .IncludeProperties(row => new { row.ThreadId, row.IsPinned }).HasFilter("NOT is_deleted");
        builder.HasIndex(row => new { row.AccountId, row.ThreadId });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.FolderId).HasColumnName("folder_id");
        builder.Property(row => row.ThreadId).HasColumnName("thread_id");
        builder.Property(row => row.Uid).HasColumnName("uid");
        builder.Property(row => row.ReceivedAt).HasColumnName("received_at");
        builder.Property(row => row.SentAt).HasColumnName("sent_at");
        builder.Property(row => row.Size).HasColumnName("size");
        builder.Property(row => row.IsSeen).HasColumnName("is_seen");
        builder.Property(row => row.IsFlagged).HasColumnName("is_flagged");
        builder.Property(row => row.IsAnswered).HasColumnName("is_answered");
        builder.Property(row => row.IsForwarded).HasColumnName("is_forwarded");
        builder.Property(row => row.IsDraft).HasColumnName("is_draft");
        builder.Property(row => row.IsDeleted).HasColumnName("is_deleted");
        builder.Property(row => row.IsPinned).HasColumnName("is_pinned");
        builder.Property(row => row.HasAttachments).HasColumnName("has_attachments");
        builder.PrimitiveCollection(row => row.Files).HasColumnName("files").HasDefaultValueSql("'{}'");
        builder.Property(row => row.IsToMe).HasColumnName("is_to_me");
        builder.Property(row => row.InvitationMethod).HasColumnName("invitation_method");
        builder.Property(row => row.IsNewsletter).HasColumnName("is_newsletter");
        builder.Property(row => row.Importance).HasColumnName("importance");
        builder.PrimitiveCollection(row => row.Keywords).HasColumnName("keywords");
        builder.Property(row => row.FromName).HasColumnName("from_name");
        builder.Property(row => row.FromAddress).HasColumnName("from_address");
        builder.Property(row => row.ToSummary).HasColumnName("to_summary").HasAddresses();
        builder.Property(row => row.ToCount).HasColumnName("to_count");
        builder.Property(row => row.Subject).HasColumnName("subject");
        builder.Property(row => row.Preview).HasColumnName("preview");
    }
}
