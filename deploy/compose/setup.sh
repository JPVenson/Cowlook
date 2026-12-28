#!/usr/bin/env bash
# Prepares this directory: owners, generated secrets and the two files to fill in. It can be repeated and never overwrites anything.
set -Eeuo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
[[ $(id -u) == 0 ]] || { echo 'Run it as root: the files belong to the users inside of the containers.' >&2; exit 1; }

install -d -o 1654 -g 1654 -m 0700 keys data broker
install -d -o 1654 -g 1654 -m 0755 backup
install -d -o root -g 1654 -m 0750 config secrets secrets/server secrets/broker

# write <file> <owner> <mode>: from standard input, unless the file has content already
write() {
    [[ ! -s $1 ]] || { cat > /dev/null; return 0; }
    install -o "${2%:*}" -g "${2#*:}" -m "$3" /dev/stdin "$1"
}

openssl rand -hex 32 | write secrets/server/db.password 999:1654 0440
openssl rand -hex 32 | write secrets/server/broker.token root:1654 0640
write secrets/broker/broker.token root:1654 0640 < secrets/server/broker.token
write .env root:root 0644 < env.example
write config/cowlook.json root:1654 0640 < cowlook.json.example

# secret <file> <what it is>: asks for it, without showing it
secret() {
    [[ ! -s $1 && -t 0 ]] || return 0
    local value
    read -rsp "$2 (Enter to do it later): " value
    echo
    [[ -z $value ]] || printf '%s' "$value" | write "$1" root:1654 0640
}
secret secrets/broker/mailcow-oauth.secret "Client secret of the OAuth2 app at mailcow"
secret secrets/broker/mailcow-api.key "Key of mailcow's API, read-write"

missing=
for file in secrets/broker/mailcow-oauth.secret secrets/broker/mailcow-api.key; do [[ -s $file ]] || missing+=" $file"; done
cat <<TEXT
This directory is prepared.${missing:+ Still missing:$missing}
Next:
  1. Fill in .env and config/cowlook.json.
  2. docker compose up -d --wait cowlook-db
  3. docker compose run --rm --no-deps cowlook-broker check-config --broker --probe
  4. docker compose run --rm --no-deps cowlook check-config --probe
  5. docker compose up -d
TEXT
