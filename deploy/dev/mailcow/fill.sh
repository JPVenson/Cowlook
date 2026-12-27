#!/usr/bin/env bash
# Runs inside the rig, in mailcow's directory. Replaces the inbox of large@rig.test by generated messages.
set -Eeuo pipefail
count=$1
address=large@rig.test
dovecot=(docker compose exec -T dovecot-mailcow)
location=$("${dovecot[@]}" doveadm user -f mail "$address" | tr -d '\r')       # maildir:/path or maildir:~/path:options
home=$("${dovecot[@]}" doveadm user -f home "$address" | tr -d '\r')
maildir=${location#maildir:}; maildir=${maildir%%:*}; maildir=${maildir/#\~/$home}; maildir=${maildir%/}
[[ $maildir == /var/vmail/rig.test/large* ]] || { echo "Unexpected mail directory: $maildir" >&2; exit 1; }

"${dovecot[@]}" doveadm expunge -u "$address" mailbox INBOX all
"${dovecot[@]}" perl - "$maildir" "$count" "$address" < /rig/large-mailbox.pl
"${dovecot[@]}" chown -R vmail:vmail "$maildir"
"${dovecot[@]}" doveadm force-resync -u "$address" INBOX
"${dovecot[@]}" doveadm quota recalc -u "$address"
"${dovecot[@]}" doveadm mailbox status -u "$address" 'messages unseen vsize' INBOX
