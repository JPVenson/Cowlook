#!/usr/bin/env bash
# Installs a release as an operator does, with its files and its image, and rehearses a restore. There is no mailcow behind it, which a
# start has to survive, but containers with the names and certificates of one, which the set-up has to find in their network.
# Usage: scripts/install-test.sh <cowlook-version.tar.gz>   It needs Docker and sudo, and leaves nothing behind.
# Everything runs in the Docker of root, as setup.sh does. A machine of GitHub has two, and that of the user is the other one: they share their
# images, but no networks and no containers.
set -Eeuo pipefail
trap 'echo "${BASH_SOURCE[0]} stopped at line $LINENO: $BASH_COMMAND" >&2' ERR # most checks say nothing themselves
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
[[ $# == 1 && -f $1 ]] || { sed -n '4s/.*Usage: \([^>]*>\).*/Usage: \1/p' "${BASH_SOURCE[0]}" >&2; exit 64; }

root=$PWD/artifacts/install-test
project=cowlook-install-test
mail=cowlook-install-test-mail                    # a network, and the first part of the names of its containers
compose() { sudo docker compose --project-name "$project" --project-directory "$root/cowlook" "$@"; }
finish() {
    local status=$?
    (( status == 0 )) || compose logs --tail 30 >&2 || true
    compose down --volumes --timeout 5 > /dev/null 2>&1 || true
    sudo docker ps --all --quiet --filter "network=$mail" | xargs --no-run-if-empty sudo docker rm --force --volumes > /dev/null || true
    sudo docker network rm "$mail" > /dev/null 2>&1 || true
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

# Now with somebody who answers. The proposals are taken where a line is empty, and "s" stops at the check, which finds no mailcow. This host may
# have other networks, and then there would be one question more.
export COMPOSE_PROJECT_NAME=$project MAILCOW_NETWORK=none
answers=(mail.cowlook.invalid 'webmail.cowlook.invalid, post.cowlook.invalid' 'Say "hi" \ & more' '' host-gateway own no '' '' '' yes a-client-id a-secret-of-enough-length a-key-of-enough-length s)
status=0
output=$(printf '%s\n' "${answers[@]}" | timeout 90 script --quiet --return --command 'sudo --preserve-env=COMPOSE_PROJECT_NAME,MAILCOW_NETWORK ./setup.sh' /dev/null) || status=$?
[[ $status == 69 && $output == *'https://webmail.cowlook.invalid/auth/oauth/mailcow/callback'* && $output == *'PRB510'* && $output == *'Stopped.'* ]] \
    || { echo "The questions went wrong ($status):"; echo "$output"; exit 1; } >&2
grep -qx 'MAILCOW_HOST=mail.cowlook.invalid' .env
grep -q 'server_name webmail.cowlook.invalid post.cowlook.invalid;' proxy/cowlook.conf
sudo grep -qF '"AdditionalUrls": [ "https://post.cowlook.invalid/" ]' config/cowlook.json
sudo grep -qF '"DisplayName": "Say \"hi\" \\ & more"' config/cowlook.json
sudo grep -q '"Updates": { "Check": false }' config/cowlook.json
sudo grep -q '"Quarantine": { "Enabled": true }' config/cowlook.json
sudo grep -q '"TemporaryAddresses": { "Enabled": true }' config/cowlook.json
sudo grep -q '"SpamFilter": { "Enabled": true }' config/cowlook.json
[[ $(sudo cat secrets/broker/mailcow-oauth.secret secrets/broker/mailcow-api.key) == a-secret-of-enough-lengtha-key-of-enough-length ]]
digest() { sudo sh -c 'sha256sum .env config/* secrets/*/* proxy/*'; }
before=$(digest)
sudo --preserve-env=COMPOSE_PROJECT_NAME ./setup.sh < /dev/null > /dev/null
[[ $(digest) == "$before" ]] || { echo 'A second set-up changed something.' >&2; exit 1; }

# The image alone makes the same installation, with the same owners. It has no shell, so this is the program itself.
image=$(sed -n 's/^COWLOOK_IMAGE=//p' .env)
other=$root/by-image
mkdir "$other"
status=0
output=$(sudo docker run --rm "$image" setup 2>&1) || status=$?
[[ $status == 64 && $output == *"--volume /opt/cowlook:/opt/cowlook $image setup"* ]] || { echo "Without a directory it said ($status): $output"; exit 1; } >&2
status=0
output=$(printf '%s\n' "${answers[@]}" | sudo docker run --rm --interactive --user 0 --volume "$other:/opt/cowlook" --env MAILCOW_NETWORK=none --env "COWLOOK_IMAGE=$image" \
    --env "COWLOOK_SUBNET=$(sed -n 's/^COWLOOK_SUBNET=//p' .env)" --env "BROKER_SUBNET=$(sed -n 's/^BROKER_SUBNET=//p' .env)" "$image" setup) || status=$?
[[ $status == 69 && $output == *'https://webmail.cowlook.invalid/auth/oauth/mailcow/callback'* && $output == *'PRB51'* && $output == *'Stopped.'* ]] \
    || { echo "The set-up of the image went wrong ($status):"; echo "$output"; exit 1; } >&2
for name in .env config/cowlook.json compose.yaml bin init proxy/cowlook.conf proxy/site.cowlook-sogo.custom secrets/broker/mailcow-oauth.secret secrets/broker/mailcow-api.key; do
    sudo diff --recursive "$name" "$other/$name"
done
owners() { sudo sh -c "cd '$1' && stat --format '%u:%g %a %n' backup broker config config/cowlook.json data keys secrets secrets/* secrets/*/*"; }
diff <(owners "$PWD") <(owners "$other")

# ---- a network with containers that have the names, the ports and the certificate of mailcow

unset MAILCOW_NETWORK                             # Compose prefers it to what is in .env
sudo docker network create --internal "$mail" > /dev/null   # as the operator's guide says
openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 2 -subj /CN=mail.cowlook.invalid -addext subjectAltName=DNS:mail.cowlook.invalid -keyout "$root/mail.key" -out "$root/mail.pem" 2> /dev/null
chmod 644 "$root/mail.key" "$root/mail.pem"
stand_in() { # <service> <port>
    sudo docker run --detach --network "$mail" --network-alias "$1" --name "$mail-$1-1" --label "com.docker.compose.service=$1" --env MAILCOW_HOSTNAME=mail.cowlook.invalid --volume "$root/mail.key:/mail.key:ro" \
        --volume "$root/mail.pem:/mail.pem:ro" --entrypoint openssl postgres:18 s_server -quiet -accept "$2" -key /mail.key -cert /mail.pem > /dev/null
}
stand_in nginx-mailcow 8443
stand_in dovecot-mailcow 993
stand_in postfix-mailcow 465

# Nobody offers filters there, so mailcow's own address is asked for as well.
# With the socket of Docker it finds network and names, and without it if it is started in the network. Both ways lead to the same files.
socket=$(sudo docker context inspect --format '{{.Endpoints.docker.Host}}')
for way in "--volume ${socket#unix://}:/var/run/docker.sock" "--network $mail"; do
    found=$root/by-network-$(( ${#way} ))
    mkdir "$found"
    status=0
    read -ra options <<< "$way"
    output=$(printf '%s\n' mail.cowlook.invalid '' '' "$mail" '' host-gateway container "$mail" no no no no yes a-client-id a-secret-of-enough-length a-key-of-enough-length s \
        | sudo docker run --rm --interactive --user 0 "${options[@]}" --volume "$found:/opt/cowlook" --env "COWLOOK_IMAGE=$image" --env COWLOOK_SUBNET=172.30.250.0/24 --env BROKER_SUBNET=172.30.251.0/24 "$image" setup) || status=$?
    [[ $status == 69 && $output == *"$mail "*"with mailcow's containers"* && $output == *'dovecot-mailcow:993: the certificate is not accepted'* && $output == *'nginx-mailcow:8443'* ]] \
        || { echo "The set-up did not find its way in the network ($status):"; echo "$output"; exit 1; } >&2
    sudo grep -qF '"Web": { "Host": "nginx-mailcow", "Port": 8443 }' "$found/config/cowlook.json"
    sudo grep -qF '"Imap": { "Host": "dovecot-mailcow", "Port": 993 }' "$found/config/cowlook.json"
    sudo grep -qF '"Smtp": { "Host": "postfix-mailcow", "Port": 465 }' "$found/config/cowlook.json"
    grep -qx "MAILCOW_NETWORK=$mail" "$found/.env"
    grep -qF 'proxy_pass http://cowlook:8080;' "$found/proxy/cowlook.conf"
    [[ $(sudo docker compose --project-directory "$found" config --format json | jq --compact-output '[.networks.mailcow.name, .networks.mailcow.external, (.services["cowlook-broker"].networks | has("mailcow")), (.services["cowlook-db"].networks | has("mailcow"))]') == "[\"$mail\",true,true,false]" ]] \
        || { echo 'Compose does not join the network.' >&2; exit 1; }
    [[ -z ${first:-} ]] || sudo diff "$first/config/cowlook.json" "$found/config/cowlook.json"
    first=$found
done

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
