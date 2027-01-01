#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
compose=(docker compose --project-name cowlook-dev --file "$repository_root/deploy/dev/compose.yaml")

# The development server reads the same variable. It finds its secrets there and keeps its keys there.
secrets_directory="${COWLOOK_ROOT_DIRECTORY:-/opt/cowlook}/secrets"

print_usage() {
    printf '%s\n' 'Usage: scripts/dev-services.sh start|stop|status|logs|test|reset|seed [address]|mailcow <command>'
}

wait_for_docker() {
    command -v docker >/dev/null || { echo 'Docker is required for development services.' >&2; return 1; }
    local deadline=$((SECONDS + 60))
    until docker info >/dev/null 2>&1; do
        (( SECONDS < deadline )) || { echo 'Docker failed to start within 60 seconds.' >&2; return 1; }
        sleep 1
    done
}

# The password of the disposable database, as compose.yaml sets it. An existing file is never overwritten.
create_missing_secrets() {
    local password_file="$secrets_directory/db.password"
    [[ -e "$password_file" ]] && return
    mkdir -p "$secrets_directory"
    (umask 077 && echo 'cowlook-dev-only' > "$password_file")
    echo "Created $password_file"
}

start_development_services() {
    create_missing_secrets
    if ! "${compose[@]}" up --detach --wait --wait-timeout 150; then
        "${compose[@]}" ps --all
        return 1
    fi

    # Handle an existing development volume too. Never drop or reinitialise a database.
    "${compose[@]}" exec -T postgres psql -U cowlook -d cowlook -v ON_ERROR_STOP=1 <<'SQL'
SELECT 'CREATE DATABASE cowlook_test OWNER cowlook'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'cowlook_test')\gexec
SQL
    "${compose[@]}" ps
}

reset_development_services() {
    local confirmation
    read -r -p 'Delete every cowlook-dev Docker volume, including mail and databases? Type DELETE to proceed: ' confirmation
    if [[ "$confirmation" == DELETE ]]; then
        "${compose[@]}" down --volumes
    else
        echo 'Reset cancelled.'
    fi
}

# received_at <days ago> <time>: in seconds. In the morning some letters of today would come from the future. Dovecot hides that until they are
# moved, and then they stand above everything that arrives. They have come a quarter of an hour ago instead, one after the other.
received_at() {
    local at latest
    at=$(date -d "$(date -d "-$1 days" +%F) $2" +%s)
    latest=$(( $(date +%s) - (86400 - $(date -ud "1970-01-01 $2" +%s)) / 60 ))
    echo $(( at < latest ? at : latest ))
}

# Puts the letters of deploy/dev/letters into a mailbox. Those that are there already are left out.
seed_mailbox() {
    local address=$1 file folder days time received id letter answer
    exec 3<>/dev/tcp/127.0.0.1/1143
    # say <command>: prints every line of the answer
    say() {
        printf 'x %s\r\n' "$1" >&3
        while IFS= read -r -t 10 answer <&3; do printf '%s\n' "$answer"; [[ $answer != "x "* ]] || return 0; done
        return 1
    }
    read -r -t 10 answer <&3
    say "LOGIN $address cowlook-dev-only" | grep -q '^x OK' || { echo "$address cannot sign in." >&2; return 1; }
    for file in "$repository_root"/deploy/dev/letters/*.eml; do
        folder=$(sed -n 's/^X-Seed-Folder: \([^\r]*\).*/\1/p' "$file")
        read -r days time < <(sed -n 's/^X-Seed-Time: \([^\r]*\).*/\1/p' "$file")
        id=$(sed -n 's/^Message-ID: \([^\r]*\).*/\1/p' "$file")
        say "SELECT $folder" > /dev/null
        answer=$(say "SEARCH HEADER Message-ID $id") # a grep that stops at the first find would let "say" fail now and then
        [[ $answer != *'* SEARCH '[0-9]* ]] || continue
        received=$(received_at "$days" "$time")
        letter=$(mktemp)
        sed -e "s/^X-Seed-Folder: .*/Date: $(LC_ALL=C date -d "@$received" '+%a, %d %b %Y %H:%M:%S %z')\r/" -e '/^X-Seed-Time: /d' "$file" > "$letter"
        printf 'x APPEND %s "%s" {%s}\r\n' "$folder" "$(LC_ALL=C date -d "@$received" '+%d-%b-%Y %H:%M:%S %z')" "$(stat -c %s "$letter")" >&3
        read -r -t 10 answer <&3
        cat "$letter" >&3; printf '\r\n' >&3
        while read -r -t 10 answer <&3 && [[ $answer != "x "* ]]; do :; done
        rm "$letter"
        [[ $answer == "x OK"* ]] || { echo "$file: $answer" >&2; return 1; }
        echo "$folder: $(basename "$file")"
    done
    exec 3>&-
}

case "${1:-}" in
    --help|-h|"") print_usage; exit 0 ;;
    mailcow) shift; exec "$repository_root/scripts/mailcow-rig.sh" "$@" ;;
    seed) [[ $# -le 2 ]] || { print_usage >&2; exit 2; } ;;
    start|stop|status|logs|reset|test) [[ $# == 1 ]] || { print_usage >&2; exit 2; } ;;
    *) print_usage >&2; exit 2 ;;
esac
wait_for_docker
case "$1" in
    start) start_development_services ;;
    stop) "${compose[@]}" stop ;;
    status) "${compose[@]}" ps --all ;;
    logs) "${compose[@]}" logs --tail 100 ;;
    reset) reset_development_services ;;
    seed) seed_mailbox "${2:-alice@example.test}" ;;
    test)
        "${compose[@]}" exec -T postgres psql -U cowlook -d cowlook_test -v ON_ERROR_STOP=1 -c 'SELECT current_database()'
        # The devcontainer only has minimal Python. Reuse the DAV image's full standard library.
        docker run --rm -i --network host --read-only --cap-drop ALL --security-opt no-new-privileges \
            cowlook-dev-radicale python3 -B - < "$repository_root/tests/dev-services/smoke.py"
        ;;
esac
