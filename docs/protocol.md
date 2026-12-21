# Игровой протокол Pac-Man PvP Race

## Версия и транспорт

Текущая версия протокола — **1**. Сервер принимает только эту версию. Транспорт — TCP; реализация использует только `System.Net.Sockets.Socket`.

Каждое сообщение имеет вид:

```text
+----------------------+-----------------------------+
| uint32, Big Endian   | UTF-8 JSON                  |
| длина JSON, 4 байта  | ровно указанное число байт  |
+----------------------+-----------------------------+
```

Префикс не входит в длину. Допустимый размер JSON — от 1 до 65 536 байт (64 KiB). Длина проверяется до выделения буфера. TCP является потоком, поэтому получатель дочитывает префикс и тело независимо от границ вызовов `ReceiveAsync`; отправка одного кадра также продолжается до записи всех байтов.

Во всех сообщениях обязательно строковое поле `type`. Имена полей чувствительны к регистру. Неизвестные типы и лишние поля отклоняются. GUID передаются JSON-строкой в стандартном формате.

## Служебные сообщения

### `hello` — клиент → сервер

Первое сообщение после установления TCP-соединения.

```json
{"type":"hello","protocolVersion":1,"clientName":"player-one"}
```

По умолчанию сервер ожидает полный корректный кадр `hello` не более 5 секунд с момента принятия TCP-соединения. Таймаут охватывает чтение четырёхбайтового префикса и всего JSON-тела и может быть настроен при создании сервера. Если клиент не завершил передачу вовремя, сокет закрывается без дополнительного сообщения. После успешного `hello` первоначальный таймаут уничтожается и заменяется таймаутом неактивности.

### `welcome` — сервер → клиент

```json
{"type":"welcome","protocolVersion":1,"connectionId":"f74dfaa3-b763-4d0c-9be8-42a270fe3154"}
```

`connectionId` предназначен для диагностики. Клиент не передаёт его в игровых командах.

### `ping` / `pong`

```json
{"type":"ping","requestId":"e15acd9a-bff5-4ada-af8d-e3bb60593d5e"}
```

```json
{"type":"pong","requestId":"e15acd9a-bff5-4ada-af8d-e3bb60593d5e"}
```

Сервер возвращает исходный `requestId`.

## Top-Scores

### `get_leaderboard` — клиент → сервер

Запрашивает лучшие отдельные результаты матчей. Сообщение доступно любому клиенту после успешного `hello → welcome`: до входа в комнату, в Waiting- и Running-комнате и после завершения матча, пока TCP-соединение активно. Запрос не изменяет комнату, не вызывает игровой тик и не зависит от участия клиента в матче.

Без `limit` сервер использует значение 10:

```json
{"type":"get_leaderboard"}
```

Пользовательский `limit` должен быть целым числом от 1 до 100 включительно:

```json
{"type":"get_leaderboard","limit":5}
```

### `leaderboard` — сервер → клиент

```json
{"entries":[{"rank":1,"playerName":"Alice","score":120,"result":"win","finishedAtUtc":"2026-01-02T12:00:00+00:00"}],"type":"leaderboard"}
```

`entries` всегда является массивом; для пустой базы сервер возвращает `[]`. Каждая строка содержит место в текущей выборке, отображаемое имя, очки, исход (`win`, `loss` или `draw`) и UTC-время завершения. Внутренние идентификаторы SQLite, RoomId, PlayerId и путь к базе не передаются.

Результаты отсортированы по `score DESC`, затем `finished_at_utc ASC`, затем `id ASC`. Одинаковые имена не объединяются. Сервер читает актуальные данные для каждого запроса без кэша.

## Достижения

После `hello → welcome` клиент может запросить прогресс по тому же TCP-соединению независимо от комнаты. Интерфейс предлагает запрос только в лобби. До handshake сервер отвечает `expected_hello` и закрывает соединение. Запрос содержит ровно одно поле. Дополнительные поля, в том числе имя, идентификатор игрока, счёт или прогресс, приводят к `invalid_message` и закрытию соединения.

```json
{"type":"get_achievements"}
```

Сервер использует `hello.clientName` текущей сессии. Имена сравниваются точно, с учётом регистра и пробелов. Авторизации нет, одинаковые имена имеют общий прогресс. Пример ответа после одной победы со счётом 120 очков

```json
{
  "type": "achievements",
  "entries": [
    {"id":"first_victory","title":"First Victory","description":"Win your first match","current":1,"target":1,"unlocked":true},
    {"id":"collector","title":"Collector","description":"Score 100 points in one match","current":120,"target":100,"unlocked":true},
    {"id":"expert_collector","title":"Expert Collector","description":"Score 500 points in one match","current":120,"target":500,"unlocked":false},
    {"id":"experienced_player","title":"Experienced Player","description":"Finish 3 matches","current":1,"target":3,"unlocked":false},
    {"id":"champion","title":"Champion","description":"Win 3 matches","current":1,"target":3,"unlocked":false}
  ]
}
```

