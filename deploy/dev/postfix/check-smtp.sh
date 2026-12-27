#!/usr/bin/env bash
set -eu

exec 3<>/dev/tcp/127.0.0.1/25
read -r greeting <&3
[[ $greeting == "220 "* ]]
printf 'EHLO check.cowlook.test\r\n' >&3
auth=false
while read -r response <&3; do
    [[ $response == 250* ]] || exit 1
    if [[ $response == 250?AUTH*" PLAIN"* ]]; then
        auth=true
    fi
    [[ $response != "250 "* ]] || break
done
printf 'QUIT\r\n' >&3
[[ $auth == true ]]
