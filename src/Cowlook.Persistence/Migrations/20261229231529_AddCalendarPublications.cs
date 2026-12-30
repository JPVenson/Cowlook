using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229231529_AddCalendarPublications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "calendar_publication",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                secret_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                protected_secret = table.Column<byte[]>(type: "bytea", nullable: false),
                detail = table.Column<string>(type: "text", nullable: false),
                language = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar_publication", x => new { x.account_id, x.calendar_id });
                table.ForeignKey(
                    name: "FK_calendar_publication_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_calendar_publication_container_account_id_calendar_id",
                    columns: x => new { x.account_id, x.calendar_id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_calendar_publication_secret_hash",
            schema: "core",
            table: "calendar_publication",
            column: "secret_hash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "calendar_publication",
            schema: "core");
    }
}