В ответе всегда пять записей. Без сохранённых результатов во всех записях `current = 0` и `unlocked = false`. Сервер возвращает фактический прогресс без ограничения значением `target`. [Правила подсчёта](achievements.md) основаны только на сохранённых результатах.

## Таймаут входящей активности

После успешного `hello → welcome` сервер ожидает следующее полное корректное входящее сообщение не более 60 секунд. Значение настраивается при создании сервера. Каждый полностью принятый `ping`, `player_input`, `get_leaderboard` или другой допустимый кадр начинает новый интервал ожидания.

Таймаут охватывает чтение всего кадра. Передача отдельных байтов префикса или JSON не продлевает соединение: к сроку должен быть получен целый кадр. Исходящие `welcome`, `pong`, `room_state`, `game_state` и `game_over` не считаются входящей активностью и не сбрасывают таймер.

Клиенту рекомендуется отправлять `ping` регулярно, даже если игрок не нажимает клавиши. Текущий `PacmanNetworkClient` использует интервал 15 секунд. Если полное входящее сообщение не получено вовремя, сервер закрывает сокет. Для участника Running-матча это обычное отключение: соперник получает техническую победу и `game_over`. Остальные соединения и комнаты продолжают работу.

### `error` — сервер → клиент

```json
{"type":"error","code":"room_full","message":"The requested room already has two participants."}
```

## Комнаты

### `create_room`, `room_created`, `room_state`

```json
{"type":"create_room"}
```

Операция атомарно создаёт комнату и присоединяет создателя как игрока 1. В ответ последовательно приходят:

```json
{"type":"room_created","roomId":"11111111-1111-1111-1111-111111111111"}
```

```json
{"type":"room_joined","roomId":"11111111-1111-1111-1111-111111111111","playerId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","playerSlot":1}
```

```json
{"type":"room_state","room":{"roomId":"11111111-1111-1111-1111-111111111111","status":"waiting","snapshotNumber":0,"participantCount":1,"capacity":2,"result":null}}
```

### `list_rooms` / `room_list`

```json
{"type":"list_rooms"}
```

```json
{"type":"room_list","rooms":[{"roomId":"11111111-1111-1111-1111-111111111111","status":"waiting","participantCount":1,"capacity":2}]}
```

Статус комнаты: `waiting`, `running` или `finished`.

### `join_room` / `room_joined`

```json
{"type":"join_room","roomId":"11111111-1111-1111-1111-111111111111"}
```

```json
{"type":"room_joined","roomId":"11111111-1111-1111-1111-111111111111","playerId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","playerSlot":2}
```

`playerId` назначает сервер. После присоединения второго игрока комната переходит в `running`, и оба клиента начинают получать `game_state`.

### `leave_room` / `room_left`

```json
{"type":"leave_room"}
```

```json
{"type":"room_left","roomId":"11111111-1111-1111-1111-111111111111"}
```

Выход во время матча завершает его техническим поражением вышедшего игрока. При физическом отключении подтверждение `room_left` доставить невозможно, но оставшийся игрок получает `game_over`.

## Игра

### `player_input` — клиент → сервер

```json
{"type":"player_input","direction":"left"}
```

Допустимы только `none`, `up`, `down`, `left`, `right`. В сообщении нет `playerId`, координат, счёта или жизней: координатор определяет игрока по серверному состоянию TCP-соединения. Для каждого игрока хранится только последнее ещё не применённое направление.

### `game_state` — сервер → клиент

Полный снимок отправляется примерно 10 раз в секунду. Игровая симуляция выполняется отдельно с частотой 20 тиков/с.

```json
{
  "type":"game_state",
  "state":{
    "roomId":"11111111-1111-1111-1111-111111111111",
    "status":"running",
    "snapshotNumber":24,
    "width":21,
    "height":21,
    "walls":[{"x":0,"y":0},{"x":1,"y":0}],
    "players":[
      {"playerId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","position":{"x":2,"y":1},"direction":"right","score":10,"lives":3,"isEliminated":false},
      {"playerId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","position":{"x":19,"y":19},"direction":"none","score":0,"lives":3,"isEliminated":false}
    ],
    "ghosts":[{"ghostId":1,"position":{"x":10,"y":9},"direction":"up"}],
    "remainingPellets":[{"x":3,"y":1},{"x":4,"y":1}],
    "remainingTimeMilliseconds":118800,
    "result":null
  }
}
```

`walls` и `remainingPellets` содержат координаты клеток. `snapshotNumber` монотонен в пределах матча и соответствует номеру завершённого 50-миллисекундного тика. Один сформированный снимок комнаты отправляется обоим участникам, поэтому его номер и содержимое совпадают.

### `game_over` — сервер → клиент

`game_over` содержит ту же полную структуру `state`, но со статусом `finished` и результатом:

