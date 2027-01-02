using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20270101230540_DmarcReports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "dmarc_mailbox",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                address = table.Column<string>(type: "text", nullable: false),
                after_reading = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                unreadable = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dmarc_mailbox", x => x.account_id);
                table.CheckConstraint("CK_dmarc_mailbox_after_reading", "after_reading IN ('keep', 'markRead', 'trash')");
                table.ForeignKey(
                    name: "FK_dmarc_mailbox_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "dmarc_report",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                domain = table.Column<string>(type: "text", nullable: false),
                reporter = table.Column<string>(type: "text", nullable: false),
                report_key = table.Column<string>(type: "text", nullable: false),
                begins_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                policy = table.Column<string>(type: "text", nullable: false),
                percent = table.Column<int>(type: "integer", nullable: false),
                is_testing = table.Column<bool>(type: "boolean", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_verified = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dmarc_report", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_dmarc_report_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "dmarc_row",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                report_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                source = table.Column<IPAddress>(type: "inet", nullable: false),
                count = table.Column<long>(type: "bigint", nullable: false),
                disposition = table.Column<string>(type: "text", nullable: false),
                is_dkim_aligned = table.Column<bool>(type: "boolean", nullable: false),
                is_spf_aligned = table.Column<bool>(type: "boolean", nullable: false),
                header_from = table.Column<string>(type: "text", nullable: false),
                dkim_domain = table.Column<string>(type: "text", nullable: true),
                dkim_selector = table.Column<string>(type: "text", nullable: true),
                dkim_result = table.Column<string>(type: "text", nullable: false),
                spf_domain = table.Column<string>(type: "text", nullable: true),
                spf_result = table.Column<string>(type: "text", nullable: false),
                override_reason = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dmarc_row", x => new { x.account_id, x.report_id, x.number });
                table.ForeignKey(
                    name: "FK_dmarc_row_dmarc_report_account_id_report_id",
                    columns: x => new { x.account_id, x.report_id },
                    principalSchema: "core",
                    principalTable: "dmarc_report",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_dmarc_report_account_id_domain_begins_at",
            schema: "core",
            table: "dmarc_report",
            columns: new[] { "account_id", "domain", "begins_at" });

        migrationBuilder.CreateIndex(
            name: "IX_dmarc_report_account_id_domain_reporter_report_key",
            schema: "core",
            table: "dmarc_report",
            columns: new[] { "account_id", "domain", "reporter", "report_key" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "dmarc_mailbox",
            schema: "core");

        migrationBuilder.DropTable(
            name: "dmarc_row",
            schema: "core");

        migrationBuilder.DropTable(
            name: "dmarc_report",
            schema: "core");
    }
}
