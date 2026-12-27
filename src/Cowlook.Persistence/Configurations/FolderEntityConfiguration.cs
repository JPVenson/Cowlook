using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

public sealed class FolderEntityConfiguration : IEntityTypeConfiguration<FolderEntity>
{
    public void Configure(EntityTypeBuilder<FolderEntity> builder)
    {
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Name).HasMaxLength(256).IsRequired();
        builder.Property(row => row.Role).HasMaxLength(64).IsRequired();
    }
}
