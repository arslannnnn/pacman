# Проверка требований проекта

Дата аудита: **26 ноября 2026 года**. Состояние до заключительного документационного коммита задания №25: ветка `main`, 24 коммита, 356 проходящих тестов.

Статусы:

- **Реализовано** — подтверждается кодом и автоматическими тестами.
- **Частично** — код существует, но остаётся обязательная ручная или организационная проверка.
- **Не реализовано / не подтверждено** — в репозитории нет достаточного доказательства выполнения.

## Функциональные и технические требования

| Требование | Статус | Подтверждение |
|---|---|---|
| Выделенный сервер | Реализовано | Консольный [Pacman.Server](../src/Pacman.Server/Pacman.Server.csproj), запуск и остановка в [Program.cs](../src/Pacman.Server/Program.cs), серверный цикл в [PacmanTcpServer.cs](../src/Pacman.Server/PacmanTcpServer.cs). |
| Только `System.Net.Sockets.Socket` | Реализовано | [PacmanTcpServer.cs](../src/Pacman.Server/PacmanTcpServer.cs), [PacmanNetworkClient.cs](../src/Pacman.Client/PacmanNetworkClient.cs), [SocketMessageTransport.cs](../src/Pacman.Shared/SocketMessageTransport.cs). В проектах нет `TcpClient`, `TcpListener`, ASP.NET, SignalR или WebSocket. |
| Два независимых клиента в одном PvP-матче | Реализовано | [FullMatchEndToEndTests.cs](../tests/Pacman.Tests/FullMatchEndToEndTests.cs), `SecondClientListsRoomJoinsAndStartsMatchForBothClients` в [NetworkMatchIntegrationTests.cs](../tests/Pacman.Tests/NetworkMatchIntegrationTests.cs). |
| Авторитарность сервера | Реализовано | Клиент передаёт только направление без PlayerId в [GameProtocolMessages.cs](../src/Pacman.Shared/GameProtocolMessages.cs); координаты, точки, столкновения, жизни и результат вычисляют [GameEngine.cs](../src/Pacman.GameLogic/GameEngine.cs) и [GameSessionCoordinator.cs](../src/Pacman.Server/GameSessionCoordinator.cs). Проверяется [ClientInputIntegrationTests.cs](../tests/Pacman.Tests/ClientInputIntegrationTests.cs) и полным E2E-тестом. |
| Непрерывная игра в реальном времени | Реализовано | Сервер выполняет тики каждые 50 мс и публикует снимки каждые 100 мс в [PacmanTcpServer.cs](../src/Pacman.Server/PacmanTcpServer.cs). Частоты и модель времени описаны в [architecture.md](architecture.md) и [game-rules.md](game-rules.md). |
| Пользовательский TCP/JSON-протокол | Реализовано | Версия 1, UTF-8 JSON и четырёхбайтовый Big Endian length-prefix реализованы в [MessageFraming.cs](../src/Pacman.Shared/MessageFraming.cs), [ProtocolSerializer.cs](../src/Pacman.Shared/ProtocolSerializer.cs) и описаны в [protocol.md](protocol.md). |
| Корректная обработка TCP-потока | Реализовано | Точное чтение частичных prefix/body и полная запись кадра — [SocketMessageTransport.cs](../src/Pacman.Shared/SocketMessageTransport.cs); тесты — [MessageFramingTests.cs](../tests/Pacman.Tests/MessageFramingTests.cs) и [SocketMessageTransportTests.cs](../tests/Pacman.Tests/SocketMessageTransportTests.cs). |
| Handshake, heartbeat и таймауты | Реализовано | `hello/welcome`, handshake 5 с, idle timeout 60 с и `ping/pong`: [PacmanTcpServer.cs](../src/Pacman.Server/PacmanTcpServer.cs), [PacmanNetworkClient.cs](../src/Pacman.Client/PacmanNetworkClient.cs), [HandshakeTimeoutTests.cs](../tests/Pacman.Tests/HandshakeTimeoutTests.cs), [IdleTimeoutTests.cs](../tests/Pacman.Tests/IdleTimeoutTests.cs). |
| Полностью работающий матч | Реализовано | Движение, общие точки, очки, призраки, жизни и причины завершения покрыты тестами `GameEngine*`, [GhostCollisionTests.cs](../tests/Pacman.Tests/GhostCollisionTests.cs) и [FullMatchEndToEndTests.cs](../tests/Pacman.Tests/FullMatchEndToEndTests.cs). |
| Несколько одновременных матчей | Реализовано | [MatchManager.cs](../src/Pacman.Server/MatchManager.cs); четыре клиента и две комнаты проверяются в `TwoConcurrentRoomsRemainIsolatedWhenOneMatchFinishes` и `TwoMatchesWithFourClientsRemainIsolated`. |
| Графический клиент | Реализовано; ручная приёмка не подтверждена | Raylib-cs 8.1.0, лобби, поле, персонажи, HUD, результат и Top-Scores находятся в [Pacman.Client](../src/Pacman.Client). Геометрия и view-model проверяются headless-тестами, но полный ручной GUI-чек-лист из [end-to-end-testing.md](end-to-end-testing.md) в истории репозитория не отмечен как выполненный. |
| Клиент не рассчитывает игровое состояние | Реализовано | [ClientGameStateStore.cs](../src/Pacman.Client/ClientGameStateStore.cs) хранит серверные DTO; [GameRenderer.cs](../src/Pacman.Client/GameRenderer.cs) только рисует; клиент не ссылается на `Pacman.GameLogic`. |
| SQLite и сохранение результатов | Реализовано | Схема — [ScoreDatabase.cs](../src/Pacman.Server/ScoreDatabase.cs); атомарное сохранение — [MatchResultRepository.cs](../src/Pacman.Server/MatchResultRepository.cs); интеграции — [MatchResultPersistenceIntegrationTests.cs](../tests/Pacman.Tests/MatchResultPersistenceIntegrationTests.cs). |
| Top-Scores | Реализовано | [LeaderboardRepository.cs](../src/Pacman.Server/LeaderboardRepository.cs), сетевые DTO и запрос, экран клиента; тесты — [LeaderboardRepositoryTests.cs](../tests/Pacman.Tests/LeaderboardRepositoryTests.cs) и [LeaderboardNetworkIntegrationTests.cs](../tests/Pacman.Tests/LeaderboardNetworkIntegrationTests.cs). |
| Автоматические тесты | Реализовано | Один xUnit-проект [Pacman.Tests](../tests/Pacman.Tests/Pacman.Tests.csproj), 356 тестов, включая raw-Socket, client/server и SQLite E2E. Команды — в [README.md](../README.md) и [end-to-end-testing.md](end-to-end-testing.md). |
| Документация архитектуры, правил и протокола | Реализовано | [architecture.md](architecture.md), [protocol.md](protocol.md), [game-rules.md](game-rules.md), [match-lifecycle.md](match-lifecycle.md), [top-scores.md](top-scores.md), [end-to-end-testing.md](end-to-end-testing.md). |

