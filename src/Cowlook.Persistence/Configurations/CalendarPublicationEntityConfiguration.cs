using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarPublicationEntityConfiguration : IEntityTypeConfiguration<CalendarPublicationEntity>
{
    public void Configure(EntityTypeBuilder<CalendarPublicationEntity> builder)
    {
        builder.ToTable("calendar_publication", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.CalendarId });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ContainerEntity>().WithOne().HasForeignKey<CalendarPublicationEntity>(row => new { row.AccountId, row.CalendarId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => row.SecretHash).IsUnique();

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id").ValueGeneratedNever();
        builder.Property(row => row.SecretHash).HasColumnName("secret_hash");
        builder.Property(row => row.ProtectedSecret).HasColumnName("protected_secret");
        builder.Property(row => row.Detail).HasColumnName("detail");
        builder.Property(row => row.Language).HasColumnName("language");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.ReadAt).HasColumnName("read_at");
    }
}
