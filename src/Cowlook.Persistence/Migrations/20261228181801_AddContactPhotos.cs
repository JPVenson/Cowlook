using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228181801_AddContactPhotos : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "has_photo",
            schema: "cache",
            table: "contact",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        // Contacts that were read before would show their picture only after their next change.
        migrationBuilder.Sql("-- unscoped: a new column of everybody\nUPDATE cache.contact SET has_photo = TRUE WHERE (summary ->> 'HasPhoto')::boolean;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "has_photo",
            schema: "cache",
            table: "contact");
    }
}
