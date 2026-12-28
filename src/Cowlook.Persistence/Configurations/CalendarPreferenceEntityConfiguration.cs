using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarPreferenceEntityConfiguration : IEntityTypeConfiguration<CalendarPreferenceEntity>
{
    public void Configure(EntityTypeBuilder<CalendarPreferenceEntity> builder)
    {
        builder.ToTable("calendar_preference", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.CalendarId });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ContainerEntity>().WithOne().HasForeignKey<CalendarPreferenceEntity>(row => new { row.AccountId, row.CalendarId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id").ValueGeneratedNever();
        builder.Property(row => row.Color).HasColumnName("color");
        builder.Property(row => row.NameOverride).HasColumnName("name_override");
        builder.Property(row => row.IsVisible).HasColumnName("is_visible");
        builder.Property(row => row.SortOrder).HasColumnName("sort_order");
        builder.Property(row => row.RemindersEnabled).HasColumnName("reminders_enabled");
        builder.Property(row => row.IsDefault).HasColumnName("is_default");
        builder.Property(row => row.IsDefaultTaskList).HasColumnName("is_default_task_list");
    }
}
