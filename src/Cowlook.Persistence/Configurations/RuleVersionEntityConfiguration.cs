using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class RuleVersionEntityConfiguration : IEntityTypeConfiguration<RuleVersionEntity>
{
    public void Configure(EntityTypeBuilder<RuleVersionEntity> builder)
    {
        builder.ToTable("rule_version", Schemas.Core);
        builder.HasKey(row => row.AccountId);
        builder.HasOne(row => row.Account).WithOne().HasForeignKey<RuleVersionEntity>(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(row => row.AccountId).HasColumnName("account_id").ValueGeneratedNever();
        builder.Property(row => row.WrittenRevision).HasColumnName("written_revision").UseCollation(Schemas.ByteOrder);
        builder.Property(row => row.Written).HasColumnName("written");
        builder.Property(row => row.Previous).HasColumnName("previous");
        builder.Property(row => row.IsPreviousGenuine).HasColumnName("is_previous_genuine");
        builder.PrimitiveCollection(row => row.RedirectTargets).HasColumnName("redirect_targets");
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at");
    }
}
