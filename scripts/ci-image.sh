#!/usr/bin/env bash
# Builds the image for both platforms and starts each of them. Run after the locked restore. Docker needs a containerd image store
# and Arm64 support. scripts/release.sh sets COWLOOK_VERSION and COWLOOK_IMAGE, which then are part of the program.
set -Eeuo pipefail
trap 'echo "${BASH_SOURCE[0]} stopped at line $LINENO: $BASH_COMMAND" >&2' ERR # most checks say nothing themselves
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

# The index for aspnet:11.0-resolute-chiseled-extra includes ICU and time zone data.
base=mcr.microsoft.com/dotnet/aspnet@sha256:62902a8f21a98ade71a906ba685357939da9c385528ca7b36a3708f04e676e7f
tag=${COWLOOK_VERSION:-${GITHUB_SHA:-$(git rev-parse HEAD)}}
export SOURCE_DATE_EPOCH=${SOURCE_DATE_EPOCH:-$(git show -s --format=%ct HEAD)}

# Fingerprinted files of an earlier publish would be measured and shipped as well.
rm -rf src/Cowlook.Server/bin/Release/net11.0/linux-{x64,arm64}/publish

# Use the two runtime identifiers on the server project. A command-line RID
# would also change the target of the WebAssembly client.
dotnet publish src/Cowlook.Server -c Release --no-restore -t:PublishContainer \
    -p:ContainerRegistry= -p:ContainerRepository=cowlook -p:ContainerImageTag="$tag" \
    -p:ContainerBaseImage="$base" -p:ContainerFamily= -p:ContainerUser=1654:1654 \
    -p:ContainerPublishInParallel=false -p:BlazorWebAssemblyOmitDebugProxyOutput=true \
    ${COWLOOK_VERSION:+-p:Version="$COWLOOK_VERSION"} ${COWLOOK_IMAGE:+-p:CowlookImage="$COWLOOK_IMAGE"} \
    ${GITHUB_REPOSITORY:+-p:CowlookSource="${GITHUB_SERVER_URL:-https://github.com}/$GITHUB_REPOSITORY"}

for rid in linux-x64 linux-arm64; do
    publish="src/Cowlook.Server/bin/Release/net11.0/$rid/publish"
    if [[ -e "$publish/BlazorDebugProxy" || -e "$publish/appsettings.Development.json" ]]; then
        echo "Development files in $rid publish" >&2
        exit 1
    fi
    scripts/ci-size.py "$publish/wwwroot"
done

# The server migrates its database before it listens, so the image needs one to start.
network="cowlook-image-check-$$"
secrets="$PWD/artifacts/image-check"
mkdir -p "$secrets"
echo 'image-check-only' > "$secrets/db.password"
echo 'image-check-only-token-of-enough-length' > "$secrets/broker.token"
chmod 755 "$secrets" && chmod 644 "$secrets"/* # read by the user of the image
docker network create "$network" >/dev/null
database=$(docker run --detach --network "$network" --network-alias cowlook-db \
    --env POSTGRES_USER=cowlook --env POSTGRES_PASSWORD=image-check-only postgres:18.7)
trap 'docker rm --force "$database" >/dev/null; docker network rm "$network" >/dev/null; rm -rf "$secrets"' EXIT

# The page of a run on GitHub shows the last lines to everybody, the log only to those who have signed in.
give_up() {
    docker logs "$container" >&2
    [[ -z ${GITHUB_ACTIONS:-} ]] || echo "::error title=The image for $platform does not work::$1%0A$(docker logs "$container" 2>&1 | tail -n 5 | cut -c1-300 | sed 's/%/%25/g' | paste -sd'|' | sed 's/|/%0A/g')"
    exit 1
}

check_image() (
    platform=$1
    # Another processor is emulated, and needs minutes for what takes seconds otherwise.
    patience=60
    [[ $platform == "$(docker version --format '{{.Server.Os}}/{{.Server.Arch}}')" ]] || patience=900
    echo "Starting production image for $platform"
    container=$(docker run --detach --pull=never --platform "$platform" \
        --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges \
        --env Cowlook__Hosting__PublicUrl=https://cowlook.invalid/ \
        --env Cowlook__BackEnds__mailcow__Type=mailcow --env Cowlook__BackEnds__mailcow__Hostname=mail.invalid \
        --env Cowlook__BackEnds__mailcow__OAuth2__ClientId=image-check \
        --network "$network" --volume "$secrets:/opt/cowlook/secrets:ro" \
        --tmpfs /opt/cowlook/keys:uid=1654,gid=1654,mode=700 --tmpfs /opt/cowlook/data:uid=1654,gid=1654,mode=700 \
        --publish 127.0.0.1::8080 "cowlook:$tag")
    trap 'docker rm --force "$container" >/dev/null' EXIT
    [[ $(docker inspect --format '{{.Config.User}}' "$container") == 1654:1654 ]]
    [[ -z ${COWLOOK_VERSION:-} || $(docker exec "$container" /app/Cowlook.Server version) == "cowlook $COWLOOK_VERSION"* ]]
    address=$(docker port "$container" 8080/tcp) || give_up 'It has no port.'
    begin=$SECONDS
    until curl --silent --fail --max-time 10 --header 'Host: cowlook.invalid' "http://$address/status"; do
        [[ $(docker inspect --format '{{.State.Running}}' "$container") == true ]] || give_up 'It has ended.'
        (( SECONDS - begin < patience )) || give_up "It does not answer after $patience seconds."
        sleep 1
    done
    docker exec "$container" /app/Cowlook.Server healthcheck || give_up 'Its health check fails.'
    echo " after $((SECONDS - begin)) seconds"
)
# A machine without emulation can only try its own platform.
for platform in ${COWLOOK_TEST_PLATFORMS:-linux/amd64 linux/arm64}; do check_image "$platform"; done
