using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class TrustedSenderEntityConfiguration : IEntityTypeConfiguration<TrustedSenderEntity>
{
    public void Configure(EntityTypeBuilder<TrustedSenderEntity> builder)
    {
        builder.ToTable("trusted_sender", Schemas.Core);
        builder.HasKey(row => new { row.PrincipalId, row.Address });
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.Address).HasColumnName("address").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
    }
}
