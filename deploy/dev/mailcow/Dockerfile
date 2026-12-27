# A Docker host of its own for the disposable mailcow. Its data directory lies in a disk image on the share.
FROM docker:29-dind
# mailcow's scripts need the GNU tools instead of those of BusyBox.
RUN apk add --no-cache bash ca-certificates coreutils curl findutils gawk git grep jq openssl sed tzdata
WORKDIR /opt/mailcow-dockerized
