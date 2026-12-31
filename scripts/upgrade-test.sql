-- One person who has used cowlook, with something in the tables that are nowhere else. It is written for the tables of the last release.
BEGIN;
INSERT INTO core.principal (id, back_end_id, subject, display_name, created_at) VALUES ('019b0000-0000-7000-8000-000000000001', 'mailcow', 'ann@cowlook.invalid', 'Ann', now());
INSERT INTO core.account (id, principal_id, back_end_id, back_end_type, subject, address, display_name, is_primary, sort_order, created_at)
    VALUES ('019b0000-0000-7000-8000-000000000002', '019b0000-0000-7000-8000-000000000001', 'mailcow', 'mailcow', 'ann@cowlook.invalid', 'ann@cowlook.invalid', 'Ann', true, 0, now());
INSERT INTO core.change_scope (scope_id, principal_id, account_id, generation, counter, changed) VALUES
    ('019b0000-0000-7000-8000-000000000001', '019b0000-0000-7000-8000-000000000001', NULL, 1, 3, '{"settings": 3}'),
    ('019b0000-0000-7000-8000-000000000002', '019b0000-0000-7000-8000-000000000001', '019b0000-0000-7000-8000-000000000002', 1, 5, '{"draft": 5}');
INSERT INTO core.user_settings (principal_id, schema_version, "values", updated_change, updated_at) VALUES ('019b0000-0000-7000-8000-000000000001', 1, '{"appearance": {"theme": "dark"}}', 3, now());
INSERT INTO core.category (account_id, keyword, name, color, sort_order) VALUES ('019b0000-0000-7000-8000-000000000002', 'garden', 'Garden', '#107c10', 0);
INSERT INTO core.signature (account_id, id, name, html, is_template) VALUES ('019b0000-0000-7000-8000-000000000002', '019b0000-0000-7000-8000-000000000003', 'Work', '<p>Ann</p>', false);
INSERT INTO core.trusted_sender (principal_id, address, created_at) VALUES ('019b0000-0000-7000-8000-000000000001', 'ben@example.org', now());
INSERT INTO core.draft (account_id, id, mode, reference_ids, from_address, recipients_to, recipients_cc, recipients_bcc, subject, html, importance, revision, created_at, updated_at, updated_change)
    VALUES ('019b0000-0000-7000-8000-000000000002', '019b0000-0000-7000-8000-000000000004', 'new', '{}', 'ann@cowlook.invalid', '[{"address": "ben@example.org"}]', '[]', '[]', 'Not sent yet', '<p>Hello</p>', 0, 1, now(), now(), 5);
INSERT INTO core.snooze (account_id, id, internet_message_id, return_path, until) VALUES ('019b0000-0000-7000-8000-000000000002', '019b0000-0000-7000-8000-000000000005', 'later@example.org', 'INBOX', now() + interval '300 days');
INSERT INTO audit.event (at, name, principal_id) VALUES (now(), 'upgrade.test', '019b0000-0000-7000-8000-000000000001');
COMMIT;
