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
            CREATE UNIQUE INDEX "IX_calendar_object_account_id_calendar_id_remote_key"
                ON cache.calendar_object (account_id, calendar_id, md5(remote_key));
            CREATE UNIQUE INDEX "IX_contact_account_id_address_book_id_remote_key"
                ON cache.contact (account_id, address_book_id, md5(remote_key));
            """);
}
