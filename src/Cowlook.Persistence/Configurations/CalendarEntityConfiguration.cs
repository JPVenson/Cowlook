using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarEntityConfiguration : IEntityTypeConfiguration<CalendarEntity>
{
    public void Configure(EntityTypeBuilder<CalendarEntity> builder)
    {
        builder.ToTable("calendar", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Container).WithOne().HasForeignKey<CalendarEntity>(row => new { row.AccountId, row.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Preference).WithOne().HasForeignKey<CalendarEntity>(row => new { row.AccountId, row.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Description).HasColumnName("description");
        builder.Property(row => row.ServerColor).HasColumnName("server_color");
        builder.Property(row => row.OwnerAddress).HasColumnName("owner_address");
        builder.Property(row => row.Access).HasColumnName("access").HasConversion<string>();
        builder.Property(row => row.Kind).HasColumnName("kind").HasConversion<string>();
        builder.Property(row => row.Contents).HasColumnName("contents").HasConversion<int>();
        builder.Property(row => row.Capabilities).HasColumnName("capabilities").HasConversion<long>();
        builder.Property(row => row.IsServerDefault).HasColumnName("is_server_default");
        builder.Property(row => row.Checkpoint).HasColumnName("checkpoint");
        builder.Property(row => row.ComparedAt).HasColumnName("compared_at");
    }
}
