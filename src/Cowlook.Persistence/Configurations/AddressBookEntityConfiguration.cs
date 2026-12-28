using Cowlook.Core.Contacts;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class AddressBookEntityConfiguration : IEntityTypeConfiguration<AddressBookEntity>
{
    public void Configure(EntityTypeBuilder<AddressBookEntity> builder)
    {
        builder.ToTable("address_book", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.Container).WithOne().HasForeignKey<AddressBookEntity>(row => new { row.AccountId, row.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Kind).HasColumnName("kind").HasConversion<string>();
        builder.Property(row => row.IsWritable).HasColumnName("is_writable");
        builder.Property(row => row.CardVersion).HasColumnName("card_version").HasConversion<string>();
        builder.Property(row => row.OwnerAddress).HasColumnName("owner_address");
        builder.Property(row => row.Capabilities).HasColumnName("capabilities").HasDefaultValue(AddressBookCapabilities.None);
        builder.Property(row => row.Checkpoint).HasColumnName("checkpoint");
        builder.Property(row => row.ComparedAt).HasColumnName("compared_at");
    }
}
