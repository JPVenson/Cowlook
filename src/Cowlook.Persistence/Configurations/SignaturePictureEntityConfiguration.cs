using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class SignaturePictureEntityConfiguration : IEntityTypeConfiguration<SignaturePictureEntity>
{
    public void Configure(EntityTypeBuilder<SignaturePictureEntity> builder)
    {
        builder.ToTable("signature_picture", Schemas.Core);
        builder.HasKey(row => new { row.PrincipalId, row.Id });
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.MediaType).HasColumnName("media_type");
        builder.Property(row => row.Content).HasColumnName("content");
        builder.Property(row => row.AddedAt).HasColumnName("added_at");
    }
}
