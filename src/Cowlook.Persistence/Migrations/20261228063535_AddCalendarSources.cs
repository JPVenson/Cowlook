using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228063535_AddCalendarSources : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "calendar_source",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                host = table.Column<string>(type: "text", nullable: false),
                user_name = table.Column<string>(type: "text", nullable: true),
                protected_access = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                tried_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                next_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                problem = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar_source", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_calendar_source_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "calendar_source",
            schema: "core");
    }
}
