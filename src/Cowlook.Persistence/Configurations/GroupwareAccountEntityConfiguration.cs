using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class GroupwareAccountEntityConfiguration : IEntityTypeConfiguration<GroupwareAccountEntity>
{
    public void Configure(EntityTypeBuilder<GroupwareAccountEntity> builder)
    {
        builder.ToTable("groupware_account", Schemas.Cache);
        builder.HasKey(row => row.AccountId);
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id").ValueGeneratedNever();
        builder.Property(row => row.UserAddresses).HasColumnName("user_addresses");
        builder.Property(row => row.OrganizerAddress).HasColumnName("organizer_address");
        builder.Property(row => row.OrganizerMail).HasColumnName("organizer_mail").HasConversion<string>();
        builder.Property(row => row.Replies).HasColumnName("replies").HasConversion<string>();
        builder.Property(row => row.CanCreateCalendars).HasColumnName("can_create_calendars");
    }
}
