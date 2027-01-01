using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class MessageDetailEntityConfiguration : IEntityTypeConfiguration<MessageDetailEntity>
{
    public void Configure(EntityTypeBuilder<MessageDetailEntity> builder)
    {
        builder.ToTable("message_detail", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.MessageId });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.MessageId).HasColumnName("message_id").ValueGeneratedNever();
        builder.Property(row => row.InternetMessageId).HasColumnName("internet_message_id");
        builder.PrimitiveCollection(row => row.References).HasColumnName("reference_ids");
        builder.Property(row => row.To).HasColumnName("recipients_to").HasAddresses();
        builder.Property(row => row.Cc).HasColumnName("recipients_cc").HasAddresses();
        builder.Property(row => row.Bcc).HasColumnName("recipients_bcc").HasAddresses();
        builder.Property(row => row.ReplyTo).HasColumnName("reply_to").HasAddresses();
        builder.Property(row => row.SenderName).HasColumnName("sender_name");
        builder.Property(row => row.SenderAddress).HasColumnName("sender_address");
        builder.Property(row => row.DraftKey).HasColumnName("draft_key");
        builder.Property(row => row.SearchText).HasColumnName("search_text");
    }
}