```json
{
  "type":"game_over",
  "state":{
    "roomId":"11111111-1111-1111-1111-111111111111",
    "status":"finished",
    "snapshotNumber":25,
    "width":21,
    "height":21,
    "walls":[{"x":0,"y":0}],
    "players":[
      {"playerId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","position":{"x":2,"y":1},"direction":"right","score":10,"lives":3,"isEliminated":false},
      {"playerId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","position":{"x":19,"y":19},"direction":"none","score":0,"lives":3,"isEliminated":false}
    ],
    "ghosts":[{"ghostId":1,"position":{"x":10,"y":9},"direction":"up"}],
    "remainingPellets":[{"x":3,"y":1}],
    "remainingTimeMilliseconds":118750,
    "result":{"winnerPlayerId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","reason":"disconnect","disconnectedPlayerId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","isDraw":false}
  }
}
```

`reason` — серверная причина завершения: `disconnect`, `timeexpired`, `allpelletscollected` или `allplayerseliminated`. `game_over` отправляется каждому оставшемуся участнику один раз, после чего завершённая комната удаляется.

## Ошибки

Сервер отправляет клиенту только стабильный код и безопасное описание без stack trace и внутренних деталей исключения.

| Код | Когда возвращается | Соединение |
|---|---|---|
| `expected_hello` | Первое полное сообщение не является `hello` | Закрывается |
| `incompatible_protocol_version` | Версия в `hello` не равна текущей версии сервера | Закрывается |
| `invalid_client_name` | Имя в `hello` пустое или длиннее 64 символов | Закрывается |
| `invalid_message` | Некорректный length-prefix, malformed JSON, отсутствующий/нестроковый/неизвестный `type`, неправильный тип поля, лишнее поле или иное несоответствие схеме | Закрывается |
| `unexpected_message` | Корректный известный тип нельзя отправлять от клиента в текущем состоянии, например `welcome` после handshake | Сохраняется |
| `room_not_found` | `join_room` содержит корректный GUID несуществующей комнаты | Сохраняется |
| `already_joined` | Участник повторно входит в ту же комнату | Сохраняется |
| `already_in_room` | Участник пытается войти или создать комнату, уже находясь в другой | Сохраняется |
| `room_full` | В комнате уже два участника | Сохраняется |
| `room_finished` | Матч запрошенной комнаты завершён | Сохраняется |
| `room_limit_reached` | Достигнут серверный лимит комнат | Сохраняется |
| `join_failed` | Операция комнаты отклонена по непредвиденной безопасно обрабатываемой причине | Сохраняется |
| `not_in_room` | Получен `leave_room`, когда соединение не состоит в комнате | Сохраняется |
| `invalid_direction` | `direction` не входит в `none`, `up`, `down`, `left`, `right` | Сохраняется |
| `input_rejected` | Корректное направление отправлено вне Running-матча или команда не принадлежит участнику комнаты | Сохраняется |
| `invalid_limit` | Целочисленный `limit` в `get_leaderboard` находится вне диапазона 1…100 | Сохраняется |
| `leaderboard_unavailable` | SQLite временно недоступна или сохранённые данные рейтинга не могут быть безопасно прочитаны | Сохраняется |
| `achievements_unavailable` | Сервер не смог прочитать прогресс достижений из SQLite | Сохраняется |

Строка, не являющаяся GUID в `join_room`, является нарушением схемы и даёт `invalid_message`; корректный, но неизвестный GUID даёт `room_not_found`. Аналогично лишние `playerId`, координаты, счёт или жизни в `player_input` считаются нарушением схемы: команда не применяется, отправляется `invalid_message`, затем соединение закрывается. Идентификатор управляемого игрока всегда определяется сервером по TCP-сессии.

Для `get_leaderboard` дробный или строковый `limit`, а также неизвестные поля являются нарушением JSON-схемы: сервер возвращает `invalid_message` и закрывает соединение. Значения `0`, отрицательные целые числа и числа больше 100 структурно корректны, поэтому дают восстанавливаемую ошибку `invalid_limit`. Запрос до handshake получает `expected_hello`, как и любой другой тип первого сообщения.

При ошибке игрового уровня клиент может исправить команду и продолжить работу, например отправить `ping`. При ошибке framing/JSON дальнейшие границы потока или намерение клиента ненадёжны, поэтому после попытки отправить `invalid_message` сервер закрывает сокет. Если кадр оборван, истёк timeout или сокет уже повреждён, доставить `error` может быть невозможно.

## Последовательность матча

```text
Клиент 1                 Сервер                  Клиент 2
   |-- TCP connect -------->|<-------- TCP connect --|
   |-- hello -------------->|<-------------- hello --|
   |<------------- welcome -|- welcome ------------->|
   |-- create_room -------->|
   |<-- room_created -------|
   |<-- room_joined(slot 1)-|
   |<-- room_state(waiting)-|
   |                        |<--------- list_rooms ---|
   |                        |---------- room_list --->|
   |                        |<---------- join_room ---|
   |                        |-- room_joined(slot 2) ->|
   |<==== game_state =======|======= game_state ====>|
   |-- player_input ------->|<------ player_input ---|
   |<==== game_state =======|======= game_state ====>|
   |<===== game_over =======|======== game_over ====>|
```

Ошибка или медленная отправка одному соединению не останавливает тики и другие комнаты. На отправку установлен ограниченный timeout; снимки не ставятся в неограниченную очередь.
