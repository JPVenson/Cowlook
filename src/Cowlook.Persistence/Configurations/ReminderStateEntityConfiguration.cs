using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class ReminderStateEntityConfiguration : IEntityTypeConfiguration<ReminderStateEntity>
{
    public void Configure(EntityTypeBuilder<ReminderStateEntity> builder)
    {
        builder.ToTable("reminder_state", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.CalendarId, row.Uid, row.OccurrenceKey, row.AlarmKey });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ContainerEntity>().WithMany().HasForeignKey(row => new { row.AccountId, row.CalendarId }).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id");
        builder.Property(row => row.Uid).HasColumnName("uid").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.OccurrenceKey).HasColumnName("occurrence_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.AlarmKey).HasColumnName("alarm_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.SnoozedUntil).HasColumnName("snoozed_until");
        builder.Property(row => row.ExpiresAt).HasColumnName("expires_at");
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at");
    }
}
