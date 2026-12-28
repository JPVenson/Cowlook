using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class TaskPreferenceEntityConfiguration : IEntityTypeConfiguration<TaskPreferenceEntity>
{
    public void Configure(EntityTypeBuilder<TaskPreferenceEntity> builder)
    {
        builder.ToTable("task_preference", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.CalendarId, row.Uid });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ContainerEntity>().WithMany().HasForeignKey(row => new { row.AccountId, row.CalendarId }).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id");
        builder.Property(row => row.Uid).HasColumnName("uid").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.MyDay).HasColumnName("my_day");
        builder.Property(row => row.SortOrder).HasColumnName("sort_order");
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at");
    }
}
