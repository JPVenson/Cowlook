using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230002841_CleanUps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_newsletter",
            schema: "cache",
            table: "message",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "clean_up",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                folder_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                sender = table.Column<string>(type: "text", nullable: true),
                days = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                removed = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_clean_up", x => new { x.account_id, x.id });
                table.CheckConstraint("CK_clean_up_kind", "kind IN ('older', 'newest')");
                table.ForeignKey(
                    name: "FK_clean_up_account_account_id",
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
            name: "clean_up",
            schema: "core");

        migrationBuilder.DropColumn(
            name: "is_newsletter",
            schema: "cache",
            table: "message");
    }
}
