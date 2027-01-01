#!/usr/bin/env bash
# Makes a release: the image for both platforms, tested as it is, and the files an operator needs to start it.
#
#   scripts/release.sh <version> <image> [--push]     for example: scripts/release.sh 1.0.3 ghcr.io/owner/cowlook --push
#
# The version has three numbers and becomes the tag, because running servers look for newer tags of that form. A second tag of the
# first two numbers moves with it, and operators follow that one. A pre-release such as 1.0.3-rc.1 has only its own tag, so nobody gets
# it who has not asked for it. A version that is published stays as it is, and nothing is published without --push. Afterwards the
# files are in artifacts/release. Run it after scripts/test.sh, signed in at the registry, and with sudo for the trial installation.
set -Eeuo pipefail
trap 'echo "${BASH_SOURCE[0]} stopped at line $LINENO: $BASH_COMMAND" >&2' ERR # most checks say nothing themselves
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

fail() { echo "$1" >&2; exit 1; }
[[ $# == 2 || ( $# == 3 && $3 == --push ) ]] || { sed -n '4p' "${BASH_SOURCE[0]}" >&2; exit 64; }
version=$1 image=$2 push=${3:-}
[[ $version =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$ ]] || fail 'The version needs three numbers, such as 1.0.3, or 1.0.3-rc.1 for a pre-release.'
[[ $image =~ ^[a-z0-9.-]+(:[0-9]+)?(/[a-z0-9._-]+)+$ ]] || fail 'The image needs its registry and no tag, such as ghcr.io/owner/cowlook.'
[[ -z $(git status --porcelain) ]] || fail 'There are changes that are not committed. A release is one commit.'
[[ -z $push || -z ${COWLOOK_TEST_PLATFORMS:-} ]] || fail 'What is published was tried on every platform.'
# The tag operators follow.
[[ $version == *-* ]] && followed=$version || followed=${version%.*}

if [[ -n $push ]] && docker manifest inspect "$image:$version" > /dev/null 2>&1; then
    fail "$image:$version is published already. Take the next number."
fi

COWLOOK_VERSION=$version COWLOOK_IMAGE=$image scripts/ci-image.sh

# What an operator unpacks into /opt/cowlook.
output=artifacts/release
rm -rf "$output"
mkdir -p "$output/cowlook/bin"
cp -R deploy/compose/. "$output/cowlook/"
cp deploy/backup/cowlook-backup deploy/backup/cowlook-restore "$output/cowlook/bin/"
sed -i "s|@IMAGE@|$image:$followed|" "$output/cowlook/env.example"
tar --create --gzip --file "$output/cowlook-$version.tar.gz" --directory "$output" --sort=name --owner=0 --group=0 --numeric-owner \
    --mtime="@$(git show -s --format=%ct HEAD)" cowlook
(cd "$output" && sha256sum "cowlook-$version.tar.gz" > "cowlook-$version.tar.gz.sha256")

docker tag "cowlook:$version" "$image:$version"
docker tag "cowlook:$version" "$image:$followed"
scripts/install-test.sh "$output/cowlook-$version.tar.gz"
COWLOOK_VERSION=$version scripts/upgrade-test.sh "$image:$version"
if [[ -z $push ]]; then
    echo "Nothing is published. The images are here as $image:$version and :$followed, the files in $output."
    exit
fi

# A registry on the Internet does not answer every time, and GitHub's refuses an image it has never seen for a moment. What has arrived
# is not sent again.
publish() {
    for attempt in 1 2 3; do
        docker push "$1" && return
        echo "The upload of $1 broke off, attempt $attempt of 3." >&2
        (( attempt == 3 )) || sleep $((attempt * 30))
    done
    return 1
}
publish "$image:$version" || fail "$image:$version could not be uploaded."
publish "$image:$followed" || fail "$image:$version is published, but $image:$followed does not lead to it yet."
echo "Published $image:$version. Operators follow $image:$followed. The files for operators are in $output."
