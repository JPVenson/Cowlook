#!/usr/bin/env bash
# Runs inside the rig. Installs mailcow at the given tag, unattended and without anything a test does not need.
set -Eeuo pipefail
tag=$1
target=/opt/mailcow-dockerized

if [[ ! -d $target/.git ]]; then
    git clone --quiet https://github.com/mailcow/mailcow-dockerized "$target"
fi
cd "$target"
if [[ ! -f mailcow.conf ]]; then
    # On the branch master, but at an older commit, exactly like a server that waits for its update.
    git reset --quiet --hard "$tag"
    MAILCOW_HOSTNAME=mail.rig.test MAILCOW_TZ=Etc/UTC MAILCOW_BRANCH=master SKIP_CLAMD=y ./generate_config.sh
    set_option() { sed -i "s|^$1=.*|$1=$2|" mailcow.conf; grep -q "^$1=$2\$" mailcow.conf; }
    set_option SKIP_LETS_ENCRYPT y          # .test names get no public certificate
    set_option SKIP_UNBOUND_HEALTHCHECK y   # it pings public servers
    set_option SKIP_OLEFY y
    set_option SKIP_FTS y
    set_option USE_WATCHDOG n
fi

# A certificate authority of the rig, so that names can be checked as on a real server.
ssl=data/assets/ssl
if [[ ! -f /opt/rig-ca/ca.pem ]]; then
    mkdir -p /opt/rig-ca
    openssl req -x509 -newkey rsa:2048 -nodes -days 3650 -subj "/CN=cowlook rig CA" \
        -addext basicConstraints=critical,CA:TRUE -addext keyUsage=critical,keyCertSign \
        -keyout /opt/rig-ca/ca.key -out /opt/rig-ca/ca.pem 2>/dev/null
fi
if [[ ! -f $ssl/.rig ]]; then
    mkdir -p "$ssl"
    openssl req -newkey rsa:2048 -nodes -subj "/CN=mail.rig.test" -keyout "$ssl/key.pem" -out /tmp/rig.csr 2>/dev/null
    openssl x509 -req -in /tmp/rig.csr -CA /opt/rig-ca/ca.pem -CAkey /opt/rig-ca/ca.key -CAcreateserial -days 3650 \
        -extfile <(echo "subjectAltName=DNS:mail.rig.test,DNS:webmail.rig.test,DNS:autodiscover.rig.test") \
        -out "$ssl/cert.pem" 2>/dev/null
    touch "$ssl/.rig"
fi
# mailcow resolves names itself, from the root servers down. Where the network allows only its own resolver, mailcow has to
# ask that one, as its manual describes ("Using an external DNS service"). Otherwise Postfix waits two minutes at every start.
resolver=$(awk '/^nameserver/ { print $2; exit }' /etc/resolv.conf)
if ! grep --quiet '^forward-zone:' data/conf/unbound/unbound.conf \
    && ! nslookup -timeout=3 -type=ns . 198.41.0.4 >/dev/null 2>&1; then
    # Such a resolver may drop the signatures of DNSSEC, so nothing is validated. For a test server that is enough.
    printf '\nserver:\n  module-config: "iterator"\nforward-zone:\n  name: "."\n  forward-addr: %s\n' "$resolver" >> data/conf/unbound/unbound.conf
fi

docker compose up --detach --quiet-pull
