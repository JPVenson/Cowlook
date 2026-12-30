using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230000446_PublishedKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string[]>(
            name: "published_as",
            schema: "core",
            table: "key",
            type: "text[]",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.CreateIndex(
            name: "IX_key_published_as",
            schema: "core",
            table: "key",
            column: "published_as")
            .Annotation("Npgsql:IndexMethod", "gin");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_key_published_as",
            schema: "core",
            table: "key");

        migrationBuilder.DropColumn(
            name: "published_as",
            schema: "core",
            table: "key");
    }
}
