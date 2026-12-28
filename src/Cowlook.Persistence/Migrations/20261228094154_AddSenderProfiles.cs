using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228094154_AddSenderProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_hidden",
            schema: "core",
            table: "identity",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "sent_folder",
            schema: "core",
            table: "identity",
            type: "uuid",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_hidden",
            schema: "core",
            table: "identity");

        migrationBuilder.DropColumn(
            name: "sent_folder",
            schema: "core",
            table: "identity");
    }
}
