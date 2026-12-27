#!/usr/bin/env bash
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
compose=(docker compose --project-name cowlook-dev --file "$repository_root/deploy/dev/compose.yaml")

# Where the development server looks for its secrets (appsettings.json, Storage:Database:PasswordFile).
secrets_directory="${COWLOOK_SECRETS_DIRECTORY:-/opt/cowlook/secrets}"

print_usage() {
    printf '%s\n' 'Usage: scripts/dev-services.sh start|stop|status|logs|test|reset|mailcow up|mailcow down'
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

case "${1:-}" in
    --help|-h|"") print_usage; exit 0 ;;
    mailcow) echo 'The separate disposable mailcow fixture is planned under WP-004.' >&2; exit 2 ;;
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
    test)
        "${compose[@]}" exec -T postgres psql -U cowlook -d cowlook_test -v ON_ERROR_STOP=1 -c 'SELECT current_database()'
        # The devcontainer only has minimal Python. Reuse the DAV image's full standard library.
        docker run --rm -i --network host --read-only --cap-drop ALL --security-opt no-new-privileges \
            cowlook-dev-radicale python3 -B - < "$repository_root/tests/dev-services/smoke.py"
        ;;
esac
