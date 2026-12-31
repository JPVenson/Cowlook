using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class IdentityEntityConfiguration : IEntityTypeConfiguration<IdentityEntity>
{
    public void Configure(EntityTypeBuilder<IdentityEntity> builder)
    {
        builder.ToTable("identity", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.Address }).IsUnique();
        builder.HasIndex(row => row.AccountId, "IX_identity_default").IsUnique().HasFilter("is_default");

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Address).HasColumnName("address");
        builder.Property(row => row.DisplayName).HasColumnName("display_name");
        builder.Property(row => row.ReplyTo).HasColumnName("reply_to");
        builder.Property(row => row.Origin).HasColumnName("origin");
        builder.Property(row => row.IsDefault).HasColumnName("is_default");
        builder.Property(row => row.SignatureForNew).HasColumnName("signature_for_new");
        builder.Property(row => row.SignatureForReply).HasColumnName("signature_for_reply");
        builder.Property(row => row.LastUsedAt).HasColumnName("last_used_at");
        builder.Property(row => row.SentFolder).HasColumnName("sent_folder");
        builder.Property(row => row.IsHidden).HasColumnName("is_hidden");
        builder.Property(row => row.Verification).HasColumnName("verification");
    }
}
