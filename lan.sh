# Общие функции host.sh и join.sh
fail() { echo "$*" >&2; exit 1; }
require() {
    local tool
    for tool; do command -v "$tool" >/dev/null || fail "Не найден $tool"; done
}
check_ip() {
    local n
    [[ $host =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || fail "Неверный IPv4"
    for n in ${host//./ }; do
        [[ $n == 0 || $n != 0* ]] && (( n <= 255 )) || fail "Неверный IPv4"
    done
    (( ${host%%.*} > 0 && ${host%%.*} < 224 )) || fail "Неверный IPv4"
}
check_port() {
    [[ $port =~ ^[1-9][0-9]{0,4}$ ]] && (( port <= 65535 )) || fail "Порт от 1 до 65535"
    extra=""
    if (( port != 5000 )); then extra=" $port"; fi
}
probe() {
    timeout 4 bash -c 'exec 3<>/dev/tcp/$1/$2' _ "$host" "$port" 2>/dev/null ||
        (fail "Нет TCP-соединения с $host:$port. Проверьте IP, Wi-Fi, порт и разрешение Windows Firewall.")
}
server=
win=
clients=()
cleanup() {
    trap '' INT TERM HUP PIPE
    set +e
    for pid in "${clients[@]}"; do kill -TERM "$pid" 2>/dev/null; done
    if [[ $server ]]; then
        touch "$win/stop"
        wait "$server"
        powershell.exe -NoProfile -NonInteractive -Command '
            $p = Get-CimInstance Win32_Process | Where-Object {
                $_.Name -eq "dotnet.exe" -and
                $_.CommandLine.Contains($env:PACMAN_DB) -and $_.CommandLine.Contains("Pacman.Server.dll")
            }
            foreach ($item in $p) {
                Write-Warning "Stopping remaining demo server"
                $proc = Get-Process -Id $item.ProcessId -ErrorAction SilentlyContinue
                if ($proc) { $proc.Kill(); $proc.WaitForExit() }
            }' || { echo "Проверьте сервер и базу в $win"; win=; }
        if [[ $win && -f $win/ready ]] && ! save_db; then
            echo "База не перенесена. Сохранена рабочая копия $win/game.db" >&2
            win=
        fi
        cat "$logs/windows.log"
    fi
    wait
    if [[ $win ]]; then rm -rf -- "$win"; fi
    if [[ ${db:-} ]]; then flock -u 9; fi
    rm -rf -- "$logs"
}
options=(-p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true)
prepare() {
    require dotnet timeout
    [[ -n ${DISPLAY:-} ]] || fail "Проверьте WSLg и DISPLAY"
    logs=$(mktemp -d)
    trap cleanup EXIT
    trap 'exit 130' INT TERM HUP PIPE
    ulimit -c 0
    dotnet build src/Pacman.Client "${options[@]}"
}
play() {
    local names=("$@") name status finished i
    echo "Игроки: $1 и $2. Остановка: Ctrl+C"
    for name; do
        dotnet src/Pacman.Client/bin/Debug/net10.0/Pacman.Client.dll \
            --host "$host" --port "$port" --name "$name" >"$logs/$name.log" 2>&1 &
        clients+=("$!")
    done
    while (( ${#clients[@]} )); do
        status=0
        wait -n -p finished ${server:+"$server"} "${clients[@]}" || status=$?
        if [[ $finished == "$server" ]]; then
            tail "$win"/*.log >&2
            fail "Сервер завершился"
        fi
        for i in "${!clients[@]}"; do
            if [[ ${clients[i]} == "$finished" ]]; then
                unset 'clients[i]'
                if (( status )); then
                    tail "$logs/${names[i]}.log" >&2
                    fail "Окно ${names[i]} завершилось с кодом $status"
                fi
                break
            fi
        done
    done
}
