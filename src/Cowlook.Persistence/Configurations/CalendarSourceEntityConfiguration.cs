using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarSourceEntityConfiguration : IEntityTypeConfiguration<CalendarSourceEntity>
{
    public void Configure(EntityTypeBuilder<CalendarSourceEntity> builder)
    {
        builder.ToTable("calendar_source", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Kind).HasColumnName("kind").HasConversion<string>();
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Host).HasColumnName("host");
        builder.Property(row => row.UserName).HasColumnName("user_name");
        builder.Property(row => row.ProtectedAccess).HasColumnName("protected_access");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.ReadAt).HasColumnName("read_at");
        builder.Property(row => row.TriedAt).HasColumnName("tried_at");
        builder.Property(row => row.NextAt).HasColumnName("next_at");
        builder.Property(row => row.Failures).HasColumnName("failures");
        builder.Property(row => row.Problem).HasColumnName("problem");
    }
}
