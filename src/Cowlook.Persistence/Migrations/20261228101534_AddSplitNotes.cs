using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228101534_AddSplitNotes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "split_into",
            schema: "cache",
            table: "calendar_object",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "split_key",
            schema: "cache",
            table: "calendar_object",
            type: "text",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_calendar_object_split",
            schema: "cache",
            table: "calendar_object",
            column: "account_id",
            filter: "split_key IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_calendar_object_split",
            schema: "cache",
            table: "calendar_object");

        migrationBuilder.DropColumn(
            name: "split_into",
            schema: "cache",
            table: "calendar_object");

        migrationBuilder.DropColumn(
            name: "split_key",
            schema: "cache",
            table: "calendar_object");
    }
}
