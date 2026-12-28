using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class CalendarItemEntityConfiguration : IEntityTypeConfiguration<CalendarItemEntity>
{
    public void Configure(EntityTypeBuilder<CalendarItemEntity> builder)
    {
        builder.ToTable("calendar_item", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.ObjectId, row.ItemKey });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Object).WithMany().HasForeignKey(row => new { row.AccountId, row.ObjectId }).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.ObjectId).HasColumnName("object_id");
        builder.Property(row => row.ItemKey).HasColumnName("item_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Summary).HasColumnName("summary").HasDocument();
        builder.Property(row => row.SearchText).HasColumnName("search_text");
    }
}
