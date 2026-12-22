#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
source ./lan.sh
(( $# <= 2 )) || fail "bash join.sh IPv4 [порт]"
host=${1-}
if (( $# == 0 )); then read -rp "IPv4 первого ноутбука: " host; fi
port=${2-5000}
check_ip
check_port
echo "Подключение к серверу $host:$port"
probe
prepare
play Zerawer PlayerFour
