#!/usr/bin/env bash
# Sets cowlook up beside a mailcow server: asks, looks at this host, writes the files, checks the connection and starts.
#
#   ./setup.sh            can be repeated. It keeps every secret, and the settings once they are made
#   ./setup.sh --check    checks the connection only, for example after an update of mailcow
#
# Without a terminal it asks nothing and starts nothing. Then the answers can be given as variables: COWLOOK_HOST, MAILCOW_HOST,
# MAILCOW_NAME, MAILCOW_ADDRESS, COWLOOK_PROXY (own or mailcow), COWLOOK_CHECK_VERSION, COWLOOK_QUARANTINE, COWLOOK_TEMPORARY_ADDRESSES,
# COWLOOK_SPAM_FILTER (each yes or no) and MAILCOW_CLIENT_ID.
set -Eeuo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"

fail() { echo "$1" >&2; exit "${2:-1}"; }
[[ $# == 0 || ( $# == 1 && $1 == --check ) ]] || { sed -n '4,5s/^# *//p' "${BASH_SOURCE[0]}" >&2; exit 64; }
[[ $(id -u) == 0 ]] || fail 'Run it as root: the files belong to the users inside of the containers.'
docker compose version > /dev/null 2>&1 || fail 'This needs Docker with Compose.'
command -v openssl > /dev/null || fail 'This needs openssl.'
[[ -t 0 ]] && asks=1 || asks=
settings=config/cowlook.json
no_client=the-client-id-of-mailcow
name_pattern='^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9-]*[a-z0-9]$'
warnings=()

# ---- questions

# ask <variable> <question> <proposal> <pattern>: keeps an answer that came with the environment
ask() {
    local -n answer=$1
    if [[ -n ${answer:-} ]]; then
        [[ $answer =~ $4 ]] || fail "$1 cannot be \"$answer\"."
        return
    fi
    while :; do
        read -rp "$2${3:+ [$3]}: " answer || fail 'Stopped.'
        answer=${answer:-$3}
        [[ $answer =~ $4 ]] && return
        echo "  \"$answer\" does not fit here."
    done
}

confirm() {
    [[ -n $asks ]] || return 0
    local answer
    read -rp "$1 [Y/n]: " answer
    [[ ! $answer =~ ^[nN] ]]
}

# ---- files

# write <file> <owner> <mode>: from standard input. The file is there completely or not at all.
write() {
    ( umask 077; cat > "$1.new" )
    chown "$2" "$1.new"
    chmod "$3" "$1.new"
    mv "$1.new" "$1"
}

# keep <file> <owner> <mode>: the same, unless the file has content already
keep() { if [[ -s $1 ]]; then cat > /dev/null; else write "$@"; fi; }

prepare() {
    install -d -o 1654 -g 1654 -m 0700 keys data broker
    install -d -o 1654 -g 1654 -m 0750 backup
    install -d -o root -g 1654 -m 0750 config secrets secrets/server secrets/broker
    openssl rand -hex 32 | keep secrets/server/db.password 999:1654 0440
    openssl rand -hex 32 | keep secrets/server/broker.token root:1654 0640
    keep secrets/broker/broker.token root:1654 0640 < secrets/server/broker.token
}

# What nobody has changed since it was copied from the example has not been answered. Both files or none: they have to fit together.
is_example() { [[ ! -s $1 ]] || cmp -s "$1" "$2"; }
is_open() {
    if is_example .env env.example; then
        is_example "$settings" cowlook.json.example || fail "$settings is filled in and .env is not. Fill it in too, or move $settings away to be asked."
    else
        ! is_example "$settings" cowlook.json.example || fail ".env is filled in and $settings is not. Fill it in too, or move .env away to be asked."
        return 1
    fi
}

# ---- this host

number() { local IFS=. a b c d; read -r a b c d <<< "$1"; echo $(( (a << 24) + (b << 16) + (c << 8) + d )); }

# overlaps <network> <network>
overlaps() {
    local bits=$(( ${1#*/} < ${2#*/} ? ${1#*/} : ${2#*/} ))
    (( $(number "${1%/*}") >> (32 - bits) == $(number "${2%/*}") >> (32 - bits) ))
}

used_networks() {
    {
        docker network ls --quiet | xargs --no-run-if-empty docker network inspect --format '{{range .IPAM.Config}}{{println .Subnet}}{{end}}'
        ! command -v ip > /dev/null || ip -4 route show | awk '{ print $1 }'
    } | grep -E '^[0-9.]+/[0-9]+$' | sort -u
}

is_free() { local network; for network in $used; do ! overlaps "$1" "$network" || return 1; done; }

find_subnets() {
    local used third
    used=$(used_networks)
    for (( third = 0; third < 250; third += 2 )); do
        COWLOOK_SUBNET=172.30.$third.0/24 BROKER_SUBNET=172.30.$((third + 1)).0/24
        if is_free "$COWLOOK_SUBNET" && is_free "$BROKER_SUBNET"; then return; fi
    done
    fail 'There is no free network below 172.30.0.0/16. Write two into .env by hand.'
}

# Finds mailcow on this host, and what it says about itself.
find_mailcow() {
    local nginx
    mailcow_directory='' mailcow_gateway='' mailcow_name='' owns_443=''
    nginx=$(docker ps --quiet --filter label=com.docker.compose.service=nginx-mailcow | head -n 1)
    [[ -n $nginx ]] || return 0
    mailcow_directory=$(docker inspect --format '{{index .Config.Labels "com.docker.compose.project.working_dir"}}' "$nginx")
    mailcow_gateway=$(docker inspect --format '{{range .NetworkSettings.Networks}}{{println .Gateway}}{{end}}' "$nginx" | head -n 1)
    mailcow_name=$(sed -n 's/^MAILCOW_HOSTNAME=//p' "$mailcow_directory/mailcow.conf" 2> /dev/null | tr -d '"' | head -n 1) || true
    ! docker port "$nginx" 2> /dev/null | grep -E ':443$' | grep -qv '127\.' || owns_443=1
}

look() {
    local name place free
    for name in "$COWLOOK_HOST" "$MAILCOW_HOST"; do
        getent hosts "$name" > /dev/null || warnings+=("$name does not resolve yet. It needs a DNS record.")
    done
    [[ $(rev <<< "$COWLOOK_HOST" | cut -d. -f1,2) == $(rev <<< "$MAILCOW_HOST" | cut -d. -f1,2) ]] \
        || warnings+=("The two names belong to different domains. Signing out of mailcow then needs one more click.")
    ! command -v ss > /dev/null || [[ -z $(ss -ltnH 'sport = :8480') ]] || warnings+=("Port 8480 is in use. cowlook needs it on $COWLOOK_BIND.")
    for place in . "$(docker info --format '{{.DockerRootDir}}')"; do
        free=$(df -Pk "$place" 2> /dev/null | awk 'NR == 2 { print int($4 / 1048576) }')
        [[ -z $free ]] || (( free >= 10 )) || warnings+=("Only $free GiB are free at $place. Below 10 GiB cowlook stops caching mail.")
    done
    if [[ $COWLOOK_PROXY == mailcow && -z $owns_443 ]]; then warnings+=("mailcow's nginx does not own port 443 on this host."); fi
}

# ---- settings

collect() {
    find_mailcow
    [[ -z $mailcow_directory ]] || echo "mailcow runs on this host, in $mailcow_directory."
    ask MAILCOW_HOST "Host name of mailcow" "$mailcow_name" "$name_pattern"
    ask COWLOOK_HOST "Host name cowlook gets" "webmail.${MAILCOW_HOST#*.}" "$name_pattern"
    [[ $COWLOOK_HOST != "$MAILCOW_HOST" ]] || fail 'cowlook needs a name of its own.'
    ask MAILCOW_NAME "Name people see for the mail server" "${MAILCOW_HOST#*.}" '^[^[:cntrl:]]{1,80}$'
    if [[ -n $mailcow_directory ]]; then
        MAILCOW_ADDRESS=${MAILCOW_ADDRESS:-host-gateway}
    else
        ask MAILCOW_ADDRESS "Address of mailcow, or host-gateway if it is on this host" \
            "$(getent ahostsv4 "$MAILCOW_HOST" | awk 'NR == 1 { print $1 }' || true)" '^(host-gateway|[0-9a-fA-F.:]+)$'
    fi
    echo "Who takes the connections of browsers on port 443: \"own\" is a reverse proxy of yours, \"mailcow\" is mailcow's nginx."
    ask COWLOOK_PROXY "Reverse proxy" "$([[ -n $owns_443 ]] && echo mailcow || echo own)" '^(own|mailcow)$'
    ask COWLOOK_CHECK_VERSION "Look once a day for a newer version (it asks the registry of the image and sends nothing about you)" yes '^(yes|no)$'
    echo "People can see in cowlook what mailcow's spam filter has held back for them, and have it delivered or delete it. cowlook cannot tell"
    echo "whom you have forbidden that in mailcow, so \"yes\" is for everybody."
    ask COWLOOK_QUARANTINE "Show people their quarantine" yes '^(yes|no)$'
    echo "For shops and forums mailcow can make up addresses that end after some time. People find that in cowlook then, and here too \"yes\" is"
    echo "for everybody."
    ask COWLOOK_TEMPORARY_ADDRESSES "Let people make temporary addresses" yes '^(yes|no)$'
    echo "How strict mailcow's spam filter is, whom it lets through and whom it refuses can be different for each mailbox. With \"yes\" everybody"
    echo "can change that for their own in cowlook."
    ask COWLOOK_SPAM_FILTER "Let people change their spam filter" yes '^(yes|no)$'
    if [[ $COWLOOK_PROXY == mailcow ]]; then
        COWLOOK_BIND=$(docker network inspect bridge --format '{{(index .IPAM.Config 0).Gateway}}')
    else
        COWLOOK_BIND=127.0.0.1
    fi
    find_subnets
    look
}

write_settings() {
    local text name
    sed -e "s|^COWLOOK_BIND=.*|COWLOOK_BIND=$COWLOOK_BIND|" -e "s|^MAILCOW_HOST=.*|MAILCOW_HOST=$MAILCOW_HOST|" \
        -e "s|^MAILCOW_ADDRESS=.*|MAILCOW_ADDRESS=$MAILCOW_ADDRESS|" -e "s|^COWLOOK_SUBNET=.*|COWLOOK_SUBNET=$COWLOOK_SUBNET|" \
        -e "s|^BROKER_SUBNET=.*|BROKER_SUBNET=$BROKER_SUBNET|" env.example | write .env root:root 0644

    name=${MAILCOW_NAME//\\/\\\\} name=${name//\"/\\\"}
    text=$(< cowlook.json.example)
    text=${text/'https://webmail.example.org/'/"https://$COWLOOK_HOST/"}
    text=${text/172.30.0.1/"${COWLOOK_SUBNET%.*}.1"}
    text=${text/'"Example Mail"'/"\"$name\""}
    text=${text/'"mail.example.org"'/"\"$MAILCOW_HOST\""}
    [[ $COWLOOK_CHECK_VERSION == yes ]] || text=${text/'"Hosting": {'/'"Updates": { "Check": false },
    "Hosting": {'}
    [[ $COWLOOK_SPAM_FILTER == no ]] || text=${text/'"OAuth2": {'/'"SpamFilter": { "Enabled": true },
        "OAuth2": {'}
    [[ $COWLOOK_TEMPORARY_ADDRESSES == no ]] || text=${text/'"OAuth2": {'/'"TemporaryAddresses": { "Enabled": true },
        "OAuth2": {'}
    [[ $COWLOOK_QUARANTINE == no ]] || text=${text/'"OAuth2": {'/'"Quarantine": { "Enabled": true },
        "OAuth2": {'}
    printf '%s\n' "$text" | write "$settings" root:1654 0640
}

# The proxy's file is made of the settings every time, so it fits them after a change by hand.
write_proxy() {
    local kind=own
    [[ $COWLOOK_BIND == 127.* ]] || kind=mailcow
    sed -e "s/@HOST@/$COWLOOK_HOST/" -e "s/@BIND@/$COWLOOK_BIND/" "proxy/$kind.conf.example" | write proxy/cowlook.conf root:root 0644
}

# value <name>: of .env
value() { sed -n "s/^$1=//p" .env | tail -n 1; }

read_settings() {
    COWLOOK_BIND=$(value COWLOOK_BIND) MAILCOW_HOST=$(value MAILCOW_HOST) MAILCOW_ADDRESS=$(value MAILCOW_ADDRESS)
    COWLOOK_SUBNET=$(value COWLOOK_SUBNET) BROKER_SUBNET=$(value BROKER_SUBNET)
    COWLOOK_HOST=$(sed -nE 's|^ *"PublicUrl": *"https://([^/"]+)/?".*|\1|p' "$settings" | head -n 1)
}

# ---- mailcow's side

describe_mailcow() {
    local seen
    if [[ $MAILCOW_ADDRESS != host-gateway ]]; then seen="the public address of this host, IPv4 and IPv6"
    elif [[ $COWLOOK_BIND == 127.* ]]; then seen=$BROKER_SUBNET
    else seen="${mailcow_gateway:-172.22.1.1}"; fi
    cat <<TEXT

In mailcow's administration, https://$MAILCOW_HOST/admin
  System > Configuration > Access > OAuth2 Apps > Add OAuth2 client
    Redirect URI: https://$COWLOOK_HOST/auth/oauth/mailcow/callback
  System > Configuration > Access > Administrators > API > Read-Write Access
    Allow API access from: $seen
    Never tick "Skip IP check for API". Use a key that nothing else uses.

TEXT
}

# take_secret <file> <what it is>: without showing it. An empty answer keeps what is there.
take_secret() {
    local secret
    read -rsp "$2: " secret
    echo
    [[ -z $secret ]] || printf '%s' "$secret" | write "$1" root:1654 0640
}

take_client() {
    local id=${MAILCOW_CLIENT_ID:-}
    if [[ -z $id && -n $asks ]]; then read -rp "Client ID of the OAuth2 app: " id; fi
    [[ -n $id ]] || return 0
    [[ $id =~ ^[A-Za-z0-9._-]+$ ]] || fail "\"$id\" is no client ID."
    sed -E "s/(\"ClientId\": *\")[^\"]*\"/\1$id\"/" "$settings" | write "$settings" root:1654 0640
}

# ---- check and start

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

describe_proxy() {
    echo
    if [[ $COWLOOK_BIND == 127.* ]]; then cat <<TEXT
Your reverse proxy has to pass $COWLOOK_HOST to http://$COWLOOK_BIND:8480. For nginx on this host, after a look at the paths of the
certificate:
  cp proxy/cowlook.conf /etc/nginx/conf.d/cowlook.conf && nginx -t && systemctl reload nginx
What another proxy has to do: pass the Host header, set X-Forwarded-Proto and X-Forwarded-For itself, and not buffer.
TEXT
    else cat <<TEXT
mailcow's nginx has to serve $COWLOOK_HOST. In ${mailcow_directory:-mailcow\'s directory}:
  1. Add $COWLOOK_HOST to ADDITIONAL_SAN in mailcow.conf, then: docker compose up -d
  2. cp $PWD/proxy/cowlook.conf data/conf/nginx/cowlook.conf
  3. docker compose exec nginx-mailcow nginx -t && docker compose exec nginx-mailcow nginx -s reload \\
       || mv data/conf/nginx/cowlook.conf data/conf/nginx/cowlook.conf.disabled
     Always check before a reload: with a broken file mailcow's nginx would not start again.
TEXT
    fi
}

# ---- in order

prepare
if [[ ${1:-} == --check ]]; then
    ! is_open || fail 'There is nothing to check yet. Run ./setup.sh first.' 78
    check
    exit
fi

if is_open; then
    if [[ -n $asks || ( -n ${COWLOOK_HOST:-} && -n ${MAILCOW_HOST:-} ) ]]; then
        if [[ -z $asks ]]; then
            : "${MAILCOW_NAME:=${MAILCOW_HOST#*.}}" "${COWLOOK_CHECK_VERSION:=yes}" "${COWLOOK_QUARANTINE:=no}" "${COWLOOK_TEMPORARY_ADDRESSES:=no}" "${COWLOOK_SPAM_FILTER:=no}" "${COWLOOK_PROXY:=own}" "${MAILCOW_ADDRESS:=host-gateway}"
        fi
        collect
        echo
        (( ${#warnings[@]} == 0 )) || printf 'Note: %s\n' "${warnings[@]}"
        echo "cowlook will be https://$COWLOOK_HOST/, reached at $COWLOOK_BIND:8480, with the networks $COWLOOK_SUBNET and $BROKER_SUBNET."
        confirm 'Write this into .env and config/cowlook.json?' || fail 'Nothing was written.'
        write_settings
    else
        keep .env root:root 0644 < env.example
        keep "$settings" root:1654 0640 < cowlook.json.example
        echo 'This directory is prepared. Fill in .env and config/cowlook.json, or run ./setup.sh in a terminal, which asks.'
        exit
    fi
else
    echo 'The settings are made: .env and config/cowlook.json stay as they are.'
    find_mailcow
fi
read_settings
write_proxy

if grep -q "$no_client" "$settings" || [[ ! -s secrets/broker/mailcow-oauth.secret || ! -s secrets/broker/mailcow-api.key ]]; then
    describe_mailcow
    ! grep -q "$no_client" "$settings" || take_client
    if [[ -n $asks ]]; then
        [[ -s secrets/broker/mailcow-oauth.secret ]] || take_secret secrets/broker/mailcow-oauth.secret "Its client secret (not shown)"
        [[ -s secrets/broker/mailcow-api.key ]] || take_secret secrets/broker/mailcow-api.key "The API key (not shown)"
    fi
fi
if [[ -z $asks ]]; then
    echo 'Written. With the secrets of mailcow in secrets/broker, go on with: ./setup.sh --check && docker compose up -d'
    exit
fi

until check; do
    echo
    read -rp 'Enter checks again, "c" takes another client ID and secret, "k" another API key, "s" stops here: ' answer || answer=s
    case $answer in
        c) MAILCOW_CLIENT_ID=; take_client; take_secret secrets/broker/mailcow-oauth.secret "Its client secret (not shown)" ;;
        k) take_secret secrets/broker/mailcow-api.key "The API key (not shown)" ;;
        s) fail 'Stopped. Run ./setup.sh again to go on here.' ;;
    esac
done
docker compose up --detach --wait
describe_proxy
cat <<TEXT

cowlook runs. Open https://$COWLOOK_HOST/ in a private window and sign in with a mailbox: an administrator of mailcow has none.
TEXT
