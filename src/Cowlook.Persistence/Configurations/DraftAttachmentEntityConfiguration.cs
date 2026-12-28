using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class DraftAttachmentEntityConfiguration : IEntityTypeConfiguration<DraftAttachmentEntity>
{
    public void Configure(EntityTypeBuilder<DraftAttachmentEntity> builder)
    {
        builder.ToTable("draft_attachment", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.DraftId).HasColumnName("draft_id");
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.MediaType).HasColumnName("media_type");
        builder.Property(row => row.Size).HasColumnName("size");
        builder.Property(row => row.ContentId).HasColumnName("content_id");
        builder.Property(row => row.SourceId).HasColumnName("source_id");
        builder.Property(row => row.SourcePart).HasColumnName("source_part");
    }
}
