using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarObjectEntityConfiguration : IEntityTypeConfiguration<CalendarObjectEntity>
{
    public void Configure(EntityTypeBuilder<CalendarObjectEntity> builder)
    {
        builder.ToTable("calendar_object", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<CalendarEntity>().WithMany().HasForeignKey(row => new { row.AccountId, row.CalendarId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.CalendarId });
        builder.HasIndex(row => new { row.AccountId, row.Uid });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id");
        builder.Property(row => row.RemoteKey).HasColumnName("remote_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.RemoteVersion).HasColumnName("remote_version").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Raw).HasColumnName("raw");
        builder.Property(row => row.Uid).HasColumnName("uid").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.IsTask).HasColumnName("is_task");
        builder.Property(row => row.Status).HasColumnName("status").HasConversion<string>();
        builder.Property(row => row.IsRecurring).HasColumnName("is_recurring");
        builder.Property(row => row.FirstStart).HasColumnName("first_start");
        builder.Property(row => row.SeriesEnd).HasColumnName("series_end");
        builder.Property(row => row.ExpandedUntil).HasColumnName("expanded_until");
        builder.Property(row => row.IndexedWith).HasColumnName("indexed_with");
        builder.Property(row => row.Change).HasColumnName("change");
        builder.Property(row => row.SplitKey).HasColumnName("split_key");
        builder.Property(row => row.SplitInto).HasColumnName("split_into");
        builder.HasIndex(row => row.AccountId, "IX_calendar_object_split").HasFilter("split_key IS NOT NULL");
    }
}
