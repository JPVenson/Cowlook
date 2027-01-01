#!/usr/bin/env bash
# Sets cowlook up beside a mailcow server and starts it.
#
#   ./setup.sh            can be repeated. It keeps every secret, and the settings once they are made
#   ./setup.sh --check    checks the connection only, for example after an update of mailcow
#
# The set-up of the image asks, writes the files and checks: "docker run ... setup" is the same without this script. What only the host
# knows comes from here: networks that are free, what could be in the way, and the start. The set-up gets Docker's socket, so that it can
# find mailcow's containers and their networks.
#
# Without a terminal it asks nothing and starts nothing. Then the answers can be given as variables: COWLOOK_HOST (several names with
# commas, the main one first), MAILCOW_HOST, MAILCOW_NAME, MAILCOW_ADDRESS, COWLOOK_PROXY (own, mailcow or container),
# COWLOOK_CHECK_VERSION, COWLOOK_QUARANTINE, COWLOOK_TEMPORARY_ADDRESSES, COWLOOK_SPAM_FILTER (each yes or no) and MAILCOW_CLIENT_ID.
# For a Docker network with mailcow's containers there is MAILCOW_NETWORK, for one with a reverse proxy PROXY_NETWORK, and for services
# with a place of their own MAILCOW_URL (for browsers), MAILCOW_WEB, MAILCOW_DAV, MAILCOW_IMAP, MAILCOW_SMTP and MAILCOW_SIEVE (each a
# name with or without a port).
set -Eeuo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"

