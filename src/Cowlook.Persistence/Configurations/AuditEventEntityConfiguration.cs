using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class AuditEventEntityConfiguration : IEntityTypeConfiguration<AuditEventEntity>
{
    public void Configure(EntityTypeBuilder<AuditEventEntity> builder)
    {
        builder.ToTable("event", Schemas.Audit);
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.At);
        builder.HasIndex(row => new { row.PrincipalId, row.At });

        builder.Property(row => row.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(row => row.At).HasColumnName("at");
        builder.Property(row => row.Name).HasColumnName("name");
        builder.Property(row => row.Reason).HasColumnName("reason");
        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.SessionId).HasColumnName("session_id");
        builder.Property(row => row.ClientAddress).HasColumnName("client_address");
        builder.Property(row => row.UserAgent).HasColumnName("user_agent");
        builder.Property(row => row.TraceId).HasColumnName("trace_id");
        builder.Property(row => row.Detail).HasColumnName("detail");
    }
}
