#!/usr/bin/env bash
# Upgrades the last release to an image, as the guide for operators says, and looks whether everything is still there.
#
#   scripts/upgrade-test.sh <image> [<version>]     for example: scripts/upgrade-test.sh cowlook:0.0.3
#
# It takes the files and the image of the release from GitHub, installs them, fills the tables only cowlook has, changes the image, runs
# its set-up and starts it. Afterwards every row and every setting has to be there, and the tables have to be the same as those of a new
# installation. Without a version it takes the last release before COWLOOK_VERSION. It needs Docker and sudo, and leaves nothing behind.
set -Eeuo pipefail
trap 'echo "${BASH_SOURCE[0]} stopped at line $LINENO: $BASH_COMMAND" >&2' ERR # most checks say nothing themselves
shopt -s inherit_errexit
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

[[ $# == 1 || $# == 2 ]] || { sed -n '4p' "${BASH_SOURCE[0]}" >&2; exit 64; }
image=$1 from=${2:-}
repository=${GITHUB_REPOSITORY:-$(git remote get-url origin | sed -E 's#^.*github\.com[:/]##; s#\.git$##')}
address() { echo "https://github.com/$repository/releases/download/v$1/cowlook-$1.tar.gz"; }

# Versions of three numbers before this one, the newest first. A tag is there before its release is, and some never get one.
earlier() {
    local own=${COWLOOK_VERSION:-999999} # a build without a version comes after all of them
    { git ls-remote --tags origin 'v*' | sed -nE 's#.*refs/tags/v([0-9]+\.[0-9]+\.[0-9]+)$#\1#p'; echo "${own/-/\~}"; } | sort -Vu | sed "/^${own/-/\~}\$/,\$d" | tac
}
if [[ -z $from ]]; then
    for version in $(earlier); do
        if curl --fail --silent --head --location --retry 3 --output /dev/null "$(address "$version")"; then from=$version; break; fi
    done
    [[ -n $from ]] || { echo 'There is no release to upgrade from.'; exit; }
fi
files=$(address "$from")
echo "Upgrading $from to $image"

root=$PWD/artifacts/upgrade-test
project=cowlook-upgrade-test
compose() { sudo docker compose --project-name "$project" --project-directory "$root/cowlook" "$@"; }
sql() { compose exec -T cowlook-db psql -U postgres -v ON_ERROR_STOP=1 -At "$@"; }
fail() { echo "$1" >&2; exit 1; }
finish() {
    local status=$?
    (( status == 0 )) || compose logs --tail 30 >&2 || true
    compose down --volumes --timeout 5 > /dev/null 2>&1 || true
    sudo rm -rf "$root"
    exit "$status"
}
mkdir -p "$root"
trap finish EXIT
curl --fail --silent --show-error --location --retry 5 --output "$root/files.tar.gz" "$files"
[[ $(curl --fail --silent --show-error --location --retry 5 "$files.sha256" | cut -d' ' -f1) == $(sha256sum "$root/files.tar.gz" | cut -d' ' -f1) ]] || fail "The files of $from are damaged."
tar --extract --gzip --file "$root/files.tar.gz" --directory "$root"
cd "$root/cowlook"

# ---- the release, installed without questions and in use

sudo env COWLOOK_HOST=webmail.cowlook.invalid MAILCOW_HOST=mail.cowlook.invalid MAILCOW_NAME=Upgrade MAILCOW_ADDRESS=host-gateway COWLOOK_PROXY=own \
    COWLOOK_CHECK_VERSION=no COWLOOK_QUARANTINE=yes COWLOOK_TEMPORARY_ADDRESSES=yes COWLOOK_SPAM_FILTER=yes MAILCOW_CLIENT_ID=a-client-id \
    ./setup.sh < /dev/null > /dev/null
for secret in mailcow-oauth.secret mailcow-api.key; do sudo install -o root -g 1654 -m 0640 /dev/stdin "secrets/broker/$secret" <<< 'a-secret-of-enough-length'; done

# The moving tag would already be the new image.
released=$(sed -n 's/^COWLOOK_IMAGE=//p' .env)
sudo sed -i "s|^COWLOOK_IMAGE=.*|COWLOOK_IMAGE=${released%:*}:$from|" .env
compose up --detach --wait --wait-timeout 180
[[ $(compose exec -T cowlook /app/Cowlook.Server version) == "cowlook $from"* ]] || fail "This is not $from."
sql -d cowlook --quiet < "$OLDPWD/scripts/upgrade-test.sql"
sudo install -D -o 1654 -g 1654 -m 0600 /dev/stdin data/files/upgrade/file <<< 'uploaded'

tables='core.principal core.account core.change_scope core.user_settings core.category core.signature core.trusted_sender core.draft core.snooze audit.event'
rows() { for table in $tables; do sql -d cowlook -c "SELECT '$table|' || to_jsonb(t)::text FROM $table t"; done; }
before=$(rows)
for table in $tables; do grep -q "^$table|" <<< "$before" || fail "$table is empty, so nothing would be tried."; done
settings() { sudo cat config/cowlook.json; }
settings_before=$(settings)

# ---- the upgrade, as section 4 of the guide says

compose exec -T cowlook-backup bash bin/cowlook-backup > /dev/null
sudo sed -i "s|^COWLOOK_IMAGE=.*|COWLOOK_IMAGE=$image|" .env
status=0
output=$(printf 's\n' | sudo docker run --rm --interactive --user 0 --volume "$PWD:/opt/cowlook" "$image" setup 2>&1) || status=$?
[[ $status == 69 && $output == *'Stopped.'* && $output != *CFG* ]] || fail "The set-up of the new image went wrong ($status): $output"
[[ ! -e compose.yaml.new ]] || sudo mv compose.yaml.new compose.yaml
compose up --detach --wait --wait-timeout 180

# ---- what has become of it

[[ $(compose ps --format '{{.Image}}' cowlook) == "$image" ]] || fail 'The server is still the old one.'
while IFS='|' read -r table row; do
    [[ $(sql -d cowlook -v row="$row" <<< "SELECT count(*) FROM $table t WHERE to_jsonb(t) @> :'row'::jsonb") == 1 ]] || fail "A row of $table is gone or has changed: $row"
done <<< "$before"
[[ $(sudo cat data/files/upgrade/file) == uploaded ]] || fail 'An uploaded file is gone.'
[[ $(settings) == "$settings_before" ]] || fail 'The set-up has changed the settings.'
compose run --rm --no-deps cowlook check-config > /dev/null || fail 'The settings of the release are not valid any more.'

# A migration that was changed after its release has not run again here, but it has in a new installation.
sql -d postgres -c 'CREATE DATABASE fresh OWNER cowlook' > /dev/null
compose run --rm --no-deps --env 'Cowlook__Storage__Database__ConnectionString=Host=cowlook-db;Database=fresh;Username=cowlook' cowlook migrate > /dev/null
schema() { compose exec -T cowlook-db pg_dump -U postgres --schema-only --no-owner --no-privileges "$1" | grep -vE '^\\(un)?restrict '; }
diff <(schema cowlook) <(schema fresh) || fail 'The tables differ from those of a new installation (< upgraded, > new).'
echo "Upgraded from $from, and everything is there."
