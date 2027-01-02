# 06 Data model and storage

> cowlook | architecture | 2026-12-28 | status: draft v2, cut to the R1 deliveries; mail, sending, rules, calendars, tasks and contacts are built with 34 tables

### State of the implementation, 2026-12-28

PostgreSQL with migrations is the only store of data; opened messages, uploads and messages on their way out are files. The one
migration `InitialStore` creates the tables below, `AddCalendarSources` one more, `AddPlainText` the column `is_plain_text` of `core.draft`, `AddSenderProfiles` the columns `is_hidden` and `sent_folder` of `core.identity`, `AddSplitNotes` the columns `split_key` and `split_into` of `cache.calendar_object`, `AddFolderRights` the column `rights` of `cache.folder`, `AddContactPhotos` the column `has_photo` of `cache.contact`, `AddTimeProposals` the column `proposal` and `AddReceiptRequests` the column `requests_receipt` of `core.draft`; `SignaturePictures` adds a table and `SenderVerification` the column `verification` of `core.identity` after v0.0.2. Since that release nothing is replaced any more. What the model of EF Core cannot
express is in `Migrations/HandWrittenIndexes.cs`. Layers 1 to 5 of section 10 work and are tested.

| Table | Columns besides the owner and the id |
|---|---|
| `core.principal` | `back_end_id`, `subject`, `display_name`, `created_at`, `last_sign_in_at`, `mailbox_created_at` (another value means another mailbox) |
| `core.account` | `back_end_id`, `back_end_type`, `subject`, `address`, `display_name`, `is_primary`, `sort_order`, `created_at` |
| `core.change_scope`, `core.user_settings`, `core.container` | as in 4.7, 4.10, 4.4 |
| `core.trusted_sender` | key `(principal_id, address)`; `created_at` |
| `core.key` | key `(principal_id, id)`, unique `fingerprint`; `kind`, `name`, `addresses`, `algorithm`, `issuer`, `created_at`, `expires_at`, `public_data`, `key_ids`, `secret_protected` (null for keys of other people), `is_confirmed`, `added_at`, `published_as` (names in the key directory, `hash@domain`; empty for a key that is not published). The secret is encrypted with a key derived from the passphrase (PBKDF2, 600,000 rounds; AES-256-GCM) and then with the key ring (`03` 9) |
| `core.identity` | `address` (unique in the account; also a pattern such as `*@example.org`), `is_hidden`, `sent_folder`, `display_name`, `reply_to`, `origin` (`system`, `user`, `remembered`), `is_default`, `signature_for_new`, `signature_for_reply` (null: as the account, whose choice is in the settings as `mail.compose.signatures`; the empty id: none), `last_used_at`, `verification` (the last clear answer of the mail server, `confirmed` or `denied`) |
| `core.signature` | `name`, `html`, `is_template` (a text to insert while writing, not a signature) |
| `core.signature_picture` | key `(principal_id, id)`; `media_type`, `content` (at most 512 KB), `added_at`. The HTML of signatures and templates names it as `cid:<id>@signature.cowlook`. The daily clean-up removes those older than two days that none of them names |
| `core.category` | key `(account_id, keyword)`; `name`, `color`, `sort_order`. Without rows the five usual ones apply |
| `core.snooze` | `internet_message_id`, `return_path`, `until` (`04` 10.7) |
| `core.clean_up` | `folder_id`, `kind` (`older`, `newest`), `sender` (in lower case, or null), `days`, `created_at`, `last_run_at`, `removed` (`ui-02` 8.15) |
| `core.draft` | `mode`, `source_id`, `in_reply_to`, `reference_ids`, `from_name`, `from_address`, `recipients_to`, `recipients_cc`, `recipients_bcc`, `subject`, `html`, `is_plain_text`, `importance`, `revision`, `proposal` (the calendar part of a message that proposes another time; 09, 10.4a), `locked_by` (the send), `copy_path`, `copy_uid_validity`, `copy_uid`, `copy_revision`, `created_at`, `updated_at`, `updated_change` |
| `core.draft_attachment` | `draft_id`, `name`, `media_type`, `size`, `content_id`, `source_id` and `source_part` for a part of another message |
| `core.send_operation` | `draft_id`, `state`, `stage`, `from_address`, `subject`, `recipients`, `internet_message_id`, `not_before`, `deadline`, `next_attempt_at`, `attempts`, `data_started_at`, `bcc_header`, `problem`, `detail`, `warnings`, `created_at`, `finished_at`, `part_of` (the operation whose copy for one hidden recipient this is; it waits without `next_attempt_at` until that one is done) |
| `core.rule_version` | key `account_id`; `written_revision`, `written` (the last script of cowlook), `previous`, `is_previous_genuine`, `redirect_targets`, `updated_at` |
| `core.calendar_preference` | key `(account_id, calendar_id)`; `color`, `name_override`, `is_visible`, `sort_order`, `reminders_enabled`, `is_default`, `is_default_task_list` |
| `core.reminder_state` | key `calendar_id`, `uid`, `occurrence_key`, `alarm_key`; `snoozed_until` (null: dismissed), `expires_at`, `updated_at` |
| `core.task_preference` | key `calendar_id`, `uid`; `my_day`, `sort_order`, `updated_at`: what no calendar server can store |
| `core.attendee_reply` | key `uid`, `occurrence_key`, `attendee`; `written_at`: when an answer was written, so that an older mail opened later does not win |
| `auth.session`, `auth.pending_authorization` | as in 4.2, with fewer columns; the cookie holds only the secret, so `secret_hash` is unique |
| `auth.app_password` | key `grant_id`; `protected_secret`, `created_at`, `is_withdrawn` |
| `auth.push_target` | key `session_id`, goes with it; `principal_id`, `endpoint`, `key`, `secret`, `zone`, `language`, `shows_details`: a browser that is told about news while no tab is open (10, 7.4) |
| `cache.folder` | `parent_id`, `name`, `total`, `unread`, `is_selectable`, `is_shared`, `rights` (flags, for folders of others), `updated_change`, `content_change`, and how far it was read: `uid_validity`, `uid_next`, `highest_mod_seq`, `covered_from`, `synced_token` |
| `cache.message` | `folder_id`, `thread_id`, `uid`, `received_at`, `sent_at`, `size`, eight marks, `has_attachments`, `files` (the names of the first ten attachments, also part of the text for the search), `is_to_me`, `invitation_method`, `is_newsletter` (the message has `List-Unsubscribe`), `importance`, `keywords`, `from_name`, `from_address`, `to_summary`, `to_count`, `subject`, `preview` |
| `cache.message_detail` | `internet_message_id`, `reference_ids`, all recipients, `reply_to`, `sender_name`, `sender_address`, `draft_key`, `search_text` |
| `cache.thread_ref` | key `(account_id, ref_key)`; `thread_id` |
| `cache.groupware_account` | key `account_id`; `user_addresses`, `organizer_address`, `organizer_mail`, `replies`, `can_create_calendars` |
| `cache.calendar` | `name`, `description`, `server_color`, `owner_address`, `access`, `kind`, `contents` (events, tasks or both), `capabilities`, `is_server_default`, `checkpoint`, `compared_at` |
| `cache.calendar_object` | `calendar_id`, `remote_key`, `remote_version`, `raw`, `uid`, `is_task`, `status`, `is_recurring`, `first_start`, `series_end`, `expanded_until`, `indexed_with`, `change`, `split_key` and `split_into` (a division of the series that has begun, 09 8.7) |
| `cache.calendar_item` | key `object_id`, `item_key` (empty, or the occurrence that differs); `summary` (jsonb): what cards and lists show; `search_text`: folded words of an event, null for a task |
| `cache.calendar_occurrence` | key `object_id`, `occurrence_key`; `item_key`, `calendar_id`, `kind`, `is_local`, `starts_at`, `ends_at`, `start_local`, `end_local`, `start_zone`, `end_zone`, `source_zone`, `has_reminder` |
| `cache.address_book` | `name`, `kind`, `is_writable`, `card_version`, `checkpoint`, `compared_at` |
| `cache.contact` | `address_book_id`, `remote_key`, `remote_name`, `remote_version`, `raw`, `uid`, `summary` (jsonb), `kind`, `initial`, `sort_key`, `search_text`, `change` |
| `cache.suggestion` | key `(principal_id, address)`; `display_name`, `use_count`, `last_used_at`, `is_hidden` |
| `audit.event` | `at`, `name`, `reason`, `principal_id`, `account_id`, `session_id`, `client_address`, `user_agent`, `trace_id`, `detail` (jsonb) |

`core.rule_version` holds nothing about what was read last: that lives in the memory of the server and is asked for again after a
restart. A line that begins with **Today** in the sections below says where else the build differs.

This document owns every database table, the blob and spool directories, full-text search, retention and purge. HTTP resources are defined in `05-unified-api.md`, configuration keys in `12-configuration-and-operations.md`. **Proposed** marks a choice that is not in the decision log; Gn names the spike that settles a point; "unverified" marks behaviour nobody executed. Section 12.1 says which SQL was run and which was not.

## 1. Requirements covered

| Requirement or decision | Where |
|---|---|
| REQ-ARCH-03, REQ-ARCH-04 (one unified store behind the API, server-side synchronisation) | 4.4 to 4.7, 5 |
| REQ-CONN-01 to REQ-CONN-03, D-12 (several back ends and accounts) | 3.3, 4.1, 10 |
| REQ-UI-02 to REQ-UI-05, REQ-IMP-06, D-36 (folders and messages, rules, settings, identities, signatures) | 4.4, 4.5, 4.9 to 4.11 |
| REQ-CAL-02, D-26 (one range query over all calendars) | 4.12 |
| D-08, D-61, D-62 (durable and rebuildable data, dump) | 2.2, 4.4, 13 |
| D-10, D-48 (temporary app password, credential custody) | 4.2, 4.3 |
| D-17, D-24, D-67 (checkpoints, message identity, incarnation) | 4.4, 6, 9.3 |
| D-18, D-19, D-105, D-108 (outbox, send stages) | 4.8 |
| D-20, D-28, D-58, D-107 (change counters, state tokens) | 5 |
| D-21, D-22, D-53, D-66 (grants, signatures, rule history, audit) | 4.9, 4.11, 4.15 |
| D-23, D-74 (PostgreSQL only, search, blob cache, group table) | 7, 8 |
| D-49, D-50 (isolation, retention, purge) | 9, 10 |

## 2. Overview

### 2.1 Schemas

PostgreSQL 18 (Proposed; `01-system-overview.md` O-13). One database with four schemas. **The schema of a table is its class**, so the dump selector is a list of schemas and nobody has to maintain a list of tables. *Proposed.*

