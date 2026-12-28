using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CategoryEntityConfiguration : IEntityTypeConfiguration<CategoryEntity>
{
    public void Configure(EntityTypeBuilder<CategoryEntity> builder)
    {
        builder.ToTable("category", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Keyword });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Keyword).HasColumnName("keyword").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Color).HasColumnName("color");
        builder.Property(row => row.SortOrder).HasColumnName("sort_order");
    }
}