## Комплектация решения

| Проверка | Статус | Результат |
|---|---|---|
| Все необходимые проекты находятся в solution | Реализовано | [Pacman.slnx](../Pacman.slnx) содержит четыре проекта `src` и `Pacman.Tests`. |
| Нет циклических зависимостей | Реализовано | Client → Shared; GameLogic → Shared; Server → GameLogic + Shared; Tests → все тестируемые проекты. Сервер не зависит от Raylib. |
| Пакеты соответствуют заданию | Реализовано | Raylib-cs 8.1.0 только в Client; Microsoft.Data.Sqlite 10.0.15 только в Server; xUnit-пакеты только в Tests. ORM и сетевых обёрток нет. |
| Сгенерированные и локальные файлы исключены | Реализовано | [.gitignore](../.gitignore) исключает `bin`, `obj`, артефакты тестов, логи, временные файлы, IDE-настройки и SQLite-файлы. Tracked `.db`/`.sqlite`, `bin` и `obj` не обнаружены. |

## Git, совместная работа и GitVerse

| Требование | Статус | Фактическое состояние на момент аудита |
|---|---|---|
| Использование Git | Реализовано | В `main` присутствуют 24 осмысленных коммита без сгенерированных build-артефактов. |
| Сохранённая существующая история | Реализовано | История линейно доступна от `3f42b41` до `bd7c75a`; переписывание авторов или дат в рамках аудита не выполнялось. |
| Работа двух участников | Не подтверждено | `git shortlog -sne --all` показывает одного автора. Документ распределения ответственности существует, но коммитов второго участника пока нет. |
| Работа в течение двух месяцев | Не выполнено по доступной истории | Первый коммит датирован 22 ноября 2026 года, последний перед аудитом — 26 ноября 2026 года. Количество коммитов не заменяет фактическую продолжительность работы. |
| Публикация в GitVerse | Не выполнено / не подтверждено | Настроен только `origin` на GitHub. Remote GitVerse отсутствует, сетевой импорт не выполнялся. Безопасная инструкция дана в [gitverse-migration.md](gitverse-migration.md). |
| Ветки второго участника и Pull Request | Пока не начато | В репозитории видна только `main` и `origin/main`. Рекомендуемый процесс описан в [teammate-handoff.md](teammate-handoff.md). |
| Теги релизов | Не реализовано, не является игровым требованием | Теги отсутствуют. При необходимости их следует создавать осмысленно, а не ради количества. |

## Вывод перед защитой

Игровые, сетевые, серверные, SQLite- и автоматизированные требования реализованы. До формальной сдачи остаются внешние действия, которые нельзя подтвердить кодом: выполнить и зафиксировать ручную GUI-проверку на целевой машине, создать пустой репозиторий GitVerse и перенести неизменённую историю, подключить второго участника через отдельную ветку/PR. Требование о двух месяцах нельзя исправлять подделкой дат или искусственными коммитами; его фактическое состояние необходимо честно согласовать с преподавателем.
