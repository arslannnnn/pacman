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

## Таймаут входящей активности

После успешного `hello → welcome` сервер ожидает следующее полное корректное входящее сообщение не более 60 секунд. Значение настраивается при создании сервера. Каждый полностью принятый `ping`, `player_input` или другой допустимый кадр начинает новый интервал ожидания.

Таймаут охватывает чтение всего кадра. Передача отдельных байтов префикса или JSON не продлевает соединение: к сроку должен быть получен целый кадр. Исходящие `welcome`, `pong`, `room_state`, `game_state` и `game_over` не считаются входящей активностью и не сбрасывают таймер.

Клиенту рекомендуется отправлять `ping` регулярно, например каждые 20 секунд, даже если игрок не нажимает клавиши. Если полное входящее сообщение не получено вовремя, сервер закрывает сокет. Для участника Running-матча это обычное отключение: соперник получает техническую победу и `game_over`. Остальные соединения и комнаты продолжают работу.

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

Коды текущей версии:

- `expected_hello`, `incompatible_protocol_version`, `invalid_client_name`, `invalid_message` — ошибка handshake/framing/JSON, соединение закрывается;
- `unexpected_message` — известное сообщение недопустимо от подключённого клиента;
- `room_not_found`, `room_full`, `room_finished`, `room_limit_reached` — вход или создание невозможны;
- `already_joined`, `already_in_room` — повторное присоединение;
- `not_in_room` — выход без участия;
- `invalid_direction`, `input_rejected` — неверная команда движения или ввод вне Running-матча.

Ошибки игровых команд оставляют соединение открытым. Если поток уже повреждён либо сокет отключён, сервер может не доставить `error`.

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
