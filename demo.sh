#!/usr/bin/env bash
# Ubuntu / WSLg, Bash 5.1+ (wait -n -p).
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"

fail() { echo "Ошибка запуска — $*" >&2; exit 1; }
count=${1-2}
port=${DEMO_PORT:-5000}
database=${DEMO_DB:-data/defense.db}
names=(Arslan PlayerTwo PlayerThree PlayerFour)

[[ $# -le 1 && ($count == 2 || $count == 4) ]] || fail "используйте bash demo.sh [2|4]"
[[ $port =~ ^[1-9][0-9]{0,4}$ ]] && (( port <= 65535 )) || fail "DEMO_PORT должен быть от 1 до 65535"
(( BASH_VERSINFO[0] > 5 || (BASH_VERSINFO[0] == 5 && BASH_VERSINFO[1] >= 1) )) || fail "нужен Bash 5.1 или новее"
command -v dotnet >/dev/null || fail "не найден dotnet. Нужен .NET 10"
[[ -n ${DISPLAY:-} || -n ${WAYLAND_DISPLAY:-} ]] || fail "нет графического окружения. Проверьте WSLg и DISPLAY"

server=src/Pacman.Server/bin/Debug/net10.0
client=src/Pacman.Client/bin/Debug/net10.0
case $(uname -m) in
    x86_64) arch=x64 ;;
    aarch64) arch=arm64 ;;
    *) fail "неподдерживаемая архитектура WSL" ;;
esac
check_build() {
    local file
    for file in "$server"/Pacman.Server.{dll,runtimeconfig.json,deps.json} \
                "$server"/{Pacman.GameLogic,Microsoft.Data.Sqlite,Pacman.Shared,SQLitePCLRaw.core,SQLitePCLRaw.batteries_v2,SQLitePCLRaw.provider.e_sqlite3}.dll \
                "$server/runtimes/linux-$arch/native/libe_sqlite3.so" \
                "$client/runtimes/linux-$arch/native/libraylib.so" \
                "$client"/Pacman.Client.{dll,runtimeconfig.json,deps.json} \
                "$client"/{Raylib-cs,Pacman.Shared}.dll "$client"/assets/{DejaVuSans.ttf,DejaVu-LICENSE.txt}; do
        [[ -s $file ]] || { echo "Не найден $file"; return 1; }
    done
}
if ! check_build; then
    echo "Собираю решение один раз..."
    dotnet build Pacman.slnx
    check_build || fail "неполная сборка"
fi

logs=$(mktemp -d)
server_pid=
clients=()
cleanup() {
    # Завершить дочерние процессы даже при обрыве вывода терминала.
    trap '' INT TERM HUP PIPE
    set +e
    echo "Останавливаю демонстрацию..." 2>/dev/null
    if [[ -n $server_pid ]]; then
        kill -INT "$server_pid" 2>/dev/null || true
        for ((i=0; i<50; i++)); do
            kill -0 "$server_pid" 2>/dev/null || break
            sleep 0.1
        done
        kill -TERM "$server_pid" 2>/dev/null || true
        if grep -Fq 'Получен запрос на остановку сервера.' "$logs/server.log"; then
            echo "Сервер подтвердил остановку." 2>/dev/null
        fi
    fi
    for pid in "${clients[@]}"; do
        kill -TERM "$pid" 2>/dev/null || true
    done
    wait || true
    rm -f -- "$logs"/*.log
    rmdir -- "$logs"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP PIPE

# Сервер получает один SIGINT от cleanup, даже если Ctrl+C послан всей группе терминала.
ulimit -c 0
echo "Запускаю сервер 127.0.0.1:$port. База $database"
setsid env --default-signal=INT dotnet "$server/Pacman.Server.dll" \
    --address 127.0.0.1 --port "$port" --database "$database" >"$logs/server.log" 2>&1 &
server_pid=$!
deadline=$((SECONDS + 15))
# Подтверждение из собственного журнала исключает подключение к чужому серверу.
until grep -Fxq "Pacman.Server готов и слушает 127.0.0.1:$port." "$logs/server.log"; do
    if ! kill -0 "$server_pid" 2>/dev/null; then
        server_pid=
        if grep -Fq -e "Порт $port занят." -e "Address already in use" "$logs/server.log"; then
            fail "порт $port занят. Выберите другой через DEMO_PORT"
        fi
        cat "$logs/server.log" >&2
        fail "сервер завершился до запуска клиентов"
    fi
    (( SECONDS < deadline )) || fail "за 15 секунд сервер не подтвердил готовность"
    sleep 0.1
done

echo "Сервер готов. Для остановки нажмите Ctrl+C в этом терминале."
for name in "${names[@]:0:count}"; do
    echo "Запускаю окно $name"
    dotnet "$client/Pacman.Client.dll" --host 127.0.0.1 --port "$port" --name "$name" >"$logs/$name.log" 2>&1 &
    clients+=("$!")
done

# Закрытие отдельного окна разрешено. Ошибка процесса останавливает запуск.
while (( ${#clients[@]} )); do
    status=0
    wait -n -p finished "$server_pid" "${clients[@]}" || status=$?
    if [[ $finished == "$server_pid" ]]; then
        server_pid=
        tail -n 10 "$logs/server.log" >&2
        fail "сервер завершил работу"
    fi
    for i in "${!clients[@]}"; do
        if [[ ${clients[i]} == "$finished" ]]; then
            unset 'clients[i]'
            if (( status != 0 )); then
                tail -n 10 "$logs/${names[i]}.log" >&2
                fail "окно ${names[i]} завершилось с кодом $status"
            fi
            break
        fi
    done
done
