using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229063913_AddKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "key",
            schema: "core",
            columns: table => new
            {
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                fingerprint = table.Column<string>(type: "text", nullable: false, collation: "C"),
                name = table.Column<string>(type: "text", nullable: false),
                addresses = table.Column<string[]>(type: "text[]", nullable: false),
                algorithm = table.Column<string>(type: "text", nullable: false),
                issuer = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                public_data = table.Column<byte[]>(type: "bytea", nullable: false),
                key_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                secret_protected = table.Column<byte[]>(type: "bytea", nullable: true),
                is_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_key", x => new { x.principal_id, x.id });
                table.CheckConstraint("CK_key_kind", "kind IN ('smime', 'openpgp')");
                table.ForeignKey(
                    name: "FK_key_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_key_principal_id_fingerprint",
            schema: "core",
            table: "key",
            columns: new[] { "principal_id", "fingerprint" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "key",
            schema: "core");
    }
}