| Schema | Class (D-08) | Content | In the dump |
|---|---|---|---|
| `core` | durable | principals, accounts, durable credentials, container ids, drafts, outbox, identities, settings, the previous rule script, per-user calendar data | yes |
| `audit` | durable, append-only | audit log | yes |
| `auth` | rebuildable by signing in again | sessions, temporary app passwords, pending authorisations | no |
| `cache` | rebuildable by synchronising again | everything copied from a back end, suggestion index | no |

Two rules follow from this and are tested (section 15):

1. **No foreign key leads from `core` or `audit` to `auth` or `cache`.** A durable row that means a folder or a calendar refers to `core.container` (4.4).
2. **The foreign keys inside `core` form no cycle**, so a data-only dump loads in dependency order.

### 2.2 Tables by delivery

R1 has 39 tables, the list of `../plan/00-r1-core.md`, section 5, which also names the columns that R1 leaves out. A work package creates only the tables it needs. **Today** `core.instance`, `core.stored_file`, `core.remembered_sender`, `cache.account_state`, `cache.sync_checkpoint`, `cache.message_search`, `cache.thread`, `cache.blob`, `cache.render_marker`, `cache.rule_state` and `cache.calendar_event` do not exist: other tables, files or the memory of the server hold their content, and nothing has missed them yet. In return `core.category`, `core.snooze`, `core.task_preference`, `core.attendee_reply`, `cache.groupware_account` and `cache.calendar_item` exist.

| Area | R1.0 (29) | R1.1 (2) and R1.2 (8) |
|---|---|---|
| People and access (4.1, 4.2) | `core.principal`, `core.account`, `core.instance`, `auth.session`, `auth.app_password`, `auth.pending_authorization`, `cache.account_state` | |
| Changes (4.7) | `core.change_scope` | |
| Mail (4.4 to 4.6) | `core.container`, `cache.folder`, `cache.sync_checkpoint`, `cache.message`, `cache.message_detail`, `cache.message_search`, `cache.thread`, `cache.thread_ref`, `cache.blob`, `cache.render_marker` | |
| Writing (4.8) | `core.draft`, `core.draft_attachment`, `core.stored_file`, `core.send_operation` | |
| Senders, settings (4.9, 4.10) | `core.identity`, `core.remembered_sender`, `core.signature`, `core.user_settings`, `core.trusted_sender` | |
| Rules (4.11) | | R1.1: `core.rule_version`, `cache.rule_state` |
| Calendar (4.12, 4.13) | | R1.2: `core.calendar_preference`, `core.reminder_state`, `cache.calendar`, `cache.calendar_object`, `cache.calendar_event`, `cache.calendar_occurrence` |
| Contacts (4.14) | `cache.suggestion` | R1.2 (*should* in R1.0): `cache.address_book`, `cache.contact` |
| Audit (4.15) | `audit.event` | |

Tables that are described below but **not created in R1**:

| When | Tables |
|---|---|
| after R1 | `core.message_mark`, `core.recent_search`, `core.additional_address`, `cache.remote_fetch`, `cache.tracker_pattern` |
| after R1, only if measurements demand it | `cache.tombstone`, `cache.write_receipt`, `core.operation`, `core.operation_item`, `cache.thread_folder` |
| R2 | `auth.session_credential`, `core.account_credential` |
| R3 | `core.oauth_link`, `cache.push_subscription`, `cache.sync_round_item` |
| in-stack | `core.preference_import` |

Kept outside the database on purpose: the broker's list of grants (a file on its own volume, D-119), the data-protection key ring (its own volume, D-48), rendered message bodies (memory, 7.4), search sessions, sender permissions and the verdicts of sender checks, rate-limit counters (all memory; a restart resets them), client log entries (the structured log, `12` 7.4).

### 2.3 Core entities

```mermaid
erDiagram
    PRINCIPAL ||--|{ ACCOUNT : owns
    PRINCIPAL ||--o{ SESSION : "signs in"
    PRINCIPAL ||--|| USER_SETTINGS : has
    ACCOUNT ||--o| APP_PASSWORD : "works with"
    ACCOUNT ||--o{ CONTAINER : "durable ids"
    ACCOUNT ||--o{ IDENTITY : has
    ACCOUNT ||--o{ SIGNATURE : has
    SIGNATURE |o--o{ IDENTITY : "is used by"
    ACCOUNT ||--o{ RULE_VERSION : keeps
    ACCOUNT ||--o{ THREAD : has
    CONTAINER ||--o| FOLDER : "same id"
    CONTAINER ||--o| CALENDAR : "same id"
    CONTAINER ||--o{ CALENDAR_PREFERENCE : "seen as"
    FOLDER ||--o{ MESSAGE : contains
    THREAD ||--o{ MESSAGE : groups
    MESSAGE ||--|| MESSAGE_DETAIL : "read when opened"
    MESSAGE ||--|| MESSAGE_SEARCH : "found by"
    MESSAGE ||--o{ BLOB : "cached parts"
    ACCOUNT ||--o{ DRAFT : "is written in"
    DRAFT |o--o{ SEND_OPERATION : "is sent by"
    CALENDAR ||--o{ CALENDAR_OBJECT : contains
    CALENDAR_OBJECT ||--o{ CALENDAR_EVENT : "parsed into"
    CALENDAR_OBJECT ||--o{ CALENDAR_OCCURRENCE : "expanded into"
```

## 3. Conventions

### 3.1 Names, types, ids, times

| Topic | Rule |
|---|---|
| Names | snake_case, singular tables; `*_at` is a time, `*_change` a counter value (5), `*_key` a normalised comparison value, `*_hash` a digest |
| Ids | `uuid`, version 7, created in the application with `Guid.CreateVersion7()` (D-24). No database default, so a missing id is an error and not a silent second source. |
| Client-minted ids | drafts, events (`calendar_object`), contacts, operations (D-24, `05` 3.4) |
| Times | `timestamptz` in UTC. Calendar wall-clock values are `timestamp` without zone plus a kind and a zone name (4.12). |
| Text | UTF-8. Remote keys, match keys and other opaque strings use collation `"C"`: comparison by byte, case-sensitive (`13` 8.5). |
| Hashes | `bytea`: 16 bytes for lookup hashes and fingerprints, 32 bytes for content hashes |
| Enumerations | `text` with a CHECK constraint; `smallint` in `cache.message`, where rows are many. No PostgreSQL enum types, because changing them complicates migrations. |
| JSON | `jsonb`, only for values that are read and written as a whole. Each JSON column has one C# type and a member `v` for its version. |
| Secrets | `bytea` columns named `*_protected`: always ciphertext of data protection or of the split-key scheme (D-48) |

### 3.2 Notation in section 4

"PK" is the primary key, "FK" a foreign key with `ON DELETE CASCADE` unless stated, "?" a nullable column, "UQ" a unique constraint or index. Columns that every table of a kind has are not repeated:

| Kind | Implied columns |
|---|---|
| account-owned (A) | `account_id uuid not null`, FK to `core.account` |
| principal-owned (P) | `principal_id uuid not null`, FK to `core.principal` |
| tracked (T) | `updated_change bigint not null` (5.2), the source of the ETag. `created_change` comes only with the full design (5.5) |

### 3.3 Scoping of rows

1. Every table is account-owned, principal-owned or both. Exceptions: `core.instance` and `cache.render_marker` hold no mailbox data; `auth.pending_authorization` can precede the principal; `core.change_scope` carries the `scope_id` of either owner; `audit.event` stores ids without a foreign key, because records outlive the account.
2. A child of an account-owned table repeats `account_id`, and its foreign key is **composite**: `(account_id, message_id)` references `(account_id, id)`. The database therefore refuses a row that points into another account. The key of an account-owned entity is therefore `(account_id, id)`, not `id` alone. Files (`core.stored_file`) belong to the principal and are referenced through `(principal_id, id)`. *Proposed.*
3. No row is shared between accounts, also when two principals link the same mailbox (`03` 2.2).

## 4. Table definitions

Large tables have a column table; small ones share one table with a row each. Classes are those of 2.2.

### 4.1 Principals, accounts, instance

`core.principal`

| Column | Type | Meaning |
|---|---|---|
| `id` | uuid PK | |
| `back_end_id`, `subject` | text "C" | identity of the person (`03` 2.2); UQ where `retired_at` is null |
| `display_name`? | text | from the sign-in profile |
| `created_at`, `last_sign_in_at`? | timestamptz | |
| `retired_at`?, `retire_reason`?, `delete_after`? | timestamptz, text, timestamptz | set when the principal is `deleted` (9.4) or `withheld` until the operator decides (9.3). A retired principal is invisible to every query, so a new one with the same subject can sign in at once. |

