using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class PushTargetEntityConfiguration : IEntityTypeConfiguration<PushTargetEntity>
{
    public void Configure(EntityTypeBuilder<PushTargetEntity> builder)
    {
        builder.ToTable("push_target", Schemas.Auth);
        builder.HasKey(row => row.SessionId);
        builder.HasOne(row => row.Session).WithMany().HasForeignKey(row => row.SessionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => row.PrincipalId);

        builder.Property(row => row.SessionId).HasColumnName("session_id").ValueGeneratedNever();
        builder.Property(row => row.PrincipalId).HasColumnName("principal_id");
        builder.Property(row => row.Endpoint).HasColumnName("endpoint");
        builder.Property(row => row.Key).HasColumnName("key");
        builder.Property(row => row.Secret).HasColumnName("secret");
        builder.Property(row => row.Zone).HasColumnName("zone");
        builder.Property(row => row.Language).HasColumnName("language");
        builder.Property(row => row.ShowsDetails).HasColumnName("shows_details");
    }
}
