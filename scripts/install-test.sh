#!/usr/bin/env bash
# Installs a release as an operator does, with its files and its image, and rehearses a restore. There is no mailcow behind it, which a
# start has to survive. Usage: scripts/install-test.sh <cowlook-version.tar.gz>   It needs Docker and sudo, and leaves nothing behind.
set -Eeuo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
[[ $# == 1 && -f $1 ]] || { sed -n '3s/.*Usage: \([^>]*>\).*/Usage: \1/p' "${BASH_SOURCE[0]}" >&2; exit 64; }

root=$PWD/artifacts/install-test
project=cowlook-install-test
compose() { sudo docker compose --project-name "$project" --project-directory "$root/cowlook" "$@"; }
finish() {
    local status=$?
    (( status == 0 )) || compose logs --tail 30 >&2 || true
    compose down --volumes --timeout 5 > /dev/null 2>&1 || true
    sudo rm -rf "$root"
    exit "$status"
}
mkdir -p "$root"
tar --extract --gzip --file "$1" --directory "$root"
trap finish EXIT
cd "$root/cowlook"

# Without a terminal it asks nothing, and without answers it leaves two files to fill in.
sudo ./setup.sh < /dev/null > /dev/null
cmp .env env.example
sudo cmp config/cowlook.json cowlook.json.example

# Now with somebody who answers. The proposals are taken where a line is empty, and "s" stops at the check, which finds no mailcow.
answers=(mail.cowlook.invalid '' 'Say "hi" \ & more' host-gateway own no '' '' '' yes a-client-id a-secret-of-enough-length a-key-of-enough-length s)
status=0
output=$(printf '%s\n' "${answers[@]}" | timeout 90 env COMPOSE_PROJECT_NAME=$project script --quiet --return --command 'sudo --preserve-env=COMPOSE_PROJECT_NAME ./setup.sh' /dev/null) || status=$?
[[ $status == 1 && $output == *'https://webmail.cowlook.invalid/auth/oauth/mailcow/callback'* && $output == *'PRB510'* && $output == *'Stopped.'* ]] \
    || { echo "The questions went wrong ($status):"; echo "$output"; exit 1; } >&2
grep -qx 'MAILCOW_HOST=mail.cowlook.invalid' .env
grep -q 'server_name webmail.cowlook.invalid;' proxy/cowlook.conf
sudo grep -qF '"DisplayName": "Say \"hi\" \\ & more"' config/cowlook.json
sudo grep -q '"Updates": { "Check": false }' config/cowlook.json
sudo grep -q '"Quarantine": { "Enabled": true }' config/cowlook.json
sudo grep -q '"TemporaryAddresses": { "Enabled": true }' config/cowlook.json
sudo grep -q '"SpamFilter": { "Enabled": true }' config/cowlook.json
[[ $(sudo cat secrets/broker/mailcow-oauth.secret secrets/broker/mailcow-api.key) == a-secret-of-enough-lengtha-key-of-enough-length ]]
digest() { sudo sh -c 'sha256sum .env config/* secrets/*/* proxy/*'; }
before=$(digest)
sudo ./setup.sh < /dev/null > /dev/null
[[ $(digest) == "$before" ]] || { echo 'A second set-up changed something.' >&2; exit 1; }

# The image alone makes the same installation, with the same owners. It has no shell, so this is the program itself.
image=$(sed -n 's/^COWLOOK_IMAGE=//p' .env)
other=$root/by-image
mkdir "$other"
status=0
output=$(sudo docker run --rm "$image" setup 2>&1) || status=$?
[[ $status == 64 && $output == *"--volume /opt/cowlook:/opt/cowlook $image setup"* ]] || { echo "Without a directory it said ($status): $output"; exit 1; } >&2
answers=(mail.cowlook.invalid '' 'Say "hi" \ & more' host-gateway own no '' '' '' yes a-client-id a-secret-of-enough-length a-key-of-enough-length s)
status=0
output=$(printf '%s\n' "${answers[@]}" | sudo docker run --rm --interactive --user 0 --volume "$other:/opt/cowlook" \
    --env "COWLOOK_SUBNET=$(sed -n 's/^COWLOOK_SUBNET=//p' .env)" --env "BROKER_SUBNET=$(sed -n 's/^BROKER_SUBNET=//p' .env)" "$image" setup) || status=$?
[[ $status == 69 && $output == *'https://webmail.cowlook.invalid/auth/oauth/mailcow/callback'* && $output == *'PRB51'* && $output == *'Stopped.'* ]] \
    || { echo "The set-up of the image went wrong ($status):"; echo "$output"; exit 1; } >&2
for name in .env config/cowlook.json compose.yaml bin init proxy/cowlook.conf secrets/broker/mailcow-oauth.secret secrets/broker/mailcow-api.key; do
    sudo diff --recursive "$name" "$other/$name"
done
owners() { sudo sh -c "cd '$1' && stat --format '%u:%g %a %n' backup broker config config/cowlook.json data keys secrets secrets/* secrets/*/*"; }
diff <(owners "$PWD") <(owners "$other")

# It is healthy only with a first backup.
compose up --detach --wait --wait-timeout 120
compose exec -T cowlook-db psql -U postgres -d cowlook -qc "INSERT INTO audit.event (at, name) VALUES (now(), 'install.test')"
sudo install -D -o 1654 -g 1654 -m 0600 /dev/stdin data/files/rehearsal/file <<< 'uploaded'
compose restart cowlook-backup
[[ $(find backup -mindepth 1 -maxdepth 1 | wc -l) == 1 ]] || { echo 'A restart made another backup.' >&2; exit 1; }
set=$(compose exec -T cowlook-backup bash bin/cowlook-backup | tr -d '\r')

compose down --volumes
sudo rm -rf data/files data/spool data/cache
compose run --rm cowlook migrate
compose run --rm cowlook-restore "backup/${set##*/}"
compose run --rm cowlook restore-finalize
compose up --detach --wait --wait-timeout 120
[[ $(sudo cat data/files/rehearsal/file) == uploaded ]]
[[ $(compose exec -T cowlook-db psql -U postgres -d cowlook -Atc "SELECT string_agg(name, ' ' ORDER BY name) FROM audit.event") == 'install.test restore.finalized' ]]
echo 'Installed, saved and restored.'
