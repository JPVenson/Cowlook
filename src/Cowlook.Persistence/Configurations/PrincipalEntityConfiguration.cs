using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class PrincipalEntityConfiguration : IEntityTypeConfiguration<PrincipalEntity>
{
    public void Configure(EntityTypeBuilder<PrincipalEntity> builder)
    {
        builder.ToTable("principal", Schemas.Core);
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.BackEndId, row.Subject }).IsUnique();

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.BackEndId).HasColumnName("back_end_id").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Subject).HasColumnName("subject").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.DisplayName).HasColumnName("display_name");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.LastSignInAt).HasColumnName("last_sign_in_at");
        builder.Property(row => row.MailboxCreatedAt).HasColumnName("mailbox_created_at");
    }
}
