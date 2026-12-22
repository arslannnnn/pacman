#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
source ./lan.sh
(( $# == 0 )) || fail "Используйте DEMO_HOST=IPv4 bash host.sh"
require powershell.exe dotnet.exe wslpath setsid
port=${DEMO_PORT-5000}
check_port
wifi=$(powershell.exe -NoProfile -NonInteractive -Command '
    $ErrorActionPreference="Stop"
    Get-NetAdapter -Physical | Where-Object {
        $_.Status -eq "Up" -and !$_.Virtual -and $_.NdisPhysicalMedium -in 1,9
    } | ForEach-Object {
        Get-NetIPAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -AddressState Preferred |
            Where-Object { !$_.SkipAsSource -and $_.IPAddress -notlike "169.254.*" } |
            Select-Object -ExpandProperty IPAddress
    }' | tr -d '\r')
host=${DEMO_HOST:-$wifi}
[[ -n $wifi ]] || fail "Нет активного Wi-Fi с IPv4"
[[ $host != *$'\n'* ]] || fail "Выберите DEMO_HOST из списка: $wifi"
check_ip
grep -Fxq "$host" <<< "$wifi" || fail "Адрес Wi-Fi Windows: $wifi"
echo "Wi-Fi Windows: $host"
db=${DEMO_DB:-data/defense.db}
mkdir -p -- "$(dirname -- "$db")"
db=$(realpath -- "$db")
require flock ip
exec 9<"$(dirname -- "$db")"
flock -n 9 || fail "Уже запущен host.sh с базой в этом каталоге"
closed_db() {
    [[ ! -e $1-wal && ! -e $1-shm && ! -e $1-journal ]]
}
closed_db "$db" || fail "Закройте SQLite и проверьте файлы журнала базы"
temp=$(powershell.exe -NoProfile -Command '$env:TEMP' | tr -d '\r')
prepare
win=$(mktemp -d "$(wslpath -u "$temp")/pacman.XXXXXXXX")
# Windows SQLite cannot reliably lock files on the WSL UNC share.
if [[ -e $db ]]; then
    cp -- "$db" "$logs/original"
    cp -- "$logs/original" "$win/game.db"
fi
database=$(wslpath -w "$win/game.db")
save_db() {
    local pending
    closed_db "$win/game.db" && closed_db "$db" || return 1
    if [[ -e $logs/original ]]; then
        cmp -s "$logs/original" "$db" || return 1
        cmp -s "$logs/original" "$win/game.db" && return 0
    else
        [[ ! -e $db ]] || return 1
    fi
    pending=$(mktemp "$db.XXXXXXXX") &&
        cp -- "$win/game.db" "$pending" &&
        mv -T -- "$pending" "$db"
}
dotnet publish src/Pacman.Server -o "$win" -p:UseAppHost=false "${options[@]}"

echo "Запускаю сервер $host:$port, база $db"
export PACMAN_DIR="$win" PACMAN_DB="$database" PACMAN_IP=0.0.0.0 PACMAN_PORT="$port"
export WSLENV="PACMAN_DIR/p:PACMAN_DB:PACMAN_IP:PACMAN_PORT:${WSLENV:-}"
setsid powershell.exe -NoProfile -NonInteractive -Command \
    "$(cat lan-server.ps1)" \
    >"$logs/windows.log" 2>&1 &
server=$!
deadline=$((SECONDS+40))
until [[ -f $win/ready ]]; do
    if ! kill -0 "$server" 2>/dev/null || (( SECONDS >= deadline )); then
        cat "$logs/windows.log" >&2
        fail "Сервер не подтвердил готовность. Проверьте, не занят ли порт $port"
    fi
    sleep .2
done
remote=$host
probe || { host=$(ip route show default | awk 'NR==1 {print $3}'); echo "Проверяю шлюз WSL $host"; probe; }
echo "Сервер запущен. Адрес $remote, порт $port"
echo "На втором ноутбуке выполните:"
echo "bash join.sh $remote${extra}"
play Arslan PlayerThree