fail() { echo "$1" >&2; exit "${2:-1}"; }
[[ $# == 0 || ( $# == 1 && $1 == --check ) ]] || { sed -n '4,5s/^# *//p' "${BASH_SOURCE[0]}" >&2; exit 64; }
[[ $(id -u) == 0 ]] || fail 'Run it as root: the files belong to the users inside of the containers.'
docker compose version > /dev/null 2>&1 || fail 'This needs Docker with Compose.'
[[ -t 0 ]] && asks=1 || asks=
settings=config/cowlook.json
answers=(
    COWLOOK_HOST MAILCOW_HOST MAILCOW_NAME MAILCOW_ADDRESS COWLOOK_PROXY COWLOOK_CHECK_VERSION COWLOOK_QUARANTINE COWLOOK_TEMPORARY_ADDRESSES COWLOOK_SPAM_FILTER MAILCOW_CLIENT_ID
    MAILCOW_NETWORK PROXY_NETWORK PROXY_SUBNET MAILCOW_URL MAILCOW_WEB MAILCOW_DAV MAILCOW_IMAP MAILCOW_SMTP MAILCOW_SIEVE COWLOOK_BIND COWLOOK_SUBNET BROKER_SUBNET COWLOOK_IMAGE COWLOOK_STARTS
)

# What nobody has changed since it was copied from the example has not been answered.
is_example() { [[ ! -s $1 ]] || cmp -s "$1" "$2"; }

# value <name>: of .env, or of the example before there is one
value() { sed -n "s/^$1=//p" "$([[ -s .env ]] && echo .env || echo env.example)" | tail -n 1; }

# ---- this host

number() { local IFS=. a b c d; read -r a b c d <<< "$1"; echo $(( (a << 24) + (b << 16) + (c << 8) + d )); }

# overlaps <network> <network>
overlaps() {
    local bits=$(( ${1#*/} < ${2#*/} ? ${1#*/} : ${2#*/} ))
    (( $(number "${1%/*}") >> (32 - bits) == $(number "${2%/*}") >> (32 - bits) ))
}

# A container sees the networks of Docker, but not the routes of the host.
used_networks() {
    {
        docker network ls --quiet | xargs --no-run-if-empty docker network inspect --format '{{range .IPAM.Config}}{{println .Subnet}}{{end}}'
        ! command -v ip > /dev/null || ip -4 route show | awk '{ print $1 }'
    } | grep -E '^[0-9.]+/[0-9]+$' | sort -u
}

is_free() { local network; for network in $used; do ! overlaps "$1" "$network" || return 1; done; }

# Whoever has named one of the two keeps it.
find_subnets() {
    local used third front broker
    used=$(used_networks)
    for (( third = 0; third < 250; third += 2 )); do
        front=172.30.$third.0/24 broker=172.30.$((third + 1)).0/24
        if is_free "$front" && is_free "$broker"; then
            : "${COWLOOK_SUBNET:=$front}" "${BROKER_SUBNET:=$broker}"
            return
        fi
    done
    fail 'There is no free network below 172.30.0.0/16. Name two with COWLOOK_SUBNET and BROKER_SUBNET.'
}

look() {
    local host name place free
    for host in $(sed -nE '/^ *"(PublicUrl|AdditionalUrls)":/p' "$settings" | grep -oE 'https://[^/":]+' | cut -c 9-); do
        getent hosts "$host" > /dev/null || echo "Note: $host does not resolve yet. It needs a DNS record."
    done
    host=$(sed -nE 's|^ *"PublicUrl": *"https://([^/":]+).*|\1|p' "$settings" | head -n 1)
    name=$(value MAILCOW_HOST)
    [[ $(rev <<< "$host" | cut -d. -f1,2) == $(rev <<< "$name" | cut -d. -f1,2) ]] \
        || echo 'Note: The two names belong to different domains. Signing out of mailcow then needs one more click.'
    if [[ -z $(docker compose ps --quiet cowlook 2> /dev/null) ]] && command -v ss > /dev/null && [[ -n $(ss -ltnH 'sport = :8480') ]]; then
        echo "Note: Port 8480 is in use. cowlook needs it on $(value COWLOOK_BIND)."
    fi
    for place in . "$(docker info --format '{{.DockerRootDir}}')"; do
        free=$(df -Pk "$place" 2> /dev/null | awk 'NR == 2 { print int($4 / 1048576) }')
        [[ -z $free ]] || (( free >= 10 )) || echo "Note: Only $free GiB are free at $place. Below 10 GiB cowlook stops caching mail."
    done
}

# ---- the set-up of the image

ask() {
    local socket name options=(--rm --interactive --user 0 --volume "$PWD:/opt/cowlook")
    socket=$(docker context inspect --format '{{.Endpoints.docker.Host}}' 2> /dev/null || true)
    [[ $socket != unix://* ]] || options+=(--volume "${socket#unix://}:/var/run/docker.sock" --security-opt label=disable)
    [[ -z $asks ]] || options+=(--tty)
    for name in "${answers[@]}"; do
        [[ -z ${!name:-} ]] || options+=(--env "$name=${!name}")
    done
    docker run "${options[@]}" "$(value COWLOOK_IMAGE)" setup
}

# Docker reads the terminal too, and would take what somebody types ahead.
check() {
    local status=0
    docker compose up --detach --wait cowlook-db < /dev/null || return
    echo
    docker compose run --rm --no-deps -T cowlook-broker check-config --broker --probe < /dev/null || status=$?
    # It also starts when mailcow refuses something (69), so that the second check speaks of the server only.
    (( status != 0 && status != 69 )) || docker compose up --detach --wait cowlook-broker < /dev/null || status=$?
    echo
    docker compose run --rm --no-deps -T cowlook check-config --probe < /dev/null || status=$?
    return "$status"
}

# ---- in order

is_open=
! is_example .env env.example || ! is_example "$settings" cowlook.json.example || is_open=1
if [[ ${1:-} == --check ]]; then
    [[ -z $is_open ]] || fail 'There is nothing to check yet. Run ./setup.sh first.' 78
    check
    exit
fi

COWLOOK_IMAGE=$(value COWLOOK_IMAGE)
[[ -z $is_open ]] || find_subnets
if [[ -n $asks ]]; then
    COWLOOK_STARTS=yes ask
    echo
    look
    docker compose up --detach --wait
    echo
    echo 'cowlook runs.'
    exit
fi

if [[ -n $is_open && ( -z ${COWLOOK_HOST:-} || -z ${MAILCOW_HOST:-} ) ]]; then
    COWLOOK_HOST='' MAILCOW_HOST='' ask < /dev/null > /dev/null 2>&1 || true
    [[ -s .env ]] || install -m 0644 env.example .env
    [[ -s $settings ]] || install -o root -g 1654 -m 0640 cowlook.json.example "$settings"
    echo 'This directory is prepared. Fill in .env and config/cowlook.json, or run ./setup.sh in a terminal, which asks.'
    exit
fi

if [[ -n $is_open ]]; then
    : "${MAILCOW_NAME:=${MAILCOW_HOST#*.}}" "${COWLOOK_CHECK_VERSION:=yes}" "${COWLOOK_QUARANTINE:=no}" "${COWLOOK_TEMPORARY_ADDRESSES:=no}" "${COWLOOK_SPAM_FILTER:=no}" "${COWLOOK_PROXY:=own}" "${MAILCOW_ADDRESS:=host-gateway}"
fi
status=0
ask < /dev/null || status=$?

# Without the secrets of mailcow it ends before the check, and with a wrong one after it. The files are written then all the same.
if (( status == 69 )) && ! is_example "$settings" cowlook.json.example; then
    echo
    echo 'Written. With the secrets of mailcow in secrets/broker, go on with: ./setup.sh --check && docker compose up -d'
    exit
fi
exit "$status"