`core.account` (P, T under the principal's counter; PK `id`; UQ `(principal_id, id)`; UQ `(principal_id, back_end_id, subject)`; UQ `(principal_id)` where `is_primary`)

| Column | Type | Meaning |
|---|---|---|
| `back_end_id`, `back_end_type`, `subject`, `address`, `display_name`? | text | the type is kept so that an account can be purged after its back end left the configuration |
| `is_primary`, `origin`, `sort_order` | boolean, text, int | origin: `signIn`, `sameCredentials`, `linked`, `configured` (D-12) |
| `connection_state`, `connection_reason`?, `connection_since`? | text, text, timestamptz | `03` section 9; for Graph also `13` 5.3 |
| `created_at`, `last_authenticated_at`?, `last_sign_in_at`? | timestamptz | the last one starts the purge clock of D-50 |
| `incarnation_marker`? | text "C" | opaque value of the provider: Inbox UIDVALIDITY; for Graph tenant, object and Inbox folder id (9.3) |
| `mailbox_created_at`? | timestamptz | creation time of the mailbox from mailcow's sign-in profile and API (R17, read from source; G2) |
| `purge_after`?, `purge_state` | timestamptz, text | next purge time; `none`, `cache` or `account` while a purge runs |

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.oauth_link` (A, R3) | `home_account_id`, `tenant_id`, `object_id`, `account_kind`, `granted_scopes text[]`, `last_renewed_at`? | PK `account_id` |
| `core.instance` | `instance_id uuid`, `schema_version int`, `created_at`, `last_restore_at`? | exactly one row |
| `cache.account_state` (A) | `sync_state`, `sync_done`?, `sync_total`?, `last_activity_at`?, `last_error`? jsonb, `capabilities` jsonb, `quota` jsonb, `organizer_addresses text[]` (R1.2), `harvested_at`? (Sent scan of `09` 13.3) | PK `account_id` |
| `cache.push_subscription` (A, R3) | `subscription_id`, `resource`, `expires_at`, `client_state_protected` | PK `(account_id, subscription_id)` |

Operator commands (`12` 7.2) talk to the running process and need no table (`../plan/00-r1-core.md`, 7.3).

### 4.2 Sessions, temporary app passwords, pending authorisations

`auth.session` (P): PK `id`; UQ `(principal_id, id)`; index `(principal_id, created_at)` where not ended; index `(ended_at)` where ended.

| Column | Type | Meaning |
|---|---|---|
| `authenticator`, `back_end_id`, `bound_subject`? | text | who and how (`03` 3.1) |
| `secret_hash` | bytea(32) | SHA-256 of the session secret in the cookie; no share of a key is stored here (`03` 8.3, D-84) |
| `created_at`, `last_activity_at`, `absolute_expires_at` | timestamptz | activity is written at most once a minute |
| `is_shared_computer` | boolean | the cookie ends with the browser (D-104) |
| `ended_at`?, `end_reason`? | timestamptz, text | on ending, the credentials are deleted; the row stays for the audit retention time |
| `client_address` | inet | at sign-in |
| `browser`?, `system`? | text | **today** codes of a short list, at sign-in; null in rows that are older than the columns. `user_agent` is still there for the rows of earlier releases and is not written any more |

`auth.app_password` holds what the broker handed over at sign-in. Creating, checking and deleting the entry at mailcow is the broker's work, recorded in its own list (`../plan/00-r1-core.md`, 3.5); the server only knows the grant id.

| Column | Type | Meaning |
|---|---|---|
| `grant_id` | text "C" PK | the broker's id; sent as `held` with every call |
| `account_id` | uuid | FK; UQ, one grant per account |
| `secret_protected` | bytea | the app password |
| `created_at`, `last_used_at`? | timestamptz | |

There is a row or there is none; the transitions are in `../plan/00-r1-core.md`, 8.2. The sweeper (9.1) deletes the row when no session is left, the linger is over and no send is pending (D-105), and tells the broker. A row lost in a crash or a restore needs no clean-up here: the grant is then missing from `held`, and the broker removes it.

| Table | Columns | Keys and constraints |
|---|---|---|
| `auth.session_credential` (P, R2) | `session_id`, `account_id`, `secret_protected`, `created_at` | PK `(session_id, account_id)`; FKs `(principal_id, session_id)` and `(principal_id, account_id)`, so a session never holds a credential of a foreign account |
| `auth.pending_authorization` | `state_hash`, `purpose`, `back_end_id`, `session_id`?, `correlation_hash`?, `account_id`?, `verifier_protected`, `requested_scopes`, `return_path`, `created_at`, `expires_at` (10 minutes) | PK `id`; UQ `state_hash`; consumed with `DELETE … RETURNING`, hence single use |

### 4.3 Credential vault and token cache (R2, R3)

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.account_credential` (A, **today** built for passwords) | **today** `grant_id` (another one for every password), `protected_secret`, `created_at`, `refused_at`?; planned `kind` (`durablePassword`, `tokenCache`), `version int` (optimistic concurrency for the token cache), `last_used_at`? | **today** PK `account_id`; planned `(account_id, kind)` |

| Material | Table | Dumped | Deleted when |
|---|---|---|---|
| Temporary app password (R1) | `auth.app_password` | no; the broker removes what is no longer held | last session ended plus linger, or a pending send finished (D-105) |
| Password bound to a session (split key) | `auth.session_credential` | no | session ends |
| Password for work while signed out (operator opt-in) | `core.account_credential` | yes | rejected, purged, or option off |
| Microsoft token cache (R3) | `core.account_credential` | yes | unlinked or purged |
| API key, OAuth2 client secret | files of the broker, never the database | | |
| Key ring, optional certificate | files of the server | | |

### 4.4 Containers, folders, checkpoints

`core.container` (A) gives folders, calendars and address books the **durable ids** of D-61. Settings, identities, rules and calendar preferences refer to it; a cache purge leaves it alone, and the next synchronisation finds the id again through the remote key.

| Column | Type | Meaning |
|---|---|---|
| `id` | uuid | PK `(account_id, id)` |
| `kind` | text | `mailFolder`, `calendar`, `addressBook` |
| `remote_key` | text "C" | IMAP path, DAV href, Graph id, `ics:<id>` for a subscription. UQ `(account_id, kind, md5(remote_key))`; the hash because a key can exceed the index entry limit |
| `role`? | text | sticky folder role (`04` 8.3); UQ `(account_id, kind, role)` |
| `sort_order`? | int | the place in the list the server gave: roles first, then by path, shared ones at the end |
| `position`? | int | the user's order by hand among the folders of one parent (`05` 5.4, `ui-02` 7.2). Null follows after those with a position. Another parent sets it to null |
| `missing_since`? | timestamptz | the back end no longer lists it. The row is deleted 30 days later (*Proposed*), so a faulty listing or a share that is withdrawn for a day does not destroy colours and favourites. A rename changes `remote_key` and keeps the id. |
| `created_at` | timestamptz | |

`cache.folder` (A, T; PK `(account_id, id)`, which is also the FK to `core.container`; fill factor 70)

| Column | Type | Meaning |
|---|---|---|
| `parent_id`?, `name`, `path`, `separator` | | position in the tree |
| `namespace`, `shared_owner`?, `rights`?, `attributes text[]`, `is_subscribed`, `is_selectable`, `keywords_allowed` | | `04` 8.2 |
| `server_total`?, `server_unread`? | int | counters as the server reports them |
| `total`, `unread`, `thread_total`, `thread_unread` | int | counters of the cached rows without those marked deleted, maintained in the writing transaction |
| `complete_down_to`?, `is_complete` | timestamptz, boolean | coverage watermark (`05` section 4) |
| `content_change` | bigint | counter value of the last transaction that touched messages of this folder, **including backfill**; source of `queryState` (5.4) |
| `listed_token`?, `synced_token`? | text | change token of the last listing and of the last completed step (`04` 8.2) |
| `last_opened_at`?, `quarantined_until`?, `quarantine_reason`? | | shared folders on demand; faulty folders |

| Table | Columns | Keys and constraints |
|---|---|---|
| `cache.sync_checkpoint` (A) | `kind` (`folderList`, `mailFolder`, `calendarList`, `calendar`, `addressBookList`, `addressBook`, `rules`, `categories`, `mailboxSettings`), `container_id`?, `cursor text` (opaque and versioned: the JSON of `04` 8.4, a collection tag, a Graph link), `phase`, `round_generation`, `window_start`?, `window_end`?, `last_pass_at`?, `last_full_at`?, `next_attempt_at`?, `last_error`?, `updated_at` | UQ `(account_id, kind, container_id)` with `NULLS NOT DISTINCT` |
| `cache.sync_round_item` (A, R3) | `container_id`, `round_generation`, `remote_key` | PK all. One narrow insert per item a full round delivered; the end of the round compares by anti-join and deletes the rows. Message rows are not rewritten. |

### 4.5 Messages and threads

A message is three rows: the list row, the detail with its attachments, and the search vector. Flag changes then rewrite only the narrow list row and never the search index. *Proposed.*

`cache.message` (A; PK `(account_id, id)`; fill factor 90). It has no `updated_change` in R1: messages have no ETag, so a flag change rewrites the row and no index of a counter.

| Column | Type | Meaning |
|---|---|---|
| `folder_id`, `thread_id` | uuid | FKs `(account_id, …)`; the thread FK is deferred to commit, because merges re-point rows |
| `uid`?, `remote_key`? | bigint, text "C" | exactly one is set (CHECK): IMAP UID, or the Graph id of up to 512 characters |
| `received_at`, `sent_at`?, `size`? | timestamptz, timestamptz, bigint | |
| `is_seen`, `is_flagged`, `is_answered`, `is_forwarded`, `is_draft`, `is_deleted`, `is_pinned`, `has_attachments`, `has_invitation` | boolean | `04` 8.12 |
| `importance`, `kind` | smallint | kind: mail, invitation, cancellation, response, other (`13` 8.2) |
| `keywords`? | text[] | IMAP keywords in lower case. The pin is a keyword (`04` 8.12) |
| `from_name`?, `from_address`?, `from_key`? | text | `from_key` is the match key of `07` 3.2 |
| `to_summary`?, `to_count` | jsonb, smallint | the first three recipients, for the Sent list |
| `subject`?, `preview`? | text | preview at most 255 characters |
| `message_id_hash`?, `fingerprint` | bytea(16) | `04` 8.10, 8.11 |

| Index | Serves |
|---|---|
| `(account_id, folder_id, received_at desc, id desc)` where not deleted | list window, totals, date groups, anchor position |
| the same columns where unread, flagged or pinned | the common filters and "pinned first" |
| UQ `(account_id, folder_id, uid)`; UQ `(account_id, remote_key)` | upsert by key; reading key ranges for a reconcile |
| `(account_id, thread_id)` | opening a conversation |
| `(account_id, folder_id, thread_id, received_at desc, id desc)` where not deleted | conversations of a folder: order, total, groups, aggregates (8.3) |
| `(account_id, fingerprint)`; `(account_id, message_id_hash)` | re-linking cached parts, foreign moves from R2; lookup by Message-ID |

Sorting by sender, subject or size has no index; the server sorts the folder's rows (12.3).

| Table | Columns | Keys and constraints |
|---|---|---|
| `cache.message_detail` (A) | `internet_message_id`?, `in_reply_to`?, `reference_ids text[]`, `recipients` jsonb (to, cc, bcc, reply-to, sender), `delivered_to` jsonb (topmost address per configured delivery header), `structure` jsonb?, `structure_hash`?, `attachments` jsonb (part id, name, media type, size, content id, inline), `change_key`?, `follow_up` jsonb, `provider_flags` jsonb (Graph: classification), `open_facts` jsonb | PK `(account_id, message_id)`, FK |
| `cache.message_search` (A) | `search tsvector` (8) | the same PK and FK; GIN `(account_id, search)` |
| `cache.thread` (A) | `base_subject`, `server_key`?, `message_count` | PK `(account_id, id)`; UQ `(account_id, server_key)` |
| `cache.thread_ref` (A) | `ref_hash bytea(16)`, `thread_id` | PK `(account_id, ref_hash)`; index and FK on the thread |
| `cache.thread_folder` (A, after R1, if needed) | `latest_at`, `latest_message_id`, `message_count`, `unread_count`, `flagged_count`, `pinned_count`, `markers` jsonb (attachments, invitation, importance, keywords), `senders` jsonb (up to five names) | PK `(account_id, thread_id, folder_id)`, FKs; index `(account_id, folder_id, latest_at desc, thread_id desc)` |

`open_facts` is written when a message is first opened: the verdict of the server's authentication header, sender indicators and corrected attachment flags (`10` 4.5). It is null before, because synchronisation does not read these headers (D-45).

### 4.6 Body and rendering metadata; after R1 categories and marks

| Table | Columns | Keys and constraints |
|---|---|---|
| `cache.blob` (A) | `message_id`?, `part_id`, `kind` (`part`, `raw`, `derived`), `content_hash bytea(32)`, `size`, `media_type`?, `fingerprint`?, `structure_hash`?, `created_at`, `last_access_at` | PK `(account_id, id)`; FK to the message, set null; UQ `(account_id, message_id, part_id, kind)`; indexes on `last_access_at`, on `content_hash`, and on `fingerprint` where `message_id` is null (re-linking) |
| `cache.remote_fetch` (A, after R1) | `url_hash`, `outcome` (also negative), `content_hash`?, `media_type`?, `size`?, `fetched_at`, `expires_at` | PK `(account_id, url_hash)` |
| `cache.tracker_pattern` (A, after R1) | `host`, `path_prefix`, `learned_at` | PK all but the time |
| `cache.render_marker` | `content_hash`, `pipeline_version`, `state` (`inProgress`, `poison`), `attempts`, `at` | PK `(content_hash, pipeline_version)`; no user data |
| `core.category` (A; T under the principal's counter; after R1) | `name`, `name_key`, `color`?, `keyword`?, `remote_id`?, `is_favorite`, `sort_order` | PK `(account_id, id)`; UQ on `name_key`, UQ on `keyword` |
| `core.message_mark` (A, after R1) | `message_key` (Graph id, else the fingerprint in hexadecimal), `is_pinned`, `category_ids uuid[]`, `updated_at` | PK `(account_id, message_key)`. Pins and categories where the server does not store them (D-75). Copied into the message row when it is inserted; a category becomes the entry `local:<category id>` of `keywords` |

### 4.7 Change tracking

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.change_scope` | `scope_id` (the principal's or the account's id), `principal_id`, `account_id`?, `generation int`, `counter bigint`, `changed` jsonb (type name of `05` 6.1 to the counter value of its last change) | PK `scope_id`; CHECK that `scope_id` is the account id, else the principal id; fill factor 50 |

The table is durable because durable rows carry counter values; a counter that started again at zero would repeat old ETags.

### 4.8 Drafts, files, outbox

`core.draft` (A, T; also carries `principal_id`; PK `(account_id, id)`). Durable (D-62): until its first copy a draft exists nowhere else.

| Column | Type | Meaning |
|---|---|---|
| `identity_id`?, `from_address`?, `from_display_name`? | uuid, text | `07` 6.3; the FK to the identity is set null |
| `recipients`, `subject`, `importance` | jsonb, text, smallint | to, cc, bcc, reply-to |
| `body_format`, `body` | text | sanitised, light-mode colours (D-34) |
| `quote_state`, `quote_body`?, `source`? | text, text, jsonb | `none`, `attached`, `inlined`, `removed`; the opaque original; kind, message id, Message-ID and references of the source, so that a purge does not break threading |
| `revision`, `saved_at` | int, timestamptz | the revision is the version of `ui-03` 11.1 and the marker of the mailbox copy (`04` 10.3) |
| `copy_state`, `copy_revision`?, `copy_error`?, `copied_at`? | | `none`, `current`, `stale`, `failed` |
| `copy_container_id`?, `copy_uid`?, `copy_uid_validity`? | uuid, bigint, bigint | where the copy in the mailbox lies: folder, UID and UIDVALIDITY from the answer to the append (`04` 10.3). All three or none (CHECK). The message row with this folder and UID is the `messageId` of `mailboxCopy` (`05` 5.8), and completing or discarding deletes exactly this message. With another UIDVALIDITY the copy is searched by the header `X-Cowlook-Draft`. |

**Draft lock.** A draft is locked while a row of `core.send_operation` has `holds_draft` for it. Every transaction that touches a draft or its send takes the change counter of the account first (5.2). That serialises them, so there is no second lock on the draft row and no deadlock between a save and a change of the copy state. The transaction then checks for the send. The lock is not stored on the draft, because a reference in both directions would be a cycle.

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.stored_file` (P) | `account_id`?, `purpose` (`attachment`, `inline`, `signature`, `import`), `name`, `media_type` (detected), `size`, `sha256`, `created_at`, `unreferenced_since`? | PK `(principal_id, id)`; the id is the blob id of `05` 5.7; index `(unreferenced_since)` |
| `core.draft_attachment` (A) | `draft_id`, `id`, `ordinal`, `file_id`?, `source_message_id`?, `source_internet_message_id`?, `source_part_id`?, `name`, `media_type`, `size`, `is_inline`, `content_id`? | PK `(account_id, draft_id, id)`; CHECK: a file or a source (without a part id: the whole message); FK to the file **without** cascade |

The foreign key without cascade is the pin: the database refuses to delete a file that a draft still uses. A signature lists the ids of its pictures in `file_ids`, and the sweep of 9.1 respects them. A part of another message is copied into a stored file before the draft is sent.

`core.send_operation` (A, T; PK `(account_id, id)`) is the outbox (D-108): one row per send.

| Column | Meaning |
|---|---|
| `id`, `request_hash` | the client's operation id; hash of draft id and version, for the repeated request (`05` 3.9 rule 5) |
| `state`, `stage`?, `wait_reason`?, `not_before`?, `deadline_at` | states of `05` 5.9; the deadline is 24 hours after the hand-over (D-105) |
| `draft_id`?, `holds_draft` | UQ `(account_id, draft_id)` where `holds_draft`: one unfinished send per draft |
| `sender` jsonb, `from_key`, `is_own_address` | the frozen `ResolvedSender` of `07` 3.5 |
| `subject`, `recipient_count` | for the outbox list |
| `internet_message_id`, `message_date`? | UQ `(account_id, internet_message_id)`; evidence search of `07` 8.9 |
| `spool_name`?, `spool_size`?, `spool_sha256`? | the composed message (7.3) |
| `attempts`, `data_started_at`?, `submitted_at`?, `server_reply`?, `queue_id`? | `data_started_at` belongs to the current attempt and is cleared before each new one |
| `copy_state`, `copy_container_id`?, `copy_uid`?, `copy_attempts`, `copy_error`? | Sent copy: `pending`, `saved`, `failed`, `byServer` |
| `completion` jsonb, `problem`? jsonb, `warnings`? jsonb | result per step of `07` 8.8; problem objects of `05` 3.10 |
| `created_at`, `updated_at`, `finished_at`?, `expires_at`? | `expires_at` is set when the send becomes final, never for `unknown` |
| after R1: `purpose`, `event_ref`?; R3: `sent_from`?, `provider_data`? | invitation mail sent by cowlook; Microsoft Graph |

Indexes: `(account_id, not_before)` where the state is not final; `(expires_at)`.

| `state` | `stage` | Stage in `07` |
|---|---|---|
| `scheduled`, `queued`, `waiting` | null | `Queued`: not due; due; back-off or login refused for now (D-122) |
| `running` | `building`, `submitting`, `submitted`, `savingCopy`, `completing` | the stage of the same name |
| `done`, `failed`, `canceled`, `unknown` | null | `Done`, `Failed`, `Cancelled`, `Unknown` |

**Full design (after R1, if needed).** `core.operation` as a general durable queue with progress and cursor, of which a send is then one type; `core.operation_item` as ledger of a rule run; `cache.write_receipt` with operation id, request hash and outcome for every immediate write. Only successes and final refusals are stored there; a retryable failure deletes the receipt, so that the same id can be tried again.

### 4.9 Identities and signatures

`core.identity` (A; T under the principal's counter, D-58; PK `(account_id, id)`)

| Column | Type | Meaning |
|---|---|---|
| `pattern`, `pattern_key` | text | address, `*@domain` or `*`; UQ `(account_id, pattern_key)` |
| `display_name`, `reply_to` | text, text[] | |
| `signature_new_id`?, `signature_reply_id`? | uuid | FK `(account_id, …)`, set null (D-66) |
| `sent_container_id`? | uuid | FK to `core.container`, set null |
| `is_default`, `is_hidden`, `sort_order` | | UQ `(account_id)` where `is_default`; CHECK: a default is neither hidden nor a wildcard |
| `origin`, `coverage`, `uncovered_since`? | | `system`, `user`, `imported`; `07` 3.4; the time starts the 30 days of `07` 4.1 |
| `capability`, `evidence`, `rewritten_to`?, `checked_at`? | | `unknown`, `confirmed`, `rewritten`, `denied` |

The index guarantees **at most** one default. That there is at least one is the duty of the identity service, which clears the old flag and sets the new one in one transaction; a test checks it.

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.remembered_sender` (A) | `address`, `address_key`, `display_name`?, `identity_id`?, `first_used_at`, `last_used_at`, `use_count` | PK `(account_id, id)`; UQ on `address_key`; a change bumps the `identity` type |
| `core.signature` (A; T under the principal's counter) | `name`, `name_key`, `html`, `plain_text`, `is_default_new`, `is_default_reply` | PK `(account_id, id)`; UQ `(account_id, name_key)`; UQ `(account_id)` where each flag is set: the account defaults of `07` 6.7. As columns of the account they would close a cycle of foreign keys. `file_ids uuid[]`: its pictures |

### 4.10 Settings and other data of the principal

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.user_settings` | `schema_version`, `values jsonb` (only explicit values, `ui-04` 5.1), `updated_change`, `updated_at` | PK `principal_id`; CHECK of at most 64 KiB |
| `core.recent_search` (P, after R1) | `text_key`, `text` (at most 200 characters), `used_at` | PK `(principal_id, text_key)`; the newest ten are kept |
| `core.trusted_sender` (P) | `kind` (`address`; after R1 `domain`), `value_key`, `account_id`?, `created_at` | PK `(principal_id, id)`; UQ over all of them with `NULLS NOT DISTINCT`; at most 1,000 |
| `core.preference_import` (A, in-stack) | `source`, `state`, `attempts`, `last_attempt_at`?, `report` jsonb | PK `(account_id, source)`; marker of `07` 13 and `ui-04` 5.8 |
| `core.dmarc_mailbox` (A, **today**, WP-224) | `address`, `after_reading`, `created_at`, `last_run_at`?, `last_message_id`?, `unreadable` | PK `account_id` |
| `core.dmarc_report` (A, **today**) | `domain`, `reporter`, `report_key`, `begins_at`, `ends_at`, `policy`, `percent`, `is_testing`, `received_at`, `is_verified` | PK `(account_id, id)`; UQ `(account_id, domain, reporter, report_key)`. Durable, because the messages may be gone |
| `core.dmarc_row` (A, **today**) | `source inet`, `count`, `disposition`, both alignments, `header_from`, domain and result of DKIM and SPF, `override_reason`? | PK `(account_id, report_id, number)`; goes with its report |

View state that roams (favourites, expansion, sort per folder, last calendar view) is part of the settings document. Ids in it that no longer exist are ignored by the client and dropped at the next write.

### 4.11 Rules (R1.1)

| Table | Columns | Keys and constraints |
|---|---|---|
| `cache.rule_state` (A) | `backend_kind`, `ownership` (states of `08` 2.2), `script_name`?, `active_script_name`?, `revision`, `script`? bytea, `rules` jsonb, `auto_reply` jsonb, `forwarding` jsonb, `previous_script` jsonb (name, bytes, findings, whether it is included), `redirect_targets` jsonb, `rules_change`, `auto_reply_change`, `forwarding_change`, `read_at`, `stale_since`? | PK `account_id`. The three `*_change` columns are the ETag sources, so a change of the rules does not invalidate an open automatic-reply form |
| `core.rule_version` (A) | `created_at`, `actor`, `script_name`, `revision`, `content bytea`, `folder_refs` jsonb | PK `account_id`: one previous version (D-109). `folder_refs` maps rule ids to container ids; with `core.identity.sent_container_id` it answers `folders/{folderId}/usage` |
| `core.additional_address` (A, after R1) | `address_key`, `address`, `created_at` | PK `(account_id, address_key)` |

### 4.12 Calendars and events (R1.2)

**Today** the tables have the columns of the head. Events and tasks are both `cache.calendar_object`; what is shown of them is one jsonb document in `cache.calendar_item`, and
an occurrence points to its item. `indexed_with` names the versions of the code and of the time zones, so a new version works out everything anew from `raw`. There is
no `pending_split` and no full-text search over events.

Times: `time_kind` is 0 UTC, 1 zoned, 2 floating, 3 date. `*_local` is the wall-clock value. `*_utc` is exact for kinds 0 and 1; for 2 and 3 it holds the local value as if it were UTC (`09` 8.4).

`cache.calendar` (A, T): PK `(account_id, id)` = FK to `core.container`; columns `name`, `description`?, `server_color`?, `owner_address`?, `kind`, `access`, `capabilities bigint`, `limits` jsonb, `scheduling_organizer_mail` and `scheduling_replies` (each `server`, `client` or `none`; D-27), `is_server_default`, `change_key`?, `check_again` (the marker of `09` 5.3). Its position is a row of `cache.sync_checkpoint`.

`cache.calendar_object` (A, T): one raw resource (`09` 6.3); PK `(account_id, id)`; the id is the event id of the API.

| Column | Type | Meaning |
|---|---|---|
| `calendar_id`, `remote_key`, `remote_version`? | | href and ETag, or Graph id and change key; UQ `(account_id, calendar_id, md5(remote_key))` |
| `uid`, `uid_hash` | text "C", bytea(16) | index `(account_id, uid_hash)`; the hash because a foreign UID can be longer than an index entry |
| `format`, `raw`?, `content_hash` | text, text, bytea | `ics` or `graphJson`; `raw` is null for tasks and for `TooLarge` (above 2 MiB) |
| `parser_version`, `expanded_with`? | int, text | versions of parser, expander and time-zone data that produced the rows below; a job rebuilds rows whose value is not the current one, so the rebuild is resumable |
| `parse_status`, `object_flags` | text, int | `09` 6.3 |
| `pending_split`? | jsonb | "this and following" needs two writes at the server (`09` 8.7). Before the first one the old series' row gets the id and UID of the new series and the occurrence key, in a transaction of its own; the last step clears it. How an interrupted split is finished is specified in `09` 8.7. |
| `is_recurring`, `first_start_utc`?, `series_end_utc`? | | null end: unbounded; index `(account_id, calendar_id, series_end_utc)` where recurring, for expansion outside the window |

`cache.calendar_event` (A): the parsed index; PK `(account_id, object_id, recurrence_key)`, where the key is empty for a single event or series master and the original start for an exception; FK to the object.

| Columns | Meaning |
|---|---|
| `kind`, `summary`, `location`, `description_text`, `description_html`, `status`, `show_as`, `classification`, `categories text[]`, `join_url`, `sequence`, `last_modified_at` | `09` 6.3 |
| `time_kind`, `start_local`, `start_zone`, `start_utc`, `end_local`, `end_zone`, `end_utc`, `source_zone` | both ends |
| `organizer`, `attendees`, `reminders`, `recurrence`, `attachments`, `provider_data` | jsonb |
| `my_role`, `my_response` | the account's own participation |
| `search tsvector` | GIN `(account_id, search)` over summary, location, description and attendee names |

`cache.calendar_occurrence` (A): the materialised window; PK `(account_id, object_id, occurrence_key)`.

| Column | Type | Meaning |
|---|---|---|
| `calendar_id`, `event_key` | uuid, text | FK `(account_id, object_id, event_key)` to the event row that supplies title, state and attendees; the exception's row for a changed occurrence |
| `time_kind`, `start_local`, `end_local`, `start_utc`, `end_utc` | | indexes `(account_id, calendar_id, start_utc)` and `(…, end_utc)` |
| `has_reminder` | boolean | preselects the reminder feed |
| `remote_key`? | text "C" | Graph occurrence id |


A window query is one statement:

```sql
SELECT o.*, e.summary, e.location, e.show_as, e.status, e.my_response, e.categories   -- and the other row fields
  FROM cache.calendar_occurrence o
  JOIN cache.calendar_event e ON (e.account_id, e.object_id, e.recurrence_key)
                               = (o.account_id, o.object_id, o.event_key)
 WHERE o.account_id = ANY (@accounts) AND o.calendar_id = ANY (@calendars)
   AND ( (o.time_kind <= 1 AND o.start_utc < @end AND o.end_utc > @start)
      OR (o.time_kind >= 2 AND o.start_local < @endLocal AND o.end_local > @startLocal) )
   AND o.start_utc < @end + interval '14 hours' AND o.end_utc > @start - interval '14 hours';
```

`@startLocal` and `@endLocal` are the window bounds as wall-clock values in the requested zone, so floating and all-day rows are filtered exactly in the statement itself. The last line lets the index work for all four kinds. Zero-length events at the window start need `end_utc >= @start` when `start_utc = end_utc`; the implementation adds that case.

### 4.13 Per-user calendar data and reminders (R1.2)

They are durable and keyed by the durable calendar id, which stands for the remote key (4.4).

| Table | Columns | Keys and constraints |
|---|---|---|
| `core.calendar_preference` (A) | `calendar_id`, `color`? (palette key or `#rrggbb`), `auto_color`, `sort_order`, `group_name`?, `is_visible`, `name_override`?, `reminders_enabled`?, `updated_at` | PK `(account_id, calendar_id)`; a change bumps the `calendar` type |
| `core.reminder_state` (A) | `calendar_id`, `uid`, `occurrence_key`, `alarm_key`, `dismissed_at`?, `snoozed_until`?, `occurrence_end`, `updated_at` | PK the first four with the account; CHECK: exactly one of the two times; a `uid` or `alarm_key` above 512 bytes is stored as `sha256:<hex>` |
| `core.calendar_source` (A, **today** built; planned as `calendar_subscription`) | `id` (made by the client), `kind` (`Web`, `Server`, `Holidays`, `Birthdays`), `name`, `host`, `user_name`?, `protected_access` (address, user name and password as one encrypted value), `created_at`, `read_at`?, `tried_at`?, `next_at`, `failures`, `problem`? | PK `(account_id, id)`. The keys of its calendars begin with `source/{id}`. A new problem, or the end of one, bumps the `calendar` type; an ordinary look does not. What was read is in the tables of the cache like every calendar |
| `core.calendar_publication` (A, **today** built) | `calendar_id`, goes with the calendar; `secret_hash` (unique, finds it), `protected_secret` (for the owner, who wants to see the address again), `detail`, `language`, `created_at`, `read_at`? | PK `(account_id, calendar_id)` |

### 4.14 Contacts and suggestions

**Today** as in the head. `raw` keeps the card as the server has it, `search_text` is folded like that of messages (section 8) and holds names, addresses, numbers, organisation, notes and postal addresses.

| Table | Columns | Keys and constraints |
|---|---|---|
| `cache.address_book` (A, T) | `name`, `kind` (`personal`, `shared`, `collected`, `directory`), `access`, `owner_address`?, `capabilities` (bit set: rename, delete, share, leave) | PK `(account_id, id)` = FK to `core.container` |
| `cache.contact` (A, T; **today** `has_photo` is a column) | `address_book_id`, `remote_key`, `remote_version`?, `uid`?, `format`, `raw`? (at most 1 MiB), `content_hash`, `parse_status`, `display_name`, `sort_key`, `fields` jsonb (`09` 13.1), `is_list`, `members` jsonb, `has_photo`, `search tsvector` | PK `(account_id, id)`; UQ on book and hash of the remote key; GIN `(account_id, search)` |
| `cache.suggestion` (P) | `address_key` (`list:<contact id>` for a list), `address`?, `display_name`, `name_source`, `kinds` (bit set), `is_list`, `contact_account_id`?, `contact_id`?, `account_ids uuid[]`, `use_count`, `last_used_at`?, `expires_at`? (directory entries), `tokens` text (folded as in 8.1), `is_suppressed` ("forget this person") | PK `(principal_id, id)`; UQ `(principal_id, address_key)`. A prefix search scans the principal's rows, a few thousand at most |

The index as a whole has one token of the principal, type `suggestion` (D-58), which changes at most once a minute; rows carry no counter values.

### 4.15 Audit log

`audit.event`: PK `id`; indexes `(at)`, `(account_id, at)`, `(from_key, at)`.

| Column | Meaning |
|---|---|
| `at`, `event`, `outcome`, `reason`? | names of `03` 12, `07` 12.1, `10` 11.2 |
| `back_end_id`?, `principal_id`?, `account_id`?, `mailbox`? | values without FK |
| `from_key`? | sends from another address |
| `client_address`?, `session_hash`?, `operation_id`?, `correlation_id`? | |
| `data` jsonb | the event's own fields; never a subject, body, recipient or secret (D-53) |

**Append-only.** R1 uses one database role (D-115), and that role is not a superuser. The code contains no statement that changes or deletes an audit row except the retention job, and an architecture test checks this. Every record also goes to the log output, which the database role cannot reach. A second role that enforces this in the database is possible after R1; it would not stop an attacker who can run arbitrary statements.

## 5. Change counter and state tokens

**R1 rule (D-107).** The counters serve three things: the state vector that tells a client *what* changed, the ETags, and `queryState`. No deletion is recorded and nothing is listed "since" a value.

### 5.1 Two scopes

Every account has a counter (D-20), and every principal has one of the same kind (D-58). Types of principal scope: `account`, `settings`, `identity`, `signature`, `trustedSender`, `suggestion`. **Today** only the first two; `identity` counts under the account. Rows of `core.identity` and `core.signature` carry an `account_id`, but their counter values are the principal's. All other types of `05` 6.1 have account scope.

### 5.2 Write transaction

```sql
-- first statement; the row lock serialises all writers of the scope until commit
UPDATE core.change_scope
   SET counter = counter + 1,
       changed = changed || coalesce((SELECT jsonb_object_agg(x, counter + 1) FROM unnest(@types) x), '{}')
 WHERE scope_id = @scope AND generation = @generation
RETURNING counter;                       -- no row: the cache was purged meanwhile, discard the batch

-- … write rows; tracked ones with updated_change = @counter …
```

1. Commit order equals counter order, because the lock is held until commit. No network call happens inside such a transaction.
2. The counter comes first in every transaction, before any other lock; nothing else locks a draft or a folder (4.8). A transaction that needs both scopes locks the principal first, then accounts in id order.
3. If the changed types are known only at the end, the statement runs with an empty list first and `changed` is written last. A step that only advances a checkpoint names no type, so no token changes.
4. The rule covers tracked rows. `auth`, `audit`, `cache.blob` (access times) and the suggestion index are not tracked and take no counter (RT3 of `01`).
5. After the commit the writer publishes scope, type, token and the containers it touched, and for newly delivered mail the message ids (`05` 6.2).

### 5.3 Backfill

Rows inserted by first synchronisation, backfill or a reconcile name no type, so the `message` token does not move. Newly arrived mail and the Inbox head page of a first sign-in use the counter. Backfill always advances `cache.folder.content_change`. **Today** it counts as the type `older`, which is in no state vector. The first pass of a calendar works the same way; when it completes, the calendar row changes and the client loads its window again.

### 5.4 Tokens

| Value | Built from |
|---|---|
| State token | `<generation>.<value in changed>`, for example `3.18422`; a type that is missing there has 0 |
| `queryState` | base64url of a 128-bit hash over the generation, id and `content_change` of every folder in scope and, with date groups, the current date in the requested zone |
| ETag | `<generation>.<updated_change>` for tracked rows; the revision for drafts; the three `*_change` columns for rules and mailbox settings, prefixed with the generation; `updated_change` for the settings document |

`GET states` reads the scope rows of the principal and its accounts in one statement. The **generation** is raised by a cache purge and by `restore-finalize`; every token of the scope then differs, and the client asks everything again.

### 5.5 Full design (after R1, if needed)

`POST sync` (`05` 6.5) needs, in addition: `cache.tombstone` (scope, type, object id, `created_change`, `deleted_change`), `created_change` and `updated_change` with an index on every table the feed covers, messages included, and pruning that remembers the oldest value still covered. The feed then reads

```sql
SELECT id, updated_change AS change,
       CASE WHEN created_change > @start THEN 'created' ELSE 'updated' END AS what
  FROM cache.message WHERE account_id = @account AND updated_change > @position
UNION ALL
SELECT object_id, deleted_change, 'destroyed' FROM cache.tombstone
 WHERE scope_id = @account AND type = 'message'
   AND deleted_change > @position AND created_change <= @position
 ORDER BY change LIMIT @maxChanges + 1;
```

`@start` is the token the client began with, `@position` the end of the previous page. The two conditions need different values (checked on PostgreSQL 18.7): with `@position` in the first, a message created and touched in the interval arrives as `updated`; with `@start` in the second, the deletion of a message delivered on an earlier page is lost.

## 6. Message identity and re-keying

The public id belongs to the row; folder and UID are attributes (D-24).

| Event | What happens to rows | Id |
|---|---|---|
| Move through cowlook | re-keyed from the copy-UID response, statement below | kept |
| Move by another client | R1: the old row is deleted, a new one created, cached parts are re-linked. R2: matched by fingerprint (`04` 8.10), the same statement as above | new; kept from R2 |
| Unmatched move | row deleted, new row | new |
| Move on Graph | `folder_id` changes, `remote_key` stays | kept |
| Copy | new row; blobs are linked by fingerprint and structure hash | new |
| Folder renamed or moved | `core.container.remote_key` and `cache.folder.path` change | all kept |
| UIDVALIDITY changed | rows of the folder deleted | new; the folder id stays |
| Cache purge | all rows deleted, generation raised | messages, events, contacts new; containers kept |
| New revision of a draft in the mailbox | the draft's message row is re-keyed (`04` 10.3) | kept |

```sql
UPDATE cache.message m
   SET folder_id = @target, uid = k.new_uid
  FROM unnest(@ids, @newUids) AS k (id, new_uid)
 WHERE m.account_id = @account AND m.id = k.id;
```

In the same transaction: counters and `content_change` of both folders. Folder counters are adjusted by differences; conversations are computed when they are read (8.3).

Durable data never stores a message id as its only reference. A draft keeps the Message-ID and references of its source, reminder state the UID and occurrence key.

## 7. Files

### 7.1 Directories

Everything the server writes besides its keys lies in `data/` below the root directory (`COWLOOK_ROOT_DIRECTORY`, `/opt/cowlook`), so that everything else can be read-only:

| Directory | Content | Removed |
|---|---|---|
| `cache/messages/<account id>/<message id>.eml` | every message somebody has opened, as the mail server has it | hourly: after `Retention:BodyIdleExpiry` without use, or the longest unused above `Storage:Blobs:QuotaTotal` |
| `files/<account id>/<attachment id>` | uploads of drafts, and the files of a draft of another program that is continued in cowlook | with the draft or the attachment |
| `spool/<operation id>.eml` | the built message, from the first attempt on | when the send ends in any way. After a Sent copy that failed it stays until its row goes, seven days later |
| `spool/*.tmp` | copies for a moment, archives of attachments | when they are closed |

Once an hour cowlook removes files whose row does not exist: messages after an hour, uploads after a day. While the database knows nobody, no upload and no
waiting message is touched, because it is probably the wrong database.

The server does not start if it cannot write to `data/` (`CFG420`, 12).

```
/opt/cowlook/data/
  cache/<account id>/<hh>/<sha256>               evictable: cache.blob
  cache/.staging/                                emptied at start
  spool/files/<principal id>/<hh>/<file id>      durable: core.stored_file (uploads, signature pictures)
  spool/out/<account id>/<operation id>.eml      durable: composed messages of the outbox
  spool/.staging/                                emptied at start
```

`<hh>` is the first byte of the name in hexadecimal. Names come from ids and hashes only, never from a file name (`10` S12). Files are private to the process user. Staging lies beside its target, because the final step is a rename (D-86) and the spool may be a volume of its own (`12` 4.12).

### 7.2 Blob cache

**Today** there is no table and no link by fingerprint. A file belongs to a message id, never changes, and its time of the last use is
the one of the file system. There is no quota for each account and no limit for one item. While the disk is short of space nothing is kept (9.1).

| Topic | Rule |
|---|---|
| Write | Stream into staging while hashing and counting; flush to disk; rename; insert the row. One transfer per part is shared by all waiting requests (`04` 9.2). |
| Read | Look up `(account_id, message_id, part_id)`; open the file; if it is missing, delete the row and fetch again. `last_access_at` is written at most once an hour. |
| Size | Objects above `Storage:Blobs:MaxItemSize` are streamed through and not stored. |
| Eviction | When an account exceeds its quota, or all accounts the total quota, the least recently used rows go until 90 % is reached. Rows unread for `Retention:BodyIdleExpiry` go in any case. |
| Delete | Row first, then the file if no other row of the account has the same hash. A crash between the two leaves an orphan; a weekly sweep compares directory and table. |
| Re-link | A deleted message leaves its blobs with `message_id` null. A new row with equal fingerprint and structure hash takes them over; otherwise they expire. |
| Sharing | Never between accounts (D-49). |

### 7.3 Spool

The spool is durable data outside PostgreSQL. A file is written and flushed before the transaction that names it, and deleted after the transaction that releases it. `spool/out` files live until the operation is final; for `sent-copy-not-saved` seven days longer; for `unknown` without limit. `core.stored_file` rows get `unreferenced_since` when the last reference goes, or at upload; 24 hours later row and file are deleted. If a reference appeared meanwhile, the foreign key stops the deletion.

### 7.4 Rendered bodies

**Today** a message is rendered at every request and kept nowhere.

Rendered HTML lives in a bounded memory cache with the key of `10` 3.7. It is not stored: a new pipeline version then needs no clean-up, and no second clear copy of a body lies on disk.

## 8. Search

**Today** there is no full-text index. `cache.message_detail.search_text` holds subject, sender, recipients and preview, folded: lower case,
without accents. Every word of the query has to occur in it, anywhere, also inside of a word (`LIKE`). Conditions are columns of
`cache.message`. What is in the text of the messages only the mail server knows (`04` 11). Times on a large mailbox were not measured.

### 8.1 One folding function for index and query

`SearchText.Fold` in `Cowlook.Core` applies compatibility normalisation, lower case, removal of combining marks and `ß` to `ss`, and replaces **every character that is not a letter or digit by a space**. The result goes to `to_tsvector('simple', …)`. *Proposed*, for three reasons:

- PostgreSQL's parser keeps an address as one token and reads signs into numbers: `INV-2026/0042 anna@example.com` yields `inv`, `-2026`, `/0042` and the whole address (executed on 18.7), so a search for "2026" or "anna" finds nothing.
- The suggestion index and the query parser need the same folding in C# anyway, so the `unaccent` extension and a custom configuration are not needed.
- Folded terms contain only letters, digits and spaces, so no user input can carry query syntax.

| Weight | Content of `cache.message_search` | Search operator |
|---|---|---|
| A | subject | `subject:` |
| B | sender name and address | `from:` |
| C | recipients (to, cc) | `to:`, `cc:` |
| D | preview, attachment names | |

Events and contacts use the same function without weights.

### 8.2 Index and query

GIN on `(account_id, search)`. The account is part of the index through the extension `btree_gin`, so a common word in other mailboxes costs nothing. The extension is trusted: the database owner installs it without superuser rights (executed).

```sql
SELECT m.id
  FROM cache.message_search s
  JOIN cache.message m ON (m.account_id, m.id) = (s.account_id, s.message_id)
 WHERE s.account_id = ANY (@accounts)
   AND s.search @@ to_tsquery('simple', @query)      -- anna:*B & rechnung:A <-> 2026:A & !entwurf
   AND NOT m.is_deleted                               -- plus the other predicates of the filter
 ORDER BY m.received_at DESC, m.id DESC
 LIMIT @maxSearchResults;
```

| Input | Becomes |
|---|---|
| word | prefix term `word:*` |
| `"a b"` | `a <-> b`, whole words |
| `AND`, `OR`, `NOT` | `&`, `\|`, `!` |
| `from:`, `subject:`, `to:` | the term with its weight letter |
| `hasattachment:`, `received:`, `read:`, `size:`, `category:` | SQL predicates on `cache.message` |

Stage two (body search at the back end) returns remote keys, which are mapped to rows through the unique indexes and merged in memory; hits outside the cache are fetched first (`04` 8.6).

Limits, to be stated in the user documentation: no stemming; no match inside a word; languages written without spaces match only from the start of a run; "mueller" does not find "müller". A trigram index for matches inside words is not in R1, because the body search covers most of the need; it can be added as another index.

### 8.3 Date groups, totals, positions

**Today** the server reads id, time and conversation of all rows that match, sorts and groups them in memory, and keeps the result for five
minutes under the `queryState`. The rows of a page are read by id.

The server computes the bucket boundaries in the display zone (NodaTime) and passes them as an ascending array:

```sql
SELECT width_bucket(received_at, @bounds) AS bucket, count(*)
  FROM cache.message
 WHERE account_id = @account AND folder_id = @folder AND NOT is_deleted
 GROUP BY 1;
```

The sum is the total. The position of an anchor is the count of rows with `(received_at, id) > (@anchorAt, @anchorId)`. A page is read as ids from the list index first and joined to the rows afterwards, because a plain `OFFSET` reads every skipped row. A scope of several folders merges the first rows of each folder's index.

**Conversations** are grouped from the message rows; no aggregate is stored. One statement gives order, total and positions, and `width_bucket` over its result gives the groups:

```sql
SELECT thread_id, max(received_at) AS latest_at
  FROM cache.message
 WHERE account_id = @account AND folder_id = @folder AND NOT is_deleted
 GROUP BY thread_id ORDER BY latest_at DESC, thread_id DESC;
```

The covering index of 4.5 answers it without reading rows. The server keeps the result in memory per open list and `queryState`; the aggregates (count, unread, senders, marks) are read only for the 100 conversations of a page. The first page before the full order is known comes from the date index, skipping messages that have a newer one of the same thread in the folder.

## 9. Retention, purge, incarnation, deletion

### 9.1 Jobs

**Today** these run every hour: opened messages, sends seven days after their end, drafts nobody has touched after a day, the cache of accounts nobody uses
(`Retention:AccountPurgeAfter`, or seven days when their back end left the configuration), folders that have been missing for 30 days, and files without a row.
Ended sessions, pending authorisations and audit entries go every five minutes. The app password of an unused account is given back first, unless a message still waits. If the broker says that
the mailbox is gone, the cache is emptied at once. A recreated mailbox gets a new principal at the next sign-in, and the old one is deleted with its files. Missing: the durable data 30 days after a mailbox is gone, because the broker
does not tell a deleted mailbox from one that is switched off.

One supervised job (D-38) runs every `Retention:SweepInterval`. Every step works in batches and is repeatable.

| Data | Removed | Setting (`12` 4.12) |
|---|---|---|
| Cached bodies and attachments | unread for 14 days, or by quota | `Retention:BodyIdleExpiry` |
| Whole cache of an account | 30 days after the last sign-in; at once when the mailbox is gone or its incarnation changed; on request | `Retention:AccountPurgeAfter` |
| Cache of an account whose back end left the configuration; of a linked account in "attention required" | after 7 days | `Retention:RemovedBackEndGrace`, `Retention:AttentionRequiredGrace` |
| Final sends | after 7 days | constant |
| Audit events; ended sessions | after 180 days | `Retention:AuditLogAge` |
| Uploads without reference | after 24 hours | fixed |
| Principals whose mailbox no longer exists; withheld principals (9.3) | after 30 days | `Retention:DeletedMailboxGrace`; fixed |
| Containers missing at the back end | after 30 days | fixed |
| Reminder state | 90 days after the occurrence ended (`09` 17) | fixed |
| DMARC reports (**today**) | 400 days after the day they are about, or when the person switches them off | fixed |
| Pending authorisations, directory suggestions | at their expiry | |
| Sessions past their idle or absolute limit | ended every minute, also without a further request; then the app password as in 4.2 | `Session:*` (D-104) |

**Free space (D-116).** Below `Storage:MinFreeSpace` cowlook stops back-filling and stores no blobs (bodies are passed through); below half of it uploads are refused with a clear message as well. Reading and sending continue. The status shows it. The guard looks every minute at the disk of the root directory and at the root file system; each stage ends when a tenth more is free than it needs.

Durable data of a principal who stops signing in is **not** deleted automatically (Q35); D-50 covers only the cache. It is deleted when mailcow's API confirms that the mailbox no longer exists and the grace period has passed.

### 9.2 Purge of an account's cache

**Today** the order is: end the actors of the account, raise `generation` and `counter`, delete messages and conversations in batches of 5,000, then folders, calendars and address books with their content,
the suggestions, and the directory. There is no `purge_state`; a purge that was cut off is repeated by the next round.

1. One transaction: raise `generation`, set `purge_state = 'cache'`, raise `counter`. From now on synchronisation batches of the old generation find no counter row (5.2) and are discarded, and reads of the account answer `not-ready`.
2. Delete in batches of 5,000 rows, each in its own transaction: messages (their children cascade), threads, events, contacts.
3. Delete every other row of the account in `cache`: folders, calendars, address books, checkpoints, blobs, rule state and the rest. Remove the account from `account_ids` of suggestions and delete suggestions left without one.
4. Delete the directory `cache/<account id>`.
5. Set `purge_state = 'none'`, write the audit event `data.purged`.

Kept: containers, identities, drafts, sends, settings, the previous rule script, calendar data (`ui-04` 18 item 6). A restart resumes at step 2, because `purge_state` is stored.

### 9.3 Incarnation check (D-17)

D-67 decides by the evidence. The comparison itself is specified in `04` 8.14.

| Evidence | Cache | Operations | Durable data |
|---|---|---|---|
| The creation time that mailcow reports differs, or Graph's tenant or object id: the mailbox was recreated | purged | cancelled | the principal (or the linked account) is **deleted and created anew** with new ids; nothing is inherited |
| Only the Inbox marker (UIDVALIDITY or Graph folder id) differs, and the better evidence is known and equal: the index was rebuilt | purged | sends stay, because draft and spool do not depend on the cache | kept |
| UIDVALIDITY differs and nothing better is known (generic IMAP, R2) | purged | cancelled | **withheld** (R2, Q36) |

Withheld means: the old principal gets `retired_at`, `retire_reason = 'withheld'` and `delete_after` 30 days ahead, its sessions and credentials are deleted, and the sign-in continues with a new, empty principal. If the operator confirms that it is the same person, one transaction retires the new principal as `deleted` and clears the three columns of the old one, which keeps its ids. Otherwise 9.4 runs when `delete_after` is reached.

mailcow returns the creation time in the sign-in profile and in the mailbox details (R17, read from source; G2 confirms it). The markers are durable: if they were cached, a restored backup would hand settings and drafts to whoever owns the address now.

### 9.4 Deleting a principal

**Today** one transaction deletes the row, everything else cascades, and the files follow. There is no `retired_at`.

1. One transaction: set `retired_at` and `retire_reason = 'deleted'`, end all sessions, delete the app password's row, cancel waiting sends, write the audit event. A new principal for the same subject can be created in the next statement.
2. Purge the caches of its accounts as in 9.2, without waiting users.
3. Delete `spool/files/<principal id>` and the accounts' `spool/out` directories.
4. Delete the principal row; everything else cascades.

The broker removes the entry at mailcow, because the grant is no longer held. Audit events stay until their retention ends (`10` 11.4). The commands `account purge` and `account purge --with-user-data` (`12` 7.2) run 9.2 and 9.4.

## 10. Isolation between accounts

| Layer | Mechanism | Catches |
|---|---|---|
| 1 Request | The session yields an `AccountScope` (principal id and its account ids). Repositories take it as a mandatory argument; there is no overload without it. | forgotten checks, at compile time |
| 2 Query filter | EF Core global query filters on `account_id` or `principal_id`, fed by the scope of the context instance (`DataScope`). Jobs use an explicit `SystemScope` that names one account; the other accounts of its principal stay invisible. Filters do not reach hand-written SQL, so a repository that uses it checks `DataScope.Includes` itself. | LINQ queries without a condition |
| 3 Keys | Primary keys begin with the owner. An id alone is never enough to read a row, and an id of another account gives "no row", like an unknown id. | guessed or leaked ids |
| 4 Foreign keys | Composite keys (3.3) | a write that links rows of two accounts |
| 5 Files | Paths are built from the scope, never from a request | path mistakes |

PostgreSQL's row-level security is not used in R1: it needs a session variable per transaction and complicates jobs, and layers 1 to 4 cover the same mistakes. Every table carries the needed column, so it can be added later. *Proposed.*

Tests, all in the integration suite against a real PostgreSQL:

1. **Model test.** Every entity type is principal-owned, account-owned or on the short exception list of 3.3, and has a query filter.
2. **Catalogue test.** From `pg_constraint`: every foreign key between owned tables contains the owner column (`account_id`; `principal_id` for stored files); no key leads from `core` or `audit` to `cache` or `auth`; the keys in `core` have no cycle.
3. **Statement test.** An interceptor fails the suite when a statement reads or writes a scoped table without a condition on the owner column. The lookups that establish the owner are written with `Unscoped(reason)`, which marks them in the SQL; an architecture test lists them.
4. **Two-principal test.** Two principals with identical data; every repository method and every endpoint with an id (`05` 9.3) is called with ids of the other and must behave as for an unknown id. The fixture contains two principals linked to the same mailbox.

## 11. EF Core mapping and migrations

| Topic | Rule |
|---|---|
| Versions | EF Core 11.0.1 with Npgsql 11.0.0, tested against PostgreSQL 18.7 |
| Context | One `CowlookDbContext` in `Cowlook.Persistence`, one configuration class per table, explicit table, schema and column names |
| Keys | `ValueGeneratedNever`; composite keys as in section 4 |
| Types | `jsonb` through value converters with source-generated `System.Text.Json`; `timestamp` as `DateTime` of unspecified kind; `inet` as `IPAddress`; `text[]` natively; `tsvector` written by SQL only |
| In the model | partial indexes and CHECKs, because EF Core can express them and then notices when model and migrations differ. *Proposed*, changed in WP-102 |
| Not in the model | indexes over expressions, GIN indexes, `SET NULL (column)`, deferred keys: raw SQL inside the migrations |
| Reads and small writes | LINQ; reads without tracking and with projections |
| High-volume writes | hand-written SQL with array parameters (`unnest`) in batches of 500 rows for synchronisation, re-keying, thread aggregates, occurrences and purges. All of it lives in `Cowlook.Persistence/Sql`. |
| Order hazards | Changing the default identity or signature uses two explicit statements, because the unique index is checked per statement |

**Migrations**

These rules count from the first release on, v0.0.2 (`../coding/03-development-environment.md`, section 3). `btree_gin` is not used.

1. They run in the start sequence (`12` 7.2) while a connection of its own holds the single-instance lock `pg_try_advisory_lock`. It keeps the lock for the life of the process. If the database drops the connection, the server takes the lock again within 30 seconds, and stops if another server was faster.
2. The login role `cowlook` owns the database and is not a superuser. The initialisation script of the database container creates it, with the database, under another administrative role; the Compose project, `scripts/dev-services.sh` and the test containers use the same script. `POSTGRES_USER: cowlook` must not be used, because the image makes that user a superuser (executed). `btree_gin` is a trusted extension, so the owner installs it.
3. The migration history table is in the schema `public` and therefore not in the dump. Each release raises `core.instance.schema_version`, which the backup manifest records.
4. Durable tables change in compatible steps: add nullable, fill, tighten in a later release.
5. Tables in `cache` may be dropped and created again. Such a migration raises the generation of every scope, records it in `core.instance`, and empties the dependent tables; the next activation synchronises again. The release notes say so, because it costs time and load on the mail server.
6. A change of the search folding or of a parser is not a migration. The rows carry the version (`parser_version`, `expanded_with`), or `cache.message_search` is rebuilt from the message rows by a job.
7. A test applies all migrations to an empty database and compares the catalogue with the model. `scripts/upgrade-test.sh` upgrades an installation of the last release and compares its catalogue with that of a new one.

## 12. Sizing and performance

### 12.1 What was executed

The table definitions of section 4 and the statements of 4.12, 5, 6, 8 and 9 were run on PostgreSQL 18.7 in a throw-away container on a development machine (2026-12-26), with default settings (only the WAL limit raised) and synthetic data: 20 accounts, 1.08 million messages in 359,000 threads, one folder with 100,000 messages. Confirmed besides the times below: composite keys refuse rows of another account; no key leads from `core` or `audit` to `cache` or `auth`, and the keys in `core` have no cycle; a data-only dump of `core` and `audit` loads into an empty schema in one transaction; 16 concurrent writers of one scope produced 2,692 distinct counter values without a gap. The conversation statements of 8.3 were measured on 2026-12-27 with 300,000 messages. The figures for tables that R1 does not create are not repeated here. **Not executed:** EF Core mapping, real mail data, cold caches on slow disks, concurrent load (G8).

### 12.2 Size

| Per message, with indexes | Bytes (measured, synthetic) |
|---|---|
| `message` | 1,130 |
| `message_detail` (assumed structure of three parts, two references) | 1,090 |
| `message_search` | 560 |
| `thread`, `thread_ref`, conversation index | about 300 (estimate) |
| **Sum** | **about 3,100** |

| Mailboxes of 50,000 messages | Database (estimate from the measurement) |
|---|---|
| 1 | 160 MB |
| 100 | 16 GB |
| 1,000 | 160 GB |

R10 estimated 75 to 100 MB per 50,000 messages, about half. The difference lies in the detail row and in the number of indexes. If real data confirms the higher figure, the levers are, in this order: purge of inactive users (`Retention:AccountPurgeAfter`), LZ4 compression of the JSON columns, and the metadata horizon (`Sync:MetadataHorizon`). Blobs add at most `QuotaPerAccount`. Calendar and contacts are small: 3,000 single events with raw text are roughly 10 MB (estimate).

### 12.3 Times

Warm cache, one client, folder of 100,000 messages unless stated.

| Statement | Measured | Target (Proposed) |
|---|---|---|
| First page of 50 rows | under 1 ms | 10 ms |
| Page at position 50,000, ids first | 6 ms (plain `OFFSET`: 250 ms cold) | 50 ms |
| Date groups and total | 21 to 30 ms | 50 ms |
| Position of an anchor | 6 ms | 50 ms |
| Order and total of 63,000 conversations; with date groups | 32 ms; 50 ms | 100 ms |
| First page of 100 conversations from the date index; aggregates of one page | under 1 ms; under 1 ms | 50 ms |
| First page sorted by subject | 52 ms | 200 ms |
| Search, prefix with 1,555 hits; two terms; word in every message | 35; 12; 29 ms | 100 ms |
| Flag change of 500 messages | 15 to 43 ms | 100 ms |
| Read key, flags and keywords of the folder in key order | 78 ms | 500 ms |
| Week view over 10 calendars with 30,000 occurrences | 7 ms | 30 ms |
| Delete 5,000 messages with children; a whole account of 50,000 | about 0.14 s; 1.6 s | |

Rules that follow: `total` of an unfiltered list comes from the folder counters; a query with a date group table is computed once per `queryState` and kept in memory for the open list; `cache.message` gets an autovacuum scale factor of 0.05, because every flag change writes a new row version and all its index entries. The conversation index does not contain flags, so flag changes need not touch it; so they can be in-place updates (unverified).

## 13. Backup scope

`12` 7.7 owns the procedure. The selector is:

```sh
pg_dump --format=custom --data-only --strict-names --schema=core --schema=audit cowlook
```

| In the backup set | Not in it |
|---|---|
| `core`, `audit` | `cache`, `auth` |
| `data/files`, `data/spool` | `cache/` directory |
| | key ring: in R1 it opens nothing that is in the dump, and losing it only signs people out; configuration and secrets are kept apart; the broker's list, which empties itself |

Order: the database first, then the spool. A spool file that is missing after a restore then means that the operation finished between the two steps, so the message was most likely sent: `restore-finalize` sets such a send to `unknown`, not to `failed`.

`restore-finalize` sets every other unfinished send to `unknown` as well, the one state of `05` 5.9 that waits for the user's decision, raises every `generation`, sets `last_restore_at` and writes an audit event. Sessions and app passwords are not in the dump: users sign in again, and the broker removes grants that are no longer held. The incarnation markers are in the dump and protect mailboxes that were recreated meanwhile.

## 14. Needs that are answered differently than asked

The "Needs from storage" section of each document names the table that serves each need. What differs in R1:

| Asked for in | Need | Answer here |
|---|---|---|
| 04, 05, 11 | Tombstones, stored outcomes of writes, operations | None in R1 (D-107, D-108); 4.8 and 5.5 describe the full design |
| 04, ui-02 | Aggregates per conversation and folder; pins outside the server | Computed when read (8.3); the pin is an IMAP keyword on mailcow |
| 07 | Grants, verdicts of checks, remembered addresses | The first two in memory; the third in `core.remembered_sender` |
| 09 | Processed invitations, categories, subscriptions, suppression list | None in R1; "forget this person" is a flag of `cache.suggestion` |
| 10 | Audit log that the application role cannot change; tracker patterns; cached remote images | One role (4.15); none in R1 |
| 12 | Table for requests of operator commands | None: the commands talk to the running process (4.1) |
| ui-04 | Several script versions, ledger of a rule run | One previous version; none |

## 15. Acceptance criteria

1. All migrations apply to an empty PostgreSQL 18 with a login role that is not a superuser, and the catalogue equals the model.
2. The catalogue test of section 10 passes: composite foreign keys, no key from `core` or `audit` to `cache` or `auth`, no cycle in `core`.
3. An insert that links rows of two accounts fails with a foreign-key error for every account-owned child table.
4. The login role is not a superuser. No code path except the retention job contains a statement that changes or deletes audit rows.
5. With 16 parallel writers of one account, a reader that polls the state vector sees a new token of the right type after every commit. A draft save running against changes of its copy state never deadlocks.
6. A batch that changes only a checkpoint, and a backfill batch, leave the `message` token unchanged; the backfill batch changes `queryState` of its folder and of no other folder.
7. A purge changes every token of the account.
8. A move through cowlook and a matched foreign move keep the message id, its thread and its cached parts.
9. After a cache purge and a new synchronisation, favourites, Sent folder bindings, calendar colours and dismissed reminders still apply, and a draft still finds its copy in the mailbox.
10. Purging an account while synchronisation runs leaves no row in any `cache` table that has the account's id and no file in its directory; the test enumerates the tables from the catalogue.
11. A changed creation time of the mailbox gives the next sign-in a new principal id and none of the old settings, drafts, signatures or credentials. A changed UIDVALIDITY with an unchanged creation time keeps them. Without a creation time they are withheld, and the operator command brings them back with their old ids.
12. A file referenced by a draft or signature is not deleted; an unreferenced upload is gone after 24 hours.
13. A second unfinished send for the same draft is refused by the database.
14. A session that idles out without a further request ends by itself, and its app password is released after the linger. Killing the process between the two writes of a split series leaves one correct series after the next pass (R1.2).
15. The dump command of section 13 restores into a migrated empty database in one transaction and contains no row of `cache` or `auth`.
16. The times of 12.3 hold within their targets on the reference data set in CI, with a tolerance of factor three.
17. No column outside those named `*_protected` contains a password, token or subscription address (canary test).

## 16. Configuration needs

`12` covers this document: the keys in 4.12 and `Sync:MetadataHorizon`, the constants in 4.18, and PostgreSQL 18 with `btree_gin` in 7.1. R2 needs an operator command that lists withheld principals and restores one of them (9.3).

## 17. Open issues and conflicts

1. `10` 8.4 and its need S1 still describe a server key share in the session row. D-84 gives the scheme to `03`, which stores none; `10` must follow.

**Unverified**

1. Creation time of the mailbox as a stable marker (G2).
2. Column-list `SET NULL` and `unnest` batches through EF Core and Npgsql on .NET 11 (`01` O-13). Composite keys and array parameters work.
3. Real size per message; the figures of 12.2 come from synthetic rows (G8).
4. Match rate of foreign moves (`04` 8.10).
5. Time and memory of a search and of a sorted list in a mailbox of 50,000 messages without the indexes of 4.5 and 8.2 (G8, G13).

**Owner questions** (`../plan/06-open-questions.md`): Q12 (cache and work while signed out), Q35 (data of people who stay away), Q36 (withheld data on generic IMAP).
