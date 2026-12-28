using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class PersonEntityConfiguration : IEntityTypeConfiguration<PersonEntity>
{
    public void Configure(EntityTypeBuilder<PersonEntity> builder)
    {
        builder.ToTable("suggestion", Schemas.Cache);
        builder.HasKey(row => new { row.PrincipalId, row.Address });
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.Address).HasColumnName("address");
        builder.Property(row => row.DisplayName).HasColumnName("display_name");
        builder.Property(row => row.UseCount).HasColumnName("use_count");
        builder.Property(row => row.LastUsedAt).HasColumnName("last_used_at");
        builder.Property(row => row.IsHidden).HasColumnName("is_hidden");
    }
}
