using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class DmarcReportEntityConfiguration : IEntityTypeConfiguration<DmarcReportEntity>
{
    public void Configure(EntityTypeBuilder<DmarcReportEntity> builder)
    {
        builder.ToTable("dmarc_report", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.Id });
        builder.HasIndex(row => new { row.AccountId, row.Domain, row.Reporter, row.ReportKey }).IsUnique();
        builder.HasIndex(row => new { row.AccountId, row.Domain, row.BeginsAt });
        builder.HasOne(row => row.Account).WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Domain).HasColumnName("domain");
        builder.Property(row => row.Reporter).HasColumnName("reporter");
        builder.Property(row => row.ReportKey).HasColumnName("report_key");
        builder.Property(row => row.BeginsAt).HasColumnName("begins_at");
        builder.Property(row => row.EndsAt).HasColumnName("ends_at");
        builder.Property(row => row.Policy).HasColumnName("policy");
        builder.Property(row => row.Percent).HasColumnName("percent");
        builder.Property(row => row.IsTesting).HasColumnName("is_testing");
        builder.Property(row => row.ReceivedAt).HasColumnName("received_at");
        builder.Property(row => row.IsVerified).HasColumnName("is_verified");
    }
}
