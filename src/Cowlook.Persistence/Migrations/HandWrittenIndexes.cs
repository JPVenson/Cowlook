using Microsoft.EntityFrameworkCore.Migrations;

namespace Cowlook.Persistence.Migrations;

/// <summary>Indexes that the model cannot express. The initial migration calls this at its end.</summary>
internal static class HandWrittenIndexes
{
    public static void Create(MigrationBuilder migrationBuilder) =>
        // A key can exceed the size limit of an index entry, so its hash is unique instead.
        migrationBuilder.Sql("""
            CREATE UNIQUE INDEX "IX_container_account_id_kind_remote_key"
                ON core.container (account_id, kind, md5(remote_key));
            """);
}
