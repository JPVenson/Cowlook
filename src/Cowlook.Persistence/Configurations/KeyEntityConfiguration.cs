using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class KeyEntityConfiguration : IEntityTypeConfiguration<KeyEntity>
{
    public void Configure(EntityTypeBuilder<KeyEntity> builder)
    {
        builder.ToTable("key", Schemas.Core, table => table.HasCheckConstraint("CK_key_kind", "kind IN ('smime', 'openpgp')"));
        builder.HasKey(row => new { row.PrincipalId, row.Id });
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.PrincipalId, row.Fingerprint }).IsUnique();
        builder.HasIndex(row => row.PublishedAs).HasMethod("gin");

        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Kind).HasColumnName("kind");
        builder.Property(row => row.Fingerprint).HasColumnName("fingerprint").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Name).HasColumnName("name");
        builder.PrimitiveCollection(row => row.Addresses).HasColumnName("addresses");
        builder.Property(row => row.Algorithm).HasColumnName("algorithm");
        builder.Property(row => row.Issuer).HasColumnName("issuer");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.ExpiresAt).HasColumnName("expires_at");
        builder.Property(row => row.PublicData).HasColumnName("public_data");
        builder.PrimitiveCollection(row => row.KeyIds).HasColumnName("key_ids");
        builder.Property(row => row.ProtectedSecret).HasColumnName("secret_protected");
        builder.Property(row => row.IsConfirmed).HasColumnName("is_confirmed");
        builder.Property(row => row.AddedAt).HasColumnName("added_at");
        builder.PrimitiveCollection(row => row.PublishedAs).HasColumnName("published_as").HasDefaultValueSql("'{}'");
    }
}
