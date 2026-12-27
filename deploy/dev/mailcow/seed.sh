#!/usr/bin/env bash
# Runs inside the rig, in mailcow's directory. Creates the people that plan/03-spikes.md asks for. Repeating it changes nothing.
set -Eeuo pipefail
source <(grep -E '^(DBNAME|DBUSER|DBPASS)=' mailcow.conf)
password='rig-only-Passw0rd'
api_key='rig-rig-rig-rig-rig'      # disposable, for the scripts of the rig; cowlook gets one of its own in G3
totp_secret='JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP'

sql() { docker compose exec -T -e MYSQL_PWD="$DBPASS" mysql-mailcow mariadb --user="$DBUSER" --batch --skip-column-names "$DBNAME"; }

sql <<SQL
INSERT INTO api (api_key, description, allow_from, skip_ip_check, access, active)
SELECT '$api_key', 'rig', '172.16.0.0/12', 0, 'rw', 1 WHERE NOT EXISTS (SELECT 1 FROM api WHERE api_key = '$api_key');
SQL

# api <GET|POST> <path> [json]
api() {
    curl --silent --show-error --max-time 30 --cacert /opt/rig-ca/ca.pem --resolve mail.rig.test:443:127.0.0.1 --request "$1" \
        --header "X-API-Key: $api_key" --header 'Content-Type: application/json' ${3:+--data "$3"} "https://mail.rig.test/api/v1/$2"
}

# create <what> <json>; an object that exists already is fine, any other refusal is not
create() {
    local answer
    answer=$(api POST "add/$1" "$2")
    jq --exit-status 'if type == "array" then all(.[]; .type == "success" or (.msg | tostring | test("exists|is_alias"))) else false end' \
        <<<"$answer" >/dev/null || { echo "add/$1 failed: $answer" >&2; return 1; }
}

domains_before=$(api GET get/domain/all | jq length)
for domain in rig.test second.test; do
    create domain "{\"domain\":\"$domain\",\"description\":\"rig\",\"aliases\":400,\"mailboxes\":50,\"defquota\":1024,\"maxquota\":4096,\"quota\":20480,\"active\":1,\"restart_sogo\":0}"
done

# mailbox <local part> <name> [additional members]
mailbox() {
    create mailbox "{\"local_part\":\"$1\",\"domain\":\"rig.test\",\"name\":\"$2\",\"authsource\":\"mailcow\",\"quota\":1024,\"password\":\"$password\",\"password2\":\"$password\",\"active\":1,\"force_pw_update\":0,\"tls_enforce_in\":0,\"tls_enforce_out\":0${3:+,$3}}"
}
mailbox plain 'Paula Plain'
mailbox tfa 'Theo Twofactor'
mailbox force 'Fiona Forced' '"force_pw_update":1'
mailbox nosogo 'Nils Nosogo' '"sogo_access":0'
mailbox large 'Lars Large'
mailbox alias 'Anna Alias'
mailbox domain 'Dora Domain'
mailbox any 'Andy Any'
mailbox catchall 'Carla Catchall'

# Without sender_allowed the API creates an alias that receives but must not send. The form ticks it by default.
create alias '{"address":"office@rig.test","goto":"alias@rig.test","active":1,"sender_allowed":1}'
create alias '{"address":"@second.test","goto":"catchall@rig.test","active":1,"sender_allowed":1}'
api POST edit/mailbox '{"items":["domain@rig.test"],"attr":{"sender_acl":["@rig.test"]}}' >/dev/null
api POST edit/mailbox '{"items":["any@rig.test"],"attr":{"sender_acl":["*"]}}' >/dev/null

sql <<SQL
INSERT INTO tfa (username, key_id, authmech, secret, active)
SELECT 'tfa@rig.test', 'rig', 'totp', '$totp_secret', '1' WHERE NOT EXISTS (SELECT 1 FROM tfa WHERE username = 'tfa@rig.test');
SQL

# SOGo reads its list of domains only when it starts. Until then it refuses everybody.
if [[ $domains_before != "$(api GET get/domain/all | jq length)" ]]; then
    docker compose restart sogo-mailcow 2>/dev/null
fi

api GET get/mailbox/all | jq --raw-output '.[] | [.username, "active=\(.active)", "force_pw=\(.attributes.force_pw_update)", "sogo=\(.attributes.sogo_access)", "messages=\(.messages)"] | @tsv' | sort
echo 'sender permissions:'; sql <<<"SELECT logged_in_as, send_as FROM sender_acl ORDER BY 1; SELECT CONCAT('alias ', address), goto FROM alias WHERE address IN ('office@rig.test', '@second.test');"
