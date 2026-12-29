using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229222410_AddPushTargets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "push_target",
            schema: "auth",
            columns: table => new
            {
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                endpoint = table.Column<string>(type: "text", nullable: false),
                key = table.Column<byte[]>(type: "bytea", nullable: false),
                secret = table.Column<byte[]>(type: "bytea", nullable: false),
                zone = table.Column<string>(type: "text", nullable: false),
                language = table.Column<string>(type: "text", nullable: false),
                shows_details = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_push_target", x => x.session_id);
                table.ForeignKey(
                    name: "FK_push_target_session_session_id",
                    column: x => x.session_id,
                    principalSchema: "auth",
                    principalTable: "session",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_push_target_principal_id",
            schema: "auth",
            table: "push_target",
            column: "principal_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "push_target",
            schema: "auth");
    }
}
