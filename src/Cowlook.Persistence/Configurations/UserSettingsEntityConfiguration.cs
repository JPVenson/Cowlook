using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class UserSettingsEntityConfiguration : IEntityTypeConfiguration<UserSettingsEntity>
{
    public void Configure(EntityTypeBuilder<UserSettingsEntity> builder)
    {
        builder.ToTable("user_settings", Schemas.Core, table =>
            table.HasCheckConstraint("CK_user_settings_size", "octet_length(\"values\"::text) <= 65536"));
        builder.HasKey(row => row.PrincipalId);
        builder.HasOne<PrincipalEntity>().WithOne().HasForeignKey<UserSettingsEntity>(row => row.PrincipalId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.PrincipalId).HasColumnName("principal_id").ValueGeneratedNever();
        builder.Property(row => row.SchemaVersion).HasColumnName("schema_version");
        builder.Property(row => row.Values).HasColumnName("values").HasJsonColumn();
        builder.Property(row => row.UpdatedChange).HasColumnName("updated_change");
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at");
    }
}
