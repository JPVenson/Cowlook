#!/usr/bin/env bash
# Takes the pictures of the readme anew, docs/images/*.webp.
#
# It starts a mail server, a database, cowlook and a browser of its own, fills the mailboxes of a company that does not exist
# (tests/browser/screenshots.cjs), and leaves nothing behind but the pictures. They share a network that nobody else reaches, so nothing of
# the development services is touched. Build the solution in Release first. Docker and the Internet are needed.
#
#   ONLY=search,rules scripts/screenshots.sh     takes some of them
set -Eeuo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

name=cowlook-screenshots
work=$(mktemp --directory "$HOME/$name.XXXXXX")
finish() {
    docker rm --force --volumes "$name"-{browser,database,calendars,mail} > /dev/null 2>&1 || true
    docker rmi "$name"-{calendars,mail} > /dev/null 2>&1 || true
    rm -rf "$work"
}
trap finish EXIT

for person in anna.berg marco.silva info support; do
    echo "$person@quay.example:{PLAIN}screenshots:5000:5000::/var/mail/$person@quay.example::" >> "$work/users"
    echo "$person@quay.example:screenshots" >> "$work/calendar-users"
done
# The ports of the development services, no quota, because the letters are far smaller than real ones, and as in mailcow one mark for everybody
# who reads a shared folder.
{
    sed 's/^mail_plugins = .*/mail_plugins = acl/; s/ imap_quota//; /quota.* = /d; s/:INDEXPVT=.*//' deploy/dev/dovecot/dovecot.conf
    printf 'service %s-login {\n  inet_listener %s {\n    port = %s\n  }\n}\n' imap imap 1143 managesieve sieve 14190
} > "$work/dovecot.conf"
chmod 755 "$work" && chmod 644 "$work"/*

docker build --quiet --tag "$name-mail" deploy/dev/dovecot > /dev/null
docker build --quiet --tag "$name-calendars" deploy/dev/radicale > /dev/null
docker run --detach --name "$name-mail" --no-healthcheck --volume "$work/users:/etc/dovecot/users:ro" --volume "$work/dovecot.conf:/etc/dovecot/dovecot.conf:ro" \
    --entrypoint bash "$name-mail" -c 'install -d -o 5000 -g 5000 -m 0700 /var/mail && exec dovecot -F' > /dev/null
docker run --detach --name "$name-calendars" --network "container:$name-mail" --volume "$work/calendar-users:/etc/radicale/users:ro" "$name-calendars" > /dev/null
docker run --detach --name "$name-database" --network "container:$name-mail" --env POSTGRES_DB=cowlook --env POSTGRES_USER=cowlook --env POSTGRES_PASSWORD=screenshots \
    postgres:18.7 > /dev/null

sdk=$(dirname "$(readlink --canonicalize "$(command -v dotnet)")")
docker run --detach --init --name "$name-browser" --network "container:$name-mail" --ipc=host --volume "$PWD:$PWD:ro" --volume "$sdk:$sdk:ro" --workdir "$PWD/src/Cowlook.Server" \
    --env NODE_PATH=/node/node_modules --env TZ=Europe/Berlin --env ASPNETCORE_ENVIRONMENT=Development --env ASPNETCORE_URLS=http://localhost:5000 --env COWLOOK_ROOT_DIRECTORY=/cowlook \
    mcr.microsoft.com/playwright:v1.66.1-noble sleep infinity > /dev/null
# Everybody's system has a font for the interface of programs, only this image has none.
docker exec "$name-browser" bash -ec '
    mkdir -p /cowlook/secrets /cowlook/keys /node /pictures && echo screenshots > /cowlook/secrets/db.password
    (cd /node && npm install --ignore-scripts --no-fund --no-audit --silent playwright-core@1.66.1) &
    (apt-get update && apt-get install --yes fonts-inter) > /dev/null 2>&1
    wait'
docker exec --detach "$name-browser" bash -c "exec '$sdk/dotnet' bin/Release/net11.0/Cowlook.Server.dll > /cowlook/server.log 2>&1"
docker exec "$name-browser" bash -c 'for attempt in {1..60}; do curl --fail --silent --output /dev/null http://localhost:5000/login && exit; sleep 1; done; tail -n 30 /cowlook/server.log; exit 1'

status=0
docker exec --env ONLY --env FILLED "$name-browser" node "$PWD/tests/browser/screenshots.cjs" || status=$?
mkdir -p docs/images
docker cp --quiet "$name-browser:/pictures/." docs/images
(( status == 0 )) || docker exec "$name-browser" tail -n 20 /cowlook/server.log >&2
exit "$status"
