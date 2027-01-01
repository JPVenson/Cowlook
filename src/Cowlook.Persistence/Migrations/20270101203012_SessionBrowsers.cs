using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20270101203012_SessionBrowsers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "browser",
            schema: "auth",
            table: "session",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "system",
            schema: "auth",
            table: "session",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "browser",
            schema: "auth",
            table: "session");

        migrationBuilder.DropColumn(
            name: "system",
            schema: "auth",
            table: "session");
    }
}
