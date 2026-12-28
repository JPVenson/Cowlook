using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class SnoozeEntityConfiguration : IEntityTypeConfiguration<SnoozeEntity>
{
    public void Configure(EntityTypeBuilder<SnoozeEntity> builder)
    {
        builder.ToTable("snooze", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasIndex(row => row.Until);
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.InternetMessageId).HasColumnName("internet_message_id");
        builder.Property(row => row.ReturnPath).HasColumnName("return_path");
        builder.Property(row => row.Until).HasColumnName("until");
    }
}
