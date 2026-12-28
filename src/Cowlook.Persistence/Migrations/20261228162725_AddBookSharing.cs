using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228162725_AddBookSharing : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "capabilities",
            schema: "cache",
            table: "address_book",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "owner_address",
            schema: "cache",
            table: "address_book",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "capabilities",
            schema: "cache",
            table: "address_book");

        migrationBuilder.DropColumn(
            name: "owner_address",
            schema: "cache",
            table: "address_book");
    }
}
