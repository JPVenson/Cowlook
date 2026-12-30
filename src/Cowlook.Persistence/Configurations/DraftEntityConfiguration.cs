using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class DraftEntityConfiguration : IEntityTypeConfiguration<DraftEntity>
{
    public void Configure(EntityTypeBuilder<DraftEntity> builder)
    {
        builder.ToTable("draft", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(row => row.Attachments).WithOne().HasForeignKey(row => new { row.AccountId, row.DraftId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.UpdatedAt });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Mode).HasColumnName("mode");
        builder.Property(row => row.SourceId).HasColumnName("source_id");
        builder.Property(row => row.InReplyTo).HasColumnName("in_reply_to");
        builder.Property(row => row.References).HasColumnName("reference_ids");
        builder.Property(row => row.FromName).HasColumnName("from_name");
        builder.Property(row => row.FromAddress).HasColumnName("from_address");
        builder.Property(row => row.To).HasColumnName("recipients_to").HasAddresses();
        builder.Property(row => row.Cc).HasColumnName("recipients_cc").HasAddresses();
        builder.Property(row => row.Bcc).HasColumnName("recipients_bcc").HasAddresses();
        builder.Property(row => row.ReplyTo).HasColumnName("reply_to").HasAddresses();
        builder.Property(row => row.Subject).HasColumnName("subject");
        builder.Property(row => row.Html).HasColumnName("html");
        builder.Property(row => row.IsPlainText).HasColumnName("is_plain_text");
        builder.Property(row => row.RequestsReceipt).HasColumnName("requests_receipt");
        builder.Property(row => row.Signs).HasColumnName("signs");
        builder.Property(row => row.Encrypts).HasColumnName("encrypts");
        builder.Property(row => row.Proposal).HasColumnName("proposal");
        builder.Property(row => row.Importance).HasColumnName("importance");
        builder.Property(row => row.Revision).HasColumnName("revision");
        builder.Property(row => row.LockedBy).HasColumnName("locked_by");
        builder.Property(row => row.CopyPath).HasColumnName("copy_path");
        builder.Property(row => row.CopyUidValidity).HasColumnName("copy_uid_validity");
        builder.Property(row => row.CopyUid).HasColumnName("copy_uid");
        builder.Property(row => row.CopyRevision).HasColumnName("copy_revision");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at");
        builder.Property(row => row.UpdatedChange).HasColumnName("updated_change");
    }
}
