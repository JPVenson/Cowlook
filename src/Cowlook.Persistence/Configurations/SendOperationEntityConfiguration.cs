using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class SendOperationEntityConfiguration : IEntityTypeConfiguration<SendOperationEntity>
{
    public void Configure(EntityTypeBuilder<SendOperationEntity> builder)
    {
        builder.ToTable("send_operation", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => row.NextAttemptAt).HasFilter("next_attempt_at IS NOT NULL");
        builder.HasIndex(row => new { row.AccountId, row.CreatedAt });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.DraftId).HasColumnName("draft_id");
        builder.Property(row => row.State).HasColumnName("state");
        builder.Property(row => row.Stage).HasColumnName("stage");
        builder.Property(row => row.FromAddress).HasColumnName("from_address");
        builder.Property(row => row.Subject).HasColumnName("subject");
        builder.Property(row => row.Recipients).HasColumnName("recipients");
        builder.Property(row => row.InternetMessageId).HasColumnName("internet_message_id");
        builder.Property(row => row.NotBefore).HasColumnName("not_before");
        builder.Property(row => row.Deadline).HasColumnName("deadline");
        builder.Property(row => row.NextAttemptAt).HasColumnName("next_attempt_at");
        builder.Property(row => row.Attempts).HasColumnName("attempts");
        builder.Property(row => row.DataStartedAt).HasColumnName("data_started_at");
        builder.Property(row => row.BccHeader).HasColumnName("bcc_header");
        builder.Property(row => row.Problem).HasColumnName("problem");
        builder.Property(row => row.Detail).HasColumnName("detail");
        builder.Property(row => row.Warnings).HasColumnName("warnings");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.FinishedAt).HasColumnName("finished_at");
        builder.Property(row => row.PartOf).HasColumnName("part_of");
    }
}
