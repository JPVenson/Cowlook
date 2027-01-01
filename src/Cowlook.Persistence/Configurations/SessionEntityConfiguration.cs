using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class SessionEntityConfiguration : IEntityTypeConfiguration<SessionEntity>
{
    public void Configure(EntityTypeBuilder<SessionEntity> builder)
    {
        builder.ToTable("session", Schemas.Auth, table =>
        {
            table.HasCheckConstraint("CK_session_secret_hash", "octet_length(secret_hash) = 32");
            table.HasCheckConstraint("CK_session_end", "(ended_at IS NULL) = (end_reason IS NULL)");
        });
        builder.HasKey(row => row.Id);
        builder.HasOne<PrincipalEntity>().WithMany().HasForeignKey(row => row.PrincipalId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => row.SecretHash).IsUnique();
        builder.HasIndex(row => new { row.PrincipalId, row.CreatedAt }).HasFilter("ended_at IS NULL");
        builder.HasIndex(row => row.EndedAt).HasFilter("ended_at IS NOT NULL");

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.Authenticator).HasColumnName("authenticator");
        builder.Property(row => row.SecretHash).HasColumnName("secret_hash");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at");
        builder.Property(row => row.LastActivityAt).HasColumnName("last_activity_at");
        builder.Property(row => row.AbsoluteExpiresAt).HasColumnName("absolute_expires_at");
        builder.Property(row => row.IsSharedComputer).HasColumnName("is_shared_computer");
        builder.Property(row => row.ClientAddress).HasColumnName("client_address");
        builder.Property(row => row.UserAgent).HasColumnName("user_agent");
        builder.Property(row => row.Browser).HasColumnName("browser");
        builder.Property(row => row.System).HasColumnName("system");
        builder.Property(row => row.EndedAt).HasColumnName("ended_at");
        builder.Property(row => row.EndReason).HasColumnName("end_reason");
    }
}
