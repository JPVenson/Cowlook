using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal sealed class DmarcRowEntityConfiguration : IEntityTypeConfiguration<DmarcRowEntity>
{
    public void Configure(EntityTypeBuilder<DmarcRowEntity> builder)
    {
        builder.ToTable("dmarc_row", Schemas.Core);
        builder.HasKey(row => new { row.AccountId, row.ReportId, row.Number });
        builder.HasOne(row => row.Report).WithMany(report => report.Rows).HasForeignKey(row => new { row.AccountId, row.ReportId }).OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.ReportId).HasColumnName("report_id");
        builder.Property(row => row.Number).HasColumnName("number").ValueGeneratedNever();
        builder.Property(row => row.Source).HasColumnName("source");
        builder.Property(row => row.Count).HasColumnName("count");
        builder.Property(row => row.Disposition).HasColumnName("disposition");
        builder.Property(row => row.IsDkimAligned).HasColumnName("is_dkim_aligned");
        builder.Property(row => row.IsSpfAligned).HasColumnName("is_spf_aligned");
        builder.Property(row => row.HeaderFrom).HasColumnName("header_from");
        builder.Property(row => row.DkimDomain).HasColumnName("dkim_domain");
        builder.Property(row => row.DkimSelector).HasColumnName("dkim_selector");
        builder.Property(row => row.DkimResult).HasColumnName("dkim_result");
        builder.Property(row => row.SpfDomain).HasColumnName("spf_domain");
        builder.Property(row => row.SpfResult).HasColumnName("spf_result");
        builder.Property(row => row.OverrideReason).HasColumnName("override_reason");
    }
}
