using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class ChangeScopeEntityConfiguration : IEntityTypeConfiguration<ChangeScopeEntity>
{
    public void Configure(EntityTypeBuilder<ChangeScopeEntity> builder)
    {
        builder.ToTable("change_scope", Schemas.Core, table =>
            table.HasCheckConstraint("CK_change_scope_scope_id", "scope_id = coalesce(account_id, principal_id)"));
        builder.HasKey(row => row.ScopeId);
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AccountEntity>().WithMany().HasForeignKey(row => new { row.PrincipalId, row.AccountId })
            .HasPrincipalKey(account => new { account.PrincipalId, account.Id }).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.ScopeId).HasColumnName("scope_id").ValueGeneratedNever();
        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Generation).HasColumnName("generation");
        builder.Property(row => row.Counter).HasColumnName("counter");
        builder.Property(row => row.Changed).HasColumnName("changed").HasJsonColumn();
    }
}
