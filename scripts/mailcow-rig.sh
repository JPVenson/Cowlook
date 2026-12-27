#!/usr/bin/env bash
# The disposable mailcow server for tests (WP-004, spike G1).
#
# mailcow needs symbolic links, owners and permissions, which the network share does not have. Everything large, that is
# its Docker images, volumes and files, therefore lies in one disk image on the share. A container with a Docker daemon
# of its own uses it. Nothing of mailcow touches the Docker daemon or the network of the development container.
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
share="${COWLOOK_RIG_DIRECTORY:-/home/vscode/cowlook/mailcow-rig}"
disk="$share/rig.ext4"
disk_size=40G
mountpoint=/mnt/mailcow-rig
name=cowlook-mailcow-rig
address=127.0.0.2                    # loopback, so the real ports are free and nobody else can reach them
hosts="mail.rig.test webmail.rig.test"
first_tag="${COWLOOK_RIG_TAG:-2026-12a}" # release of a new rig; an older one gives the updater something to do

usage() {
    cat <<'TEXT'
Usage: scripts/mailcow-rig.sh <command>
  up        create or start the server (the first start downloads about 5 GB to the share)
  down      stop it and release the disk image; all data stays
  seed      create the test people (password rig-only-Passw0rd) and their permissions; safe to repeat
  fill [n]  give large@rig.test n generated messages, 50,000 unless told otherwise
  status    show containers, memory and the size of the disk image
  update    run mailcow's own updater
  exec ...  run a command in the rig, in mailcow's directory
  reset     delete the disk image with everything in it, after confirmation
TEXT
}

mount_disk() {
    mountpoint --quiet "$mountpoint" && return
    mkdir -p "$share"
    if [[ ! -f $disk ]]; then
        truncate --size "$disk_size" "$disk"
        sudo mkfs.ext4 -q -F -E lazy_itable_init=1,lazy_journal_init=1,nodiscard -L mailcow-rig "$disk"
    fi
    local device
    device=$(sudo losetup --associated "$disk" --output NAME --noheadings | head -1)
    [[ -n $device ]] || device=$(sudo losetup --find --show "$disk")
    # After a crash the file system may need its journal. Exit code 1 means that errors were corrected.
    sudo e2fsck -p "$device" >/dev/null || (( $? == 1 ))
    sudo mkdir -p "$mountpoint"
    # Without barriers a power failure can destroy the rig, and in return databases are a hundred times faster.
    sudo mount -o noatime,barrier=0,data=writeback,commit=30 "$device" "$mountpoint"
    sudo mkdir -p "$mountpoint/docker" "$mountpoint/opt"
}

unmount_disk() {
    mountpoint --quiet "$mountpoint" && sudo umount "$mountpoint"
    local device
    device=$(sudo losetup --associated "$disk" --output NAME --noheadings 2>/dev/null | head -1)
    [[ -z $device ]] || sudo losetup --detach "$device"
}

start_host() {
    docker build --quiet --tag "$name" "$repository_root/deploy/dev/mailcow" >/dev/null
    if [[ -z $(docker ps --quiet --all --filter "name=^$name\$") ]]; then
        local ports=() port
        for port in 25 80 143 443 465 587 993 4190; do ports+=(--publish "$address:$port:$port"); done
        docker run --detach --name "$name" --hostname rig --privileged --memory 6g --memory-swap 8g \
            --volume "$mountpoint/docker:/var/lib/docker" --volume "$mountpoint/opt:/opt" \
            --volume "$repository_root/deploy/dev/mailcow:/rig:ro" "${ports[@]}" "$name" >/dev/null
    else
        docker start "$name" >/dev/null
    fi
    local deadline=$((SECONDS + 60))
    until docker exec "$name" docker info >/dev/null 2>&1; do
        (( SECONDS < deadline )) || { echo 'The Docker daemon of the rig did not start.' >&2; docker logs --tail 20 "$name" >&2; return 1; }
        sleep 1
    done
    # Test mail must never leave the machine, whatever address somebody types.
    docker exec "$name" sh -c 'iptables -C DOCKER-USER -o eth0 -p tcp --dport 25 -j REJECT 2>/dev/null \
        || iptables -I DOCKER-USER -o eth0 -p tcp --dport 25 -j REJECT'
    grep --quiet "^$address " /etc/hosts || echo "$address $hosts" | sudo tee --append /etc/hosts >/dev/null
}

wait_for_mailcow() {
    local deadline=$((SECONDS + 300))
    # The web server, Postfix, Dovecot and its filter service start at different times. All of them have to answer.
    local service
    for service in 443 465 993 '4190 -starttls sieve'; do
        until openssl s_client -connect mail.rig.test:$service -servername mail.rig.test -verify_return_error \
            -CAfile "$mountpoint/opt/rig-ca/ca.pem" </dev/null >/dev/null 2>&1; do
            (( SECONDS < deadline )) || { echo "No answer on port ${service%% *} within five minutes." >&2; return 1; }
            sleep 2
        done
    done
    echo 'mailcow answers at https://mail.rig.test/ (administrator: admin, password: moohoo)'
}

is_running() { [[ -n $(docker ps --quiet --filter "name=^$name\$") ]]; }

case "${1:-}" in
    up)
        mount_disk
        start_host
        docker exec "$name" bash /rig/install.sh "$first_tag"
        wait_for_mailcow
        ;;
    down)
        if is_running; then
            docker exec "$name" docker compose stop --timeout 20 || true
            docker stop --time 30 "$name" >/dev/null
        fi
        unmount_disk
        ;;
    seed) docker exec "$name" bash /rig/seed.sh ;;
    fill) docker exec "$name" bash /rig/fill.sh "${2:-50000}" ;;
    status)
        ls -l --human-readable "$disk" 2>/dev/null || echo 'There is no rig yet.'
        if is_running; then
            df --human-readable "$mountpoint"
            docker stats --no-stream --format 'memory {{.MemUsage}}  cpu {{.CPUPerc}}' "$name"
            docker exec "$name" docker compose ps --format 'table {{.Service}}\t{{.Status}}'
        else
            echo 'The rig is stopped.'
        fi
        ;;
    update)
        # The updater ends with 2 after it has replaced itself, and wants to be started again.
        docker exec "$name" bash -c './update.sh --force --skip-ping-check || { [[ $? == 2 ]] && ./update.sh --force --skip-ping-check; }'
        wait_for_mailcow
        ;;
    exec)
        shift
        docker exec --interactive "$name" "$@"
        ;;
    reset)
        read -r -p "Delete $disk with the whole mailcow server in it? Type DELETE to proceed: " confirmation
        [[ $confirmation == DELETE ]] || { echo 'Reset cancelled.'; exit 0; }
        docker rm --force "$name" >/dev/null 2>&1 || true
        unmount_disk
        rm "$disk"
        sudo sed -i "/^$address mail\.rig\.test/d" /etc/hosts 2>/dev/null || true
        ;;
    *) usage; [[ ${1:-} =~ ^(--help|-h|)$ ]] || exit 2 ;;
esac
