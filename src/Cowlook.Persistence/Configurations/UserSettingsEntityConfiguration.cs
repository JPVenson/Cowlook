using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

public sealed class UserSettingsEntityConfiguration : IEntityTypeConfiguration<UserSettingsEntity>
{
    public void Configure(EntityTypeBuilder<UserSettingsEntity> builder)
    {
        builder.HasKey(row => row.PrincipalId);
        builder.Property(row => row.Etag).HasMaxLength(80).IsRequired();
        builder.Property(row => row.ValuesJson).IsRequired();
    }
}
