using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarOccurrenceEntityConfiguration : IEntityTypeConfiguration<CalendarOccurrenceEntity>
{
    public void Configure(EntityTypeBuilder<CalendarOccurrenceEntity> builder)
    {
        builder.ToTable("calendar_occurrence", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.ObjectId, row.OccurrenceKey });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Item).WithMany().HasForeignKey(row => new { row.AccountId, row.ObjectId, row.ItemKey }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.CalendarId, row.StartsAt, row.EndsAt });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.ObjectId).HasColumnName("object_id");
        builder.Property(row => row.OccurrenceKey).HasColumnName("occurrence_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.ItemKey).HasColumnName("item_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id");
        builder.Property(row => row.Kind).HasColumnName("kind").HasConversion<string>();
        builder.Property(row => row.IsLocal).HasColumnName("is_local");
        builder.Property(row => row.StartsAt).HasColumnName("starts_at");
        builder.Property(row => row.EndsAt).HasColumnName("ends_at");
        builder.Property(row => row.StartLocal).HasColumnName("start_local");
        builder.Property(row => row.EndLocal).HasColumnName("end_local");
        builder.Property(row => row.StartZone).HasColumnName("start_zone");
        builder.Property(row => row.EndZone).HasColumnName("end_zone");
        builder.Property(row => row.SourceZone).HasColumnName("source_zone");
        builder.Property(row => row.HasReminder).HasColumnName("has_reminder");
    }
}
