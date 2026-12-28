using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class AttendeeReplyEntityConfiguration : IEntityTypeConfiguration<AttendeeReplyEntity>
{
    public void Configure(EntityTypeBuilder<AttendeeReplyEntity> builder)
    {
        builder.ToTable("attendee_reply", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Uid, row.OccurrenceKey, row.Attendee });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Uid).HasColumnName("uid").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.OccurrenceKey).HasColumnName("occurrence_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Attendee).HasColumnName("attendee").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.WrittenAt).HasColumnName("written_at");
    }
}
