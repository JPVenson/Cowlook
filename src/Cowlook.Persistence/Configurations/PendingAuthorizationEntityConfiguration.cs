using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class PendingAuthorizationEntityConfiguration : IEntityTypeConfiguration<PendingAuthorizationEntity>
{
    public void Configure(EntityTypeBuilder<PendingAuthorizationEntity> builder)
    {
        builder.ToTable("pending_authorization", Schemas.Auth);
        builder.HasKey(row => row.StateHash);
        builder.HasIndex(row => row.ExpiresAt);

        builder.Property(row => row.StateHash).HasColumnName("state_hash");
        builder.Property(row => row.BackEndId).HasColumnName("back_end_id");
        builder.Property(row => row.ReturnPath).HasColumnName("return_path");
        builder.Property(row => row.IsSharedComputer).HasColumnName("is_shared_computer");
        builder.Property(row => row.CorrelationHash).HasColumnName("correlation_hash");
        builder.Property(row => row.ExpiresAt).HasColumnName("expires_at");
        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.ProtectedVerifier).HasColumnName("protected_verifier");
    }
}
