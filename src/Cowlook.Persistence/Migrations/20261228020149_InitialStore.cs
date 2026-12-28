using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Cowlook.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228020149_InitialStore : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "core");

        migrationBuilder.EnsureSchema(
            name: "cache");

        migrationBuilder.EnsureSchema(
            name: "auth");

        migrationBuilder.EnsureSchema(
            name: "audit");

        migrationBuilder.CreateTable(
            name: "event",
            schema: "audit",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true),
                principal_id = table.Column<Guid>(type: "uuid", nullable: true),
                account_id = table.Column<Guid>(type: "uuid", nullable: true),
                session_id = table.Column<Guid>(type: "uuid", nullable: true),
                client_address = table.Column<string>(type: "text", nullable: true),
                user_agent = table.Column<string>(type: "text", nullable: true),
                trace_id = table.Column<string>(type: "text", nullable: true),
                detail = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_event", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "pending_authorization",
            schema: "auth",
            columns: table => new
            {
                state_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                back_end_id = table.Column<string>(type: "text", nullable: false),
                return_path = table.Column<string>(type: "text", nullable: false),
                is_shared_computer = table.Column<bool>(type: "boolean", nullable: false),
                correlation_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_pending_authorization", x => x.state_hash);
            });

        migrationBuilder.CreateTable(
            name: "principal",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                back_end_id = table.Column<string>(type: "text", nullable: false, collation: "C"),
                subject = table.Column<string>(type: "text", nullable: false, collation: "C"),
                display_name = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_sign_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                mailbox_created_at = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_principal", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "account",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                back_end_id = table.Column<string>(type: "text", nullable: false, collation: "C"),
                back_end_type = table.Column<string>(type: "text", nullable: false),
                subject = table.Column<string>(type: "text", nullable: false, collation: "C"),
                address = table.Column<string>(type: "text", nullable: false),
                display_name = table.Column<string>(type: "text", nullable: true),
                is_primary = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_account", x => x.id);
                table.UniqueConstraint("AK_account_principal_id_id", x => new { x.principal_id, x.id });
                table.ForeignKey(
                    name: "FK_account_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "session",
            schema: "auth",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                authenticator = table.Column<string>(type: "text", nullable: false),
                secret_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                absolute_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_shared_computer = table.Column<bool>(type: "boolean", nullable: false),
                client_address = table.Column<string>(type: "text", nullable: true),
                user_agent = table.Column<string>(type: "text", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                end_reason = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_session", x => x.id);
                table.CheckConstraint("CK_session_end", "(ended_at IS NULL) = (end_reason IS NULL)");
                table.CheckConstraint("CK_session_secret_hash", "octet_length(secret_hash) = 32");
                table.ForeignKey(
                    name: "FK_session_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "suggestion",
            schema: "cache",
            columns: table => new
            {
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                address = table.Column<string>(type: "text", nullable: false),
                display_name = table.Column<string>(type: "text", nullable: true),
                use_count = table.Column<int>(type: "integer", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_hidden = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_suggestion", x => new { x.principal_id, x.address });
                table.ForeignKey(
                    name: "FK_suggestion_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "trusted_sender",
            schema: "core",
            columns: table => new
            {
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                address = table.Column<string>(type: "text", nullable: false, collation: "C"),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_trusted_sender", x => new { x.principal_id, x.address });
                table.ForeignKey(
                    name: "FK_trusted_sender_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_settings",
            schema: "core",
            columns: table => new
            {
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                schema_version = table.Column<int>(type: "integer", nullable: false),
                values = table.Column<string>(type: "jsonb", nullable: false),
                updated_change = table.Column<long>(type: "bigint", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_user_settings", x => x.principal_id);
                table.CheckConstraint("CK_user_settings_size", "octet_length(\"values\"::text) <= 65536");
                table.ForeignKey(
                    name: "FK_user_settings_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "app_password",
            schema: "auth",
            columns: table => new
            {
                grant_id = table.Column<string>(type: "text", nullable: false, collation: "C"),
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                protected_secret = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_withdrawn = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_app_password", x => x.grant_id);
                table.ForeignKey(
                    name: "FK_app_password_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "attendee_reply",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                uid = table.Column<string>(type: "text", nullable: false, collation: "C"),
                occurrence_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                attendee = table.Column<string>(type: "text", nullable: false, collation: "C"),
                written_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_attendee_reply", x => new { x.account_id, x.uid, x.occurrence_key, x.attendee });
                table.ForeignKey(
                    name: "FK_attendee_reply_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "category",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                keyword = table.Column<string>(type: "text", nullable: false, collation: "C"),
                name = table.Column<string>(type: "text", nullable: true),
                color = table.Column<string>(type: "text", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_category", x => new { x.account_id, x.keyword });
                table.ForeignKey(
                    name: "FK_category_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "change_scope",
            schema: "core",
            columns: table => new
            {
                scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                account_id = table.Column<Guid>(type: "uuid", nullable: true),
                generation = table.Column<int>(type: "integer", nullable: false),
                counter = table.Column<long>(type: "bigint", nullable: false),
                changed = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_change_scope", x => x.scope_id);
                table.CheckConstraint("CK_change_scope_scope_id", "scope_id = coalesce(account_id, principal_id)");
                table.ForeignKey(
                    name: "FK_change_scope_account_principal_id_account_id",
                    columns: x => new { x.principal_id, x.account_id },
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumns: new[] { "principal_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_change_scope_principal_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "principal",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "container",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                remote_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                role = table.Column<string>(type: "text", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                missing_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_container", x => new { x.account_id, x.id });
                table.CheckConstraint("CK_container_kind", "kind IN ('mailFolder', 'calendar', 'addressBook')");
                table.ForeignKey(
                    name: "FK_container_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "draft",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                mode = table.Column<string>(type: "text", nullable: false),
                source_id = table.Column<Guid>(type: "uuid", nullable: true),
                in_reply_to = table.Column<string>(type: "text", nullable: true),
                reference_ids = table.Column<string[]>(type: "text[]", nullable: false),
                from_name = table.Column<string>(type: "text", nullable: true),
                from_address = table.Column<string>(type: "text", nullable: false),
                recipients_to = table.Column<string>(type: "jsonb", nullable: false),
                recipients_cc = table.Column<string>(type: "jsonb", nullable: false),
                recipients_bcc = table.Column<string>(type: "jsonb", nullable: false),
                subject = table.Column<string>(type: "text", nullable: false),
                html = table.Column<string>(type: "text", nullable: false),
                importance = table.Column<short>(type: "smallint", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                locked_by = table.Column<Guid>(type: "uuid", nullable: true),
                copy_path = table.Column<string>(type: "text", nullable: true),
                copy_uid_validity = table.Column<long>(type: "bigint", nullable: true),
                copy_uid = table.Column<long>(type: "bigint", nullable: true),
                copy_revision = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_change = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_draft", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_draft_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "groupware_account",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_addresses = table.Column<string[]>(type: "text[]", nullable: false),
                organizer_address = table.Column<string>(type: "text", nullable: true),
                organizer_mail = table.Column<string>(type: "text", nullable: false),
                replies = table.Column<string>(type: "text", nullable: false),
                can_create_calendars = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_groupware_account", x => x.account_id);
                table.ForeignKey(
                    name: "FK_groupware_account_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "identity",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                address = table.Column<string>(type: "text", nullable: false),
                display_name = table.Column<string>(type: "text", nullable: true),
                reply_to = table.Column<string>(type: "text", nullable: true),
                origin = table.Column<string>(type: "text", nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                signature_for_new = table.Column<Guid>(type: "uuid", nullable: true),
                signature_for_reply = table.Column<Guid>(type: "uuid", nullable: true),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_identity", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_identity_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_version",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                written_revision = table.Column<string>(type: "text", nullable: true, collation: "C"),
                written = table.Column<byte[]>(type: "bytea", nullable: true),
                previous = table.Column<byte[]>(type: "bytea", nullable: true),
                is_previous_genuine = table.Column<bool>(type: "boolean", nullable: false),
                redirect_targets = table.Column<string[]>(type: "text[]", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_rule_version", x => x.account_id);
                table.ForeignKey(
                    name: "FK_rule_version_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "send_operation",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                draft_id = table.Column<Guid>(type: "uuid", nullable: false),
                state = table.Column<string>(type: "text", nullable: false),
                stage = table.Column<string>(type: "text", nullable: true),
                from_address = table.Column<string>(type: "text", nullable: false),
                subject = table.Column<string>(type: "text", nullable: false),
                recipients = table.Column<string[]>(type: "text[]", nullable: false),
                internet_message_id = table.Column<string>(type: "text", nullable: false),
                not_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                data_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                bcc_header = table.Column<string>(type: "text", nullable: true),
                problem = table.Column<string>(type: "text", nullable: true),
                detail = table.Column<string>(type: "text", nullable: true),
                warnings = table.Column<string[]>(type: "text[]", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_send_operation", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_send_operation_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "signature",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                html = table.Column<string>(type: "text", nullable: false),
                is_template = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_signature", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_signature_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "snooze",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                internet_message_id = table.Column<string>(type: "text", nullable: false),
                return_path = table.Column<string>(type: "text", nullable: false),
                until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_snooze", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_snooze_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "thread_ref",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                ref_key = table.Column<Guid>(type: "uuid", nullable: false),
                thread_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_thread_ref", x => new { x.account_id, x.ref_key });
                table.ForeignKey(
                    name: "FK_thread_ref_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "address_book",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                is_writable = table.Column<bool>(type: "boolean", nullable: false),
                card_version = table.Column<string>(type: "text", nullable: false),
                checkpoint = table.Column<string>(type: "text", nullable: true),
                compared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_address_book", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_address_book_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_address_book_container_account_id_id",
                    columns: x => new { x.account_id, x.id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "calendar_preference",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                color = table.Column<string>(type: "text", nullable: false),
                name_override = table.Column<string>(type: "text", nullable: true),
                is_visible = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<double>(type: "double precision", nullable: false),
                reminders_enabled = table.Column<bool>(type: "boolean", nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                is_default_task_list = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar_preference", x => new { x.account_id, x.calendar_id });
                table.ForeignKey(
                    name: "FK_calendar_preference_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_calendar_preference_container_account_id_calendar_id",
                    columns: x => new { x.account_id, x.calendar_id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "folder",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                name = table.Column<string>(type: "text", nullable: false),
                total = table.Column<int>(type: "integer", nullable: false),
                unread = table.Column<int>(type: "integer", nullable: false),
                is_selectable = table.Column<bool>(type: "boolean", nullable: false),
                is_shared = table.Column<bool>(type: "boolean", nullable: false),
                updated_change = table.Column<long>(type: "bigint", nullable: false),
                content_change = table.Column<long>(type: "bigint", nullable: false),
                uid_validity = table.Column<long>(type: "bigint", nullable: true),
                uid_next = table.Column<long>(type: "bigint", nullable: true),
                highest_mod_seq = table.Column<long>(type: "bigint", nullable: true),
                covered_from = table.Column<long>(type: "bigint", nullable: true),
                synced_token = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_folder", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_folder_container_account_id_id",
                    columns: x => new { x.account_id, x.id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_folder_folder_account_id_parent_id",
                    columns: x => new { x.account_id, x.parent_id },
                    principalSchema: "cache",
                    principalTable: "folder",
                    principalColumns: new[] { "account_id", "id" });
            });

        migrationBuilder.CreateTable(
            name: "reminder_state",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                uid = table.Column<string>(type: "text", nullable: false, collation: "C"),
                occurrence_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                alarm_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                snoozed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reminder_state", x => new { x.account_id, x.calendar_id, x.uid, x.occurrence_key, x.alarm_key });
                table.ForeignKey(
                    name: "FK_reminder_state_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_reminder_state_container_account_id_calendar_id",
                    columns: x => new { x.account_id, x.calendar_id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_preference",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                uid = table.Column<string>(type: "text", nullable: false, collation: "C"),
                my_day = table.Column<DateOnly>(type: "date", nullable: true),
                sort_order = table.Column<double>(type: "double precision", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_task_preference", x => new { x.account_id, x.calendar_id, x.uid });
                table.ForeignKey(
                    name: "FK_task_preference_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_task_preference_container_account_id_calendar_id",
                    columns: x => new { x.account_id, x.calendar_id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "draft_attachment",
            schema: "core",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                draft_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                media_type = table.Column<string>(type: "text", nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                content_id = table.Column<string>(type: "text", nullable: true),
                source_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_part = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_draft_attachment", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_draft_attachment_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_draft_attachment_draft_account_id_draft_id",
                    columns: x => new { x.account_id, x.draft_id },
                    principalSchema: "core",
                    principalTable: "draft",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "contact",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                address_book_id = table.Column<Guid>(type: "uuid", nullable: false),
                remote_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                remote_name = table.Column<string>(type: "text", nullable: false, collation: "C"),
                remote_version = table.Column<string>(type: "text", nullable: true, collation: "C"),
                raw = table.Column<string>(type: "text", nullable: false),
                uid = table.Column<string>(type: "text", nullable: true, collation: "C"),
                summary = table.Column<string>(type: "jsonb", nullable: true),
                kind = table.Column<string>(type: "text", nullable: true),
                initial = table.Column<char>(type: "character(1)", nullable: false),
                sort_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                search_text = table.Column<string>(type: "text", nullable: false),
                change = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_contact", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_contact_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_contact_address_book_account_id_address_book_id",
                    columns: x => new { x.account_id, x.address_book_id },
                    principalSchema: "cache",
                    principalTable: "address_book",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "calendar",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                server_color = table.Column<string>(type: "text", nullable: true),
                owner_address = table.Column<string>(type: "text", nullable: true),
                access = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                contents = table.Column<int>(type: "integer", nullable: false),
                capabilities = table.Column<long>(type: "bigint", nullable: false),
                is_server_default = table.Column<bool>(type: "boolean", nullable: false),
                checkpoint = table.Column<string>(type: "text", nullable: true),
                compared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_calendar_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_calendar_calendar_preference_account_id_id",
                    columns: x => new { x.account_id, x.id },
                    principalSchema: "core",
                    principalTable: "calendar_preference",
                    principalColumns: new[] { "account_id", "calendar_id" });
                table.ForeignKey(
                    name: "FK_calendar_container_account_id_id",
                    columns: x => new { x.account_id, x.id },
                    principalSchema: "core",
                    principalTable: "container",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "message",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                folder_id = table.Column<Guid>(type: "uuid", nullable: false),
                thread_id = table.Column<Guid>(type: "uuid", nullable: false),
                uid = table.Column<long>(type: "bigint", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                size = table.Column<long>(type: "bigint", nullable: false),
                is_seen = table.Column<bool>(type: "boolean", nullable: false),
                is_flagged = table.Column<bool>(type: "boolean", nullable: false),
                is_answered = table.Column<bool>(type: "boolean", nullable: false),
                is_forwarded = table.Column<bool>(type: "boolean", nullable: false),
                is_draft = table.Column<bool>(type: "boolean", nullable: false),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                is_pinned = table.Column<bool>(type: "boolean", nullable: false),
                has_attachments = table.Column<bool>(type: "boolean", nullable: false),
                is_to_me = table.Column<bool>(type: "boolean", nullable: false),
                invitation_method = table.Column<string>(type: "text", nullable: true),
                importance = table.Column<short>(type: "smallint", nullable: false),
                keywords = table.Column<string[]>(type: "text[]", nullable: false),
                from_name = table.Column<string>(type: "text", nullable: true),
                from_address = table.Column<string>(type: "text", nullable: true),
                to_summary = table.Column<string>(type: "jsonb", nullable: false),
                to_count = table.Column<int>(type: "integer", nullable: false),
                subject = table.Column<string>(type: "text", nullable: true),
                preview = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_message", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_message_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_message_folder_account_id_folder_id",
                    columns: x => new { x.account_id, x.folder_id },
                    principalSchema: "cache",
                    principalTable: "folder",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "calendar_object",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                id = table.Column<Guid>(type: "uuid", nullable: false),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                remote_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                remote_version = table.Column<string>(type: "text", nullable: true, collation: "C"),
                raw = table.Column<string>(type: "text", nullable: false),
                uid = table.Column<string>(type: "text", nullable: true, collation: "C"),
                is_task = table.Column<bool>(type: "boolean", nullable: false),
                status = table.Column<string>(type: "text", nullable: false),
                is_recurring = table.Column<bool>(type: "boolean", nullable: false),
                first_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                series_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expanded_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                indexed_with = table.Column<string>(type: "text", nullable: false),
                change = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar_object", x => new { x.account_id, x.id });
                table.ForeignKey(
                    name: "FK_calendar_object_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_calendar_object_calendar_account_id_calendar_id",
                    columns: x => new { x.account_id, x.calendar_id },
                    principalSchema: "cache",
                    principalTable: "calendar",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "message_detail",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                internet_message_id = table.Column<string>(type: "text", nullable: true),
                reference_ids = table.Column<string[]>(type: "text[]", nullable: false),
                recipients_to = table.Column<string>(type: "jsonb", nullable: false),
                recipients_cc = table.Column<string>(type: "jsonb", nullable: false),
                recipients_bcc = table.Column<string>(type: "jsonb", nullable: false),
                reply_to = table.Column<string>(type: "jsonb", nullable: false),
                sender_name = table.Column<string>(type: "text", nullable: true),
                sender_address = table.Column<string>(type: "text", nullable: true),
                draft_key = table.Column<string>(type: "text", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_message_detail", x => new { x.account_id, x.message_id });
                table.ForeignKey(
                    name: "FK_message_detail_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_message_detail_message_account_id_message_id",
                    columns: x => new { x.account_id, x.message_id },
                    principalSchema: "cache",
                    principalTable: "message",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "calendar_item",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                object_id = table.Column<Guid>(type: "uuid", nullable: false),
                item_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                summary = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar_item", x => new { x.account_id, x.object_id, x.item_key });
                table.ForeignKey(
                    name: "FK_calendar_item_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_calendar_item_calendar_object_account_id_object_id",
                    columns: x => new { x.account_id, x.object_id },
                    principalSchema: "cache",
                    principalTable: "calendar_object",
                    principalColumns: new[] { "account_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "calendar_occurrence",
            schema: "cache",
            columns: table => new
            {
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                object_id = table.Column<Guid>(type: "uuid", nullable: false),
                occurrence_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                item_key = table.Column<string>(type: "text", nullable: false, collation: "C"),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                is_local = table.Column<bool>(type: "boolean", nullable: false),
                starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                start_local = table.Column<string>(type: "text", nullable: false),
                end_local = table.Column<string>(type: "text", nullable: false),
                start_zone = table.Column<string>(type: "text", nullable: true),
                end_zone = table.Column<string>(type: "text", nullable: true),
                source_zone = table.Column<string>(type: "text", nullable: true),
                has_reminder = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_calendar_occurrence", x => new { x.account_id, x.object_id, x.occurrence_key });
                table.ForeignKey(
                    name: "FK_calendar_occurrence_account_account_id",
                    column: x => x.account_id,
                    principalSchema: "core",
                    principalTable: "account",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_calendar_occurrence_calendar_item_account_id_object_id_item~",
                    columns: x => new { x.account_id, x.object_id, x.item_key },
                    principalSchema: "cache",
                    principalTable: "calendar_item",
                    principalColumns: new[] { "account_id", "object_id", "item_key" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_account_primary",
            schema: "core",
            table: "account",
            column: "principal_id",
            unique: true,
            filter: "is_primary");

        migrationBuilder.CreateIndex(
            name: "IX_account_principal_id_back_end_id_subject",
            schema: "core",
            table: "account",
            columns: new[] { "principal_id", "back_end_id", "subject" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_app_password_account_id",
            schema: "auth",
            table: "app_password",
            column: "account_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_calendar_object_account_id_calendar_id",
            schema: "cache",
            table: "calendar_object",
            columns: new[] { "account_id", "calendar_id" });

        migrationBuilder.CreateIndex(
            name: "IX_calendar_object_account_id_uid",
            schema: "cache",
            table: "calendar_object",
            columns: new[] { "account_id", "uid" });

        migrationBuilder.CreateIndex(
            name: "IX_calendar_occurrence_account_id_calendar_id_starts_at_ends_at",
            schema: "cache",
            table: "calendar_occurrence",
            columns: new[] { "account_id", "calendar_id", "starts_at", "ends_at" });

        migrationBuilder.CreateIndex(
            name: "IX_calendar_occurrence_account_id_object_id_item_key",
            schema: "cache",
            table: "calendar_occurrence",
            columns: new[] { "account_id", "object_id", "item_key" });

        migrationBuilder.CreateIndex(
            name: "IX_change_scope_principal_id_account_id",
            schema: "core",
            table: "change_scope",
            columns: new[] { "principal_id", "account_id" });

        migrationBuilder.CreateIndex(
            name: "IX_contact_account_id_address_book_id",
            schema: "cache",
            table: "contact",
            columns: new[] { "account_id", "address_book_id" });

        migrationBuilder.CreateIndex(
            name: "IX_container_account_id_kind_role",
            schema: "core",
            table: "container",
            columns: new[] { "account_id", "kind", "role" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_draft_account_id_updated_at",
            schema: "core",
            table: "draft",
            columns: new[] { "account_id", "updated_at" });

        migrationBuilder.CreateIndex(
            name: "IX_draft_attachment_account_id_draft_id",
            schema: "core",
            table: "draft_attachment",
            columns: new[] { "account_id", "draft_id" });

        migrationBuilder.CreateIndex(
            name: "IX_event_at",
            schema: "audit",
            table: "event",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "IX_event_principal_id_at",
            schema: "audit",
            table: "event",
            columns: new[] { "principal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "IX_folder_account_id_parent_id",
            schema: "cache",
            table: "folder",
            columns: new[] { "account_id", "parent_id" });

        migrationBuilder.CreateIndex(
            name: "IX_identity_account_id_address",
            schema: "core",
            table: "identity",
            columns: new[] { "account_id", "address" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_identity_default",
            schema: "core",
            table: "identity",
            column: "account_id",
            unique: true,
            filter: "is_default");

        migrationBuilder.CreateIndex(
            name: "IX_message_account_id_folder_id_received_at_id",
            schema: "cache",
            table: "message",
            columns: new[] { "account_id", "folder_id", "received_at", "id" },
            descending: new[] { false, false, true, true },
            filter: "NOT is_deleted")
            .Annotation("Npgsql:IndexInclude", new[] { "thread_id", "is_pinned" });

        migrationBuilder.CreateIndex(
            name: "IX_message_account_id_folder_id_uid",
            schema: "cache",
            table: "message",
            columns: new[] { "account_id", "folder_id", "uid" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_message_account_id_thread_id",
            schema: "cache",
            table: "message",
            columns: new[] { "account_id", "thread_id" });

        migrationBuilder.CreateIndex(
            name: "IX_pending_authorization_expires_at",
            schema: "auth",
            table: "pending_authorization",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "IX_principal_back_end_id_subject",
            schema: "core",
            table: "principal",
            columns: new[] { "back_end_id", "subject" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_send_operation_account_id_created_at",
            schema: "core",
            table: "send_operation",
            columns: new[] { "account_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "IX_send_operation_next_attempt_at",
            schema: "core",
            table: "send_operation",
            column: "next_attempt_at",
            filter: "next_attempt_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_session_ended_at",
            schema: "auth",
            table: "session",
            column: "ended_at",
            filter: "ended_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_session_principal_id_created_at",
            schema: "auth",
            table: "session",
            columns: new[] { "principal_id", "created_at" },
            filter: "ended_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_session_secret_hash",
            schema: "auth",
            table: "session",
            column: "secret_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_snooze_until",
            schema: "core",
            table: "snooze",
            column: "until");

        migrationBuilder.CreateIndex(
            name: "IX_thread_ref_account_id_thread_id",
            schema: "cache",
            table: "thread_ref",
            columns: new[] { "account_id", "thread_id" });

        HandWrittenIndexes.Create(migrationBuilder);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "app_password",
            schema: "auth");

        migrationBuilder.DropTable(
            name: "attendee_reply",
            schema: "core");

        migrationBuilder.DropTable(
            name: "calendar_occurrence",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "category",
            schema: "core");

        migrationBuilder.DropTable(
            name: "change_scope",
            schema: "core");

        migrationBuilder.DropTable(
            name: "contact",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "draft_attachment",
            schema: "core");

        migrationBuilder.DropTable(
            name: "event",
            schema: "audit");

        migrationBuilder.DropTable(
            name: "groupware_account",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "identity",
            schema: "core");

        migrationBuilder.DropTable(
            name: "message_detail",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "pending_authorization",
            schema: "auth");

        migrationBuilder.DropTable(
            name: "reminder_state",
            schema: "core");

        migrationBuilder.DropTable(
            name: "rule_version",
            schema: "core");

        migrationBuilder.DropTable(
            name: "send_operation",
            schema: "core");

        migrationBuilder.DropTable(
            name: "session",
            schema: "auth");

        migrationBuilder.DropTable(
            name: "signature",
            schema: "core");

        migrationBuilder.DropTable(
            name: "snooze",
            schema: "core");

        migrationBuilder.DropTable(
            name: "suggestion",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "task_preference",
            schema: "core");

        migrationBuilder.DropTable(
            name: "thread_ref",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "trusted_sender",
            schema: "core");

        migrationBuilder.DropTable(
            name: "user_settings",
            schema: "core");

        migrationBuilder.DropTable(
            name: "calendar_item",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "address_book",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "draft",
            schema: "core");

        migrationBuilder.DropTable(
            name: "message",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "calendar_object",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "folder",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "calendar",
            schema: "cache");

        migrationBuilder.DropTable(
            name: "calendar_preference",
            schema: "core");

        migrationBuilder.DropTable(
            name: "container",
            schema: "core");

        migrationBuilder.DropTable(
            name: "account",
            schema: "core");

        migrationBuilder.DropTable(
            name: "principal",
            schema: "core");
    }
}
