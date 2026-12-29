using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229121835_AddAccountAuthorization : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "account_id",
            schema: "auth",
            table: "pending_authorization",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "principal_id",
            schema: "auth",
            table: "pending_authorization",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<byte[]>(
            name: "protected_verifier",
            schema: "auth",
            table: "pending_authorization",
            type: "bytea",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "account_id",
            schema: "auth",
            table: "pending_authorization");

        migrationBuilder.DropColumn(
            name: "principal_id",
            schema: "auth",
            table: "pending_authorization");

        migrationBuilder.DropColumn(
            name: "protected_verifier",
            schema: "auth",
            table: "pending_authorization");
    }
}
