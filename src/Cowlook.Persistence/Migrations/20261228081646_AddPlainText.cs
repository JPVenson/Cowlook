using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228081646_AddPlainText : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_plain_text",
            schema: "core",
            table: "draft",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_plain_text",
            schema: "core",
            table: "draft");
    }
}
