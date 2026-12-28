using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class ContactEntityConfiguration : IEntityTypeConfiguration<ContactEntity>
{
    public void Configure(EntityTypeBuilder<ContactEntity> builder)
    {
        builder.ToTable("contact", Schemas.Cache);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(row => row.AddressBook).WithMany().HasForeignKey(row => new { row.AccountId, row.AddressBookId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.AddressBookId });

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.AddressBookId).HasColumnName("address_book_id");
        builder.Property(row => row.RemoteKey).HasColumnName("remote_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.RemoteName).HasColumnName("remote_name").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.RemoteVersion).HasColumnName("remote_version").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Raw).HasColumnName("raw");
        builder.Property(row => row.Uid).HasColumnName("uid").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Summary).HasColumnName("summary").HasDocument();
        builder.Property(row => row.HasPhoto).HasColumnName("has_photo");
        builder.Property(row => row.Kind).HasColumnName("kind").HasConversion<string>();
        builder.Property(row => row.Initial).HasColumnName("initial");
        builder.Property(row => row.SortKey).HasColumnName("sort_key").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.SearchText).HasColumnName("search_text");
        builder.Property(row => row.Change).HasColumnName("change");
    }
}
