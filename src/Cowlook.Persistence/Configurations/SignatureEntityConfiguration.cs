using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class SignatureEntityConfiguration : IEntityTypeConfiguration<SignatureEntity>
{
    public void Configure(EntityTypeBuilder<SignatureEntity> builder)
    {
        builder.ToTable("signature", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Html).HasColumnName("html");
        builder.Property(row => row.IsTemplate).HasColumnName("is_template");
    }
}
