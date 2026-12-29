using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229093108_AddAccountCredentials : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "account_credential",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                grant_id = table.Column<string>(type: "text", nullable: false, collation: "C"),
                protected_secret = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                refused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_account_credential", x => x.account_id);
                table.ForeignKey(
                    name: "FK_account_credential_account_account_id",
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
            name: "account_credential",
            schema: "core");
    }
}
