# UI polish progress

Финальный статус на 21 декабря 2026 года: UI-работа завершена, 25 коммитов Zerawer1 присутствуют в `main`. Приведённые ниже количества тестов относятся к соответствующим историческим UI-этапам. После исправления регрессии управления при респауне полный актуальный набор составляет 630/630 тестов.

## UI-01 — Centralize the palette

Completed on 2026-11-30. `UiPalette` owns semantic colors for backgrounds,
text, headings, errors, selection, borders, players, ghosts, maze and results.
`Program`, `GameRenderer` and `LeaderboardRenderer` use this palette; character
color conversion is shared and callable without a graphics context. Existing
RGBA values, geometry, controls and networking are preserved.

Added eight headless cases in `UiPaletteTests`: five character mappings,
unknown-color fallback, distinct visible character colors and core UI roles.
The unmodified baseline had 355/356 passing tests on Windows: an unavailable
loopback server produced `TimeoutException` before `SocketException`. Updated
only that test to allow either failure while still requiring a UI connection
error event and a nonempty explanation. Production networking is untouched.

Validation: restore succeeded; build had zero warnings/errors; the full suite
passed twice, 364/364 each time. `git diff --check` passed. Launched both graphical
clients against a local test server and inspected the connected lobby. Also
rendered and visually inspected game/HUD, result, leaderboard and error screens
at 800×600 using the actual renderers and fixture DTOs in a temporary Raylib
harness outside the repository. No generated files or local database are committed.

Limitations: fixture render checks do not replace a complete manual two-player
input walkthrough or DPI/scaling testing. Network lifecycle is covered by the
existing integration suite. Typography, buttons and future UI stages are separate.

## UI-02 — Shared typography, text layout and spacing

Completed on 2026-11-30. Added `UiStyle` for the built-in font size hierarchy,
margins and line spacing, and `UiText` for consistent drawing across the lobby,
HUD, results and leaderboard. Removed duplicate centering implementations.
Page titles use 32px, headings 24px, body 20px, small text 18px and captions
16px. Lobby keyboard instructions now occupy two readable lines. Long text
is fitted with ellipses; leaderboard names/scores are bounded by their columns.
`UiTextLayout` performs width-based fitting without graphics dependencies and
preserves complete Unicode text elements during truncation.

Added 13 headless cases for exact fit, truncation, insufficient/zero/negative
width, empty strings, combining accents, surrogate pairs, variable glyph widths
and centering. Restore succeeded; build had zero warnings/errors; full suite
passed twice at 377/377. `git diff --check` passed. Fixture renders at 800×600
were generated using the actual renderers; result and leaderboard typography
were visually inspected. Geometry of the maze and keyboard behavior are unchanged.

Limitations: the built-in Raylib font still determines supported glyphs. This
stage does not add a Unicode font or implement window resizing/DPI adaptation.

## UI-03 — Reusable Raylib button component

Completed on 2026-11-30. Added `UiButton` with normal, highlighted and disabled
appearance using `UiPalette` and `UiStyle`. Headless `UiButtonLayout` centers
and fits labels, rejects invalid bounds, and partitions a button row with
consistent margins/gaps. `LobbyButtonBar` reuses it for Create, Refresh, Scores,
Join and Leave. Availability is supplied from existing client/controller state;
Join is highlighted when available. All existing keyboard handling is unchanged.
The seven existing room rows and the new button row fit without overlap at
800×600, with a separate keyboard hint below the buttons.

Added 15 headless cases for centered/fitted labels, invalid or undersized bounds,
row spacing at three widths, caller-provided availability, highlighted Join and
separation from room rows/footer. Restore succeeded; build had zero warnings/errors;
full suite passed twice at 392/392. `git diff --check` passed. Actual Raylib fixture
renders of the button states and the seven-row lobby/footer were inspected.

Limitations: buttons are keyboard action indicators in this stage. Mouse hit
testing and click routing belong to UI-04. No new packages, network changes or
server/game-logic changes were introduced. Three stages are completed today;
the next scheduled task is UI-04, with two stages per day from 2026-12-01.


## UI-04 — Mouse actions in the lobby

Completed on 2026-12-01 at the user's request to perform today's two stages early.
`LobbyPointerInput` maps a left-button press to the five existing lobby actions.
`Program` uses the same button geometry and availability for drawing and input,
reuses existing controller calls, and ignores lobby clicks on other screens.
Disabled buttons do nothing; holding the mouse does not repeat requests. `UiButton`
now highlights enabled buttons on hover. Keyboard controls remain available.

Added 12 headless cases covering all five actions, disabled buttons, press versus
hold, bounds, gaps and absent controls. Restore succeeded; build: zero warnings
and errors; two full test runs: 404/404. Diff whitespace check passed.
Limitations: no manual OS mouse walkthrough in this stage; routing/geometry are
covered headlessly and existing integration tests cover the controller actions.
Room selection by mouse remains UI-05.


## UI-05 — Select rooms with the mouse

Completed on 2026-12-01. `LobbyRoomListLayout` shares visible-row positions and
hit testing, including the existing seven-row scrolling offset. `Program` resolves
clicks to stable RoomId values. `ClientLobbyController.SelectRoomById` selects only
joinable rooms and refuses changes during pending actions or while in a room.
A click selects; Enter or the Join button still performs the server request.
Full/finished rooms, removed IDs, row gaps and clicks outside the list are ignored.
Keyboard navigation remains compatible and the existing layout is preserved.

Added eight cases in `LobbyRoomSelectionTests` and `ClientLobbyControllerTests`:
visible/empty/scrolled rows, stable selection across refresh/reorder, unavailable
rooms and a real TCP integration test for selection followed by explicit Join.
Restore succeeded; build: zero warnings/errors; full suite passed twice, 412/412.
`git diff --check` passed. No server, shared protocol or game-logic changes.
Limitations: manual OS mouse walkthrough was not performed; geometry/routing and
server joining were tested headlessly. Mouse wheel scrolling remains UI-06.
Today's two commits are complete; the next scheduled stage is UI-06 on December 2.


## UI-06 — Scrollable room list

Completed on 2026-12-02. Added `LobbyRoomListViewport` to keep wheel scrolling
independent of selection and preserve the visible page between frames. Wheel
input applies only over the lobby list; fractional deltas accumulate, scrolling
is clamped, refresh handles shrinking/empty lists, and keyboard navigation
reveals the selected room. Mouse hit testing uses the same scrolled layout.
`LobbyRoomListRenderer` shows the visible range/total, a proportional scrollbar,
a selected-row background, muted unavailable rooms and a useful empty state.
`Program` and `LobbyRoomListLayout` use the shared viewport geometry.

Added 12 headless cases in `LobbyRoomListViewportTests` for bounds, nonfinite
input, fractional scrolling, persistence across frames, scrolled click mapping,
keyboard reveal, refresh/reset and scrollbar endpoints. The existing 26 relevant
selection/controller cases passed before editing. Restore succeeded; build had
zero warnings/errors; full suite passed twice at 424/424. Diff whitespace check
passed. Actual Raylib fixture renders of empty and scrolled 20-room lists were
visually inspected at 800x600, including buttons/footer spacing.

Limitations: no native mouse-wheel walkthrough with two running clients in this
stage; visual verification used fixture DTOs. The scrollbar is an indicator,
not a draggable control. Server, networking and game logic are unchanged.
Only the last scheduled slot was available today; no catch-up commit was made.

## UI-07 — Dedicated waiting room screen

Completed on 2026-12-03. `WaitingRoomViewModel` selects the waiting screen only
for a connected client in a server-confirmed waiting room, without a final result.
`WaitingRoomRenderer` shows the same short room code as the lobby, the local
player's name, an open opponent seat, automatic-start guidance, leave-request
status and errors. Existing lobby buttons and keyboard actions remain available
under their existing rules. `Program` switches to this screen and suppresses
scrolling of the hidden room list. Match start remains entirely server-driven.

Added 11 headless cases in `WaitingRoomViewModelTests`: room status and casing,
connection states, missing room, final result, room code, blank error handling,
and pending exit with an error. Restore succeeded; build had zero warnings and
errors; all 435 tests passed. Actual Raylib fixture renders at 800x600 were
visually inspected for waiting and leaving/error states with a long player name.

Limitations: fixture rendering does not replace a manual two-client walkthrough;
no such walkthrough was performed in this stage. No server, shared protocol,
network client or game-logic changes. UI-06 and UI-07 are being incorporated into
main at the user's explicit request, preserving their separate commits.

## UI-08 — Maze contours and readable pellets

Completed on 2026-12-04. `MazeWallContours` derives exposed edges from the existing
prepared wall cells using grid-coordinate adjacency, so connected walls have no
internal seams and enclosed passages retain their boundaries. `GameRenderer`
draws dark wall interiors with blue contours, plus cream pellets with a subtle
halo and bright center. `UiPalette` owns the new colors. Existing maze layout,
pellet body radius, entity rendering, controls and server data remain unchanged.
Pellets are drawn at their exact prepared centers without rounding to pixels.

Added 11 headless cases in `MazeWallContoursTests` covering solid blocks, cell
boundaries, holes, diagonal walls, empty/duplicate cells, fractional scale and
offset, snapshot changes, input preservation and distinct palette roles.
The 18 existing relevant tests passed before editing. Restore succeeded; build
had zero warnings/errors; the full suite passed twice at 446/446. Whitespace
checks passed. Actual Raylib fixture renders of a rectangular map and the
default 21x21 map were visually inspected at 800x600.

Limitations: these renders use fixture snapshots, not a manual two-client match.
Contours are rebuilt from prepared wall data each frame; no persistent cache or
local game simulation was introduced. No changes to Server, Shared, GameLogic,
networking, packages or controls. This stage is published to both feature/ui-polish
and main, preserving one separate UI-08 commit.

## UI-09 — Pac-Man appearance and mouth animation

Completed on 2026-12-04. Extracted `PacmanRenderer` and headless
`PacmanVisualModel` from `GameRenderer`. Players now have an outer contour and
a directional eye, with a smooth 0.4-second mouth cycle. The renderer samples
the display clock once per maze frame; server position, radius, direction and
player color are preserved. Unknown directions keep a neutral circle. New
outline/eye colors live in `UiPalette`. No local movement or collision logic,
input changes, ghost changes or local-player highlighting were introduced.

Added 15 headless cases in `PacmanVisualModelTests`: four directions and eye
placement, missing/unknown direction, bounded periodic animation and wrap
continuity, invalid clock values, geometry at three scales, immediate snapshot
updates and stable player colors. The 66 relevant existing tests passed before
editing. Restore succeeded; build had zero warnings/errors; full suite passed
twice at 461/461. Diff whitespace check passed. Raylib fixture renders were
visually inspected for both players, all directions, two mouth phases, the
neutral fallback and the default 21x21 map at 800x600.

Limitations: the cosmetic mouth cycle continues while a player faces a wall;
it does not indicate server-confirmed movement or eating. Verification used
fixture renders and headless tests, not a manual two-client match. Server,
Shared, GameLogic, protocol and dependencies are unchanged. This is today's
second UI commit; UI-10 is reserved for the next scheduled day.

## UI-10 — Ghost silhouettes and directional eyes

Completed on 2026-12-08. Extracted `GhostRenderer` and headless `GhostVisualModel`
from `GameRenderer`. Ghosts now have an outlined, rounded silhouette, three
scallops along the lower edge and larger eyes with directional pupils.
`MazeLayoutCalculator` carries the already existing server Direction field into
client-only `GhostRenderData`; no network DTO changes are needed. Missing or
unknown direction centers the pupils. `UiPalette` owns the outline color, while
the three existing identity colors remain unchanged. Centers and body radii
remain server-derived; the silhouette stays within its previous outer extent.

Added 11 headless cases in `GhostVisualModelTests`: direction propagation from
server DTO to both pupils, neutral fallback, geometry and pupil containment at
three scales, immediate snapshot changes, stable color, source preservation and
removal of absent ghosts. The 20 relevant existing tests passed before editing.
Restore succeeded; build had zero warnings/errors; full suite passed twice at
472/472. Diff whitespace check passed. Raylib fixture renders were visually
inspected for all three colors in four directions plus neutral, and for the
default 21x21 map at 800x600.

Limitations: visual checks used fixture DTOs, not a manual two-client match.
No local simulation, networking, controls, server logic or package changes.
Only the final scheduled slot was available today, so one stage was completed;
missed days were not compensated with extra commits. Next stage: UI-11.

## UI-11 — Structured game HUD

Completed on 2026-12-09. `HudLayout` and `HudRenderer` replace the inline HUD
drawing in `GameRenderer` with separate player panels and a centered timer.
Each player panel has an identity-color accent, the existing YOU marker, a
clearly labeled score and a separate lives value. Text fits within its own
region, including large integer values. `HudViewModelBuilder` exposes a
server-derived low-time flag for 0–10,000 ms; the timer changes color/background
and displays TIME LOW. Unknown time keeps its placeholder without a warning.
`UiPalette` owns the new panel colors. The existing 70px HUD strip and maze
viewport are preserved; no local countdown is introduced.

Added 15 headless cases in `HudPresentationTests`: bounded, symmetric and
non-overlapping panels over seven widths, centered timer and unchanged maze
viewport, six warning thresholds, and snapshot reset/unknown-data behavior.
The 15 relevant existing tests passed before editing. Restore succeeded; build
had zero warnings/errors; full suite passed twice at 487/487. Diff whitespace
check passed. Actual Raylib fixture renders were inspected at 800x600 for the
normal match, low time with a zero-life player, unknown values and maximum
integer scores/lives/time; labels and values did not overlap.

Limitations: visual checks used fixture DTOs, not a manual two-client match.
At very narrow widths text is truncated or omitted; broader resizing behavior
remains UI-19. No server, protocol, game logic, input or dependency changes.
Publication uses a Moscow-time guard immediately before each commit and push.

## UI-12 — Identify the local player

Completed on 2026-12-09. `LocalPlayerHighlight` matches the server PlayerId to
visible prepared players and produces a four-arc marker wholly inside the grid
cell, outside the existing body. `GameRenderer` draws the local player last so
the opponent cannot hide that player's sprite when both occupy the same cell.
`HudRenderer` adds a matching light border and distinct panel background to the
existing YOU label. `UiPalette` centralizes the two new roles. Identity colors,
positions, body radii and game rules are preserved. Unknown IDs do not select a
fallback player; eliminated/absent players have no maze marker, while their own
HUD panel remains identifiable when their statistics are still present.

Added 13 headless cases in `LocalPlayerHighlightTests`: either player slot,
reordered DTOs, absent/empty/unknown IDs, elimination and zero lives, geometry at
three scales, snapshot movement/removal, shared cells, drawing order and source
preservation. The 27 relevant existing tests passed before editing. Restore
succeeded; build had zero warnings/errors; full suite passed at 500/500.
Raylib fixture renders were inspected for P1/P2 ownership, unknown identity,
elimination and overlapping players. The overlap check exposed an occlusion
issue; drawing the local player last fixed it and is covered by the tests.

Limitations: visual checks used fixtures, not a manual two-client match. In a
shared cell the local sprite may cover the opponent; both sets of statistics
remain visible in the HUD. No network, server, protocol, input or dependency
changes. This is today's second stage; UI-13 is for the next scheduled day.

## UI-13 — Controls help screen

Completed on 2026-12-10. Added `HelpOverlayController` and `HelpScreenRenderer`
with lobby, match and navigation controls. F1 opens help on any screen; F1,
Escape, Backspace or the existing reusable Back button closes it. `Program`
consumes opening, visible and closing frames before routing other actions,
clears queued directional input and blocks room-list scrolling/clicks underneath.
Network events continue to be processed, so closing help reveals the current
screen, including results received while help was open. The help screen states
explicitly that online matches keep running. F1 hints were added to lobby,
waiting, match, result and Top-Scores screens via `Program`, `GameRenderer`,
`WaitingRoomRenderer` and `LeaderboardRenderer`.

Added 13 headless cases in `HelpOverlayControllerTests`: normal closed input,
opening/visible/closing consumption, four close methods, simultaneous F1/Escape,
reopening, button bounds at four sizes and mouse hit testing. The 35 relevant
existing input tests passed before editing. Restore succeeded; build had zero
warnings/errors; full suite passed at 513/513. Raylib fixture renders of help,
waiting, results and Top-Scores were visually inspected at 800x600, including
button hover and the added shortcut hints. Diff whitespace check passed.

Limitations: no native keyboard/mouse or two-client walkthrough was performed;
input routing is covered headlessly and reviewed in Program. Opening help does
not pause the server or cancel an input already sent. The help content uses the
current fixed 800x600 layout; broader scaling remains UI-19. No protocol, server,
game-logic or package changes. Next stage: UI-14 in today's remaining slot.

## UI-14 — Victory screen

Completed on 2026-12-10. Added `VictoryScreenRenderer` and headless
`VictoryScreenLayout`, selected by `GameRenderer` only for the existing Win
outcome. A green victory banner, separate score cards, explicit WINNER badge
and a dedicated reason panel make the result easier to read. Technical victory
has a visible label, and either P1 or P2 can receive the winner styling. All
scores, winner flags, local-player labels and reason text come from the existing
`MatchResultViewModel`; scores are never compared to infer the winner. Missing
scores retain placeholders. `UiPalette` centralizes the new green panel fill.
Enter, Escape and F1 retain their existing actions. Other outcomes retain their
existing renderer for UI-15; sizes below 640x480 also use the existing fallback.

Added 12 headless cases in `VictoryScreenLayoutTests`: layout containment and
separation at three sizes, three non-win outcomes, four unsupported sizes, and
technical wins with lower scores for both player slots. The 15 relevant existing
result tests passed before editing. Restore succeeded; build had zero warnings
and errors; full suite passed at 525/525. Diff whitespace check passed. Raylib
fixture renders were inspected for a normal victory, a P2 technical victory,
missing scores, maximum score at 640x480, plus unchanged loss/draw screens.

Limitations: visual checks used fixtures, not a manual two-client match. Long
reason text uses the shared ellipsis fitting rule. No networking, server,
protocol, game logic or dependencies changed. This is today's second stage;
UI-15 is reserved for the next scheduled day.

## UI-15 — Defeat and draw screens

Completed on 2026-12-14. Generalized `VictoryScreenLayout` and
`VictoryScreenRenderer` to `MatchResultScreenLayout` and
`MatchResultScreenRenderer`, sharing the existing score cards and reason panel
across win, loss and draw. `MatchResultPresentation` selects a red defeat or
yellow draw banner using centralized palette fills. Cards identify the local
player, the server-selected winner, DEFEAT or DRAW. Missing scores remain `--`.
The technical loser now sees "Technical defeat" instead of "Technical victory".
The server draw flag consistently suppresses winner styling and takes priority
over any residual winner ID; scores never determine the outcome in the client.
Enter/Escape/F1 and networking are unchanged.

Changed files: GameRenderer, MatchResultViewModelBuilder, UiPalette, the two
renamed layout/renderer files, new MatchResultPresentation, renamed/expanded
MatchResultScreenLayoutTests, new MatchResultPresentationTests, and this report.
Added 10 presentation cases and six loss/draw layout cases, replacing two
obsolete non-win fallback expectations (net +14). Tests cover both player slots,
technical losses despite a higher score, normal losses, server draws despite
unequal scores or a residual winner ID, missing snapshots, and layout bounds.
All 27 baseline component tests passed before editing. Restore succeeded;
build completed with zero warnings/errors; both final full runs passed 539/539.
Raylib fixture images were inspected for loss, draw, technical P2 defeat,
missing scores, maximum scores at 640x480, and unchanged victory styling.

Limitations: these are rendered DTO fixtures, not a manual two-client match.
Neutral/unknown outcomes and dimensions below 640x480 retain the fallback.
Long reasons use the existing ellipsis rule. No server, shared protocol, game
logic, database, network client or dependency changes. Next stage: UI-16 in
today's remaining selected slot, 17:10 Moscow.

## UI-16 — Top-Scores presentation

Completed on 2026-12-15. Reworked `LeaderboardRenderer` with a contrasting table
header, alternating row fills, first-place highlighting based on the server rank,
right-aligned scores, bounded columns and an entry count. Names use existing
ellipsis fitting; ten-digit integer scores and UTC dates remain visible at
640x480 and 800x600. `LeaderboardScreenLayout` keeps all ten rows and the footer
separate. `LeaderboardStatusViewModel` supplies distinct loading, empty and error
panels with appropriate next-step hints. New table colors live in `UiPalette`.
The server order, requested limit, input controls and networking are unchanged.

Changed files: LeaderboardRenderer.cs, LeaderboardScreenLayout.cs,
LeaderboardStatusViewModel.cs, UiPalette.cs, LeaderboardScreenLayoutTests.cs,
LeaderboardStatusViewModelTests.cs, and this report. Added 12 headless cases:
three sizes with column/row containment and footer separation, three unsupported
sizes, two invalid row indices, loading, error, empty results, and preservation
of server order/ranks, maximum integer scores and UTC conversion. All 16 existing
leaderboard controller cases passed before editing. Restore succeeded; build
finished with zero warnings/errors; full suite passed 551/551.

Actual Raylib fixture renders were inspected for ten long names and maximum
scores, 640x480 layout, loading, empty results and errors. Limitations: no native
two-client walkthrough; screenshots use fixture DTOs. Windows smaller than
640x480 show an enlargement hint; broader scaling is UI-19. Mouse controls remain
UI-17. No backend, network client, protocol, SQLite or package changes. This was
the only available selected slot today; no missed slots were compensated.

## UI-17 — Mouse controls for Top-Scores

Completed on 2026-12-16. Added `LeaderboardControls`, reusing `UiButton` and the
existing hit-test geometry for Refresh and Back to lobby. Program routes mouse
clicks and R/Escape/Backspace through one action selection and the existing
leaderboard request. Back has priority when inputs coincide and remains usable
while a request is pending. Refresh is disabled during loading, an active send,
or disconnection; loading replaces its label. Help consumes both opening and
closing frames so clicks cannot reach the leaderboard underneath. Error hints
no longer suggest retry when the refresh control is unavailable.

Changed files: Program.cs, LeaderboardRenderer.cs, LeaderboardControls.cs,
LeaderboardScreenLayout.cs, LeaderboardStatusViewModel.cs,
LeaderboardControlsTests.cs, LeaderboardScreenLayoutTests.cs and this report.
The table reserves room for controls down to 640x480 (24-pixel rows there);
800x600 retains its existing row size. The footer describes mouse/back/help.
Added 13 headless cases covering layout separation at three sizes, hover and
outside clicks, pending/disconnected controls, back priority, help blocking,
mouse/keyboard requests through the real controller with a fake sender,
duplicate request suppression, response re-enabling, retry after errors and
unavailable retry hints. All 37 baseline related tests passed before editing.
Restore succeeded; build had zero warnings/errors; final full suite passed
564/564 twice before publication.

Raylib fixture images were checked for refresh/back hover, disabled loading and
disconnected controls, and a full ten-row 640x480 table. Limitations: no native
mouse/keyboard or two-client walkthrough; input behavior is covered headlessly
and Program routing reviewed. Sub-640x480 behavior remains for UI-19. No network
client, protocol, server, game-logic, SQLite or package changes. Next stage is
UI-18 in today's remaining selected slot, 17:10 Moscow.

## UI-18 — Connection error guidance

Completed on 2026-12-16. Added `ConnectionNoticeViewModel` to translate existing
network states and known client error messages into a short title, explanation
and recovery hint. The lobby now shows a bordered `ConnectionNoticeRenderer`
panel for connection failures/closure, replacing connection IDs and raw error
text in that area. Address and player name remain visible above it. Known cases
include connect timeout, handshake timeout, incompatible versions, rejection,
invalid responses, event queue overload and server closure. Unknown errors use
generic guidance; arbitrary rejection text is not copied into the panel.
A persistent line explains that reconnecting requires closing and restarting
the client. This change adds no retry action or network behavior.

Changed files: Program.cs, UiPalette.cs, ConnectionNoticeViewModel.cs,
ConnectionNoticeRenderer.cs (including headless ConnectionNoticeLayout),
ConnectionNoticeTests.cs and this report. Added 18 headless cases for known
messages, stale error suppression while connecting/connected, missing/unknown
errors, rejection text handling, disconnection guidance and panel geometry at
three widths. All 49 baseline network/lobby tests passed before editing.
Restore succeeded; build completed with zero warnings/errors; full suite passed
582/582. Raylib fixture renders were inspected for connect/handshake timeout,
version mismatch, rejection, server closure and generic failure at 800x600.

Limitations: no native two-client walkthrough was performed. Classification
uses the existing network client's message strings because no structured error
kind is exposed; unfamiliar messages get generic guidance. Socket failures do
not identify DNS/refusal separately. The panel appears in the lobby; help,
results and Top-Scores retain their screen priority. Width fitting uses the
existing ellipsis rule; broader scaling is UI-19. No network client, server,
shared protocol, game logic, SQLite or package changes. This is today's second
stage; UI-19 is reserved for the next selected day.

## UI-19 — Resizable UI canvas

Completed on 2026-12-19. Program now opens a resizable window with a 640x480
minimum and renders the existing 800x600 interface through `UiCanvas`. The
headless `UiViewport` centers and scales the canvas uniformly, leaving black
bars where the window aspect ratio differs. Every existing screen shares the
same transform; maze geometry and server coordinates are unchanged. Pointer
coordinates are transformed back before all button, room-row and wheel hit
tests, and points in the bars cannot interact. `UiText` uses the canvas width
while drawing so text fitting is independent of the physical window width.
The render target is reused and released before closing Raylib. Bilinear
filtering prevents thin text strokes disappearing when reducing the canvas.

Changed files: Program.cs, UiText.cs, new UiCanvas.cs, new UiViewport.cs,
new UiViewportTests.cs and this report. Added 17 headless cases for centered
aspect-preserving geometry, fractional sizes, button hit tests after scaling,
bar/boundary rejection, zero/invalid window dimensions and non-finite pointers.
Restore succeeded; build had zero warnings/errors; final full tests passed
599/599 twice. The installed default SDK is now 11.0.101; all projects still
target net10.0, with no package or project changes.

The external Raylib harness exercised the actual UiCanvas at 640x480,
1280x720 and 800x900 with help, scores, maze and result screens. Captures confirm
scaling and letterboxing. Limitations: no native interactive resize/mouse or
two-client walkthrough; input mapping is tested headlessly. UI is scaled as a
whole rather than reflowed; small windows reduce text size and large windows
magnify the fixed-resolution canvas. No fullscreen shortcut or DPI-specific
mode is introduced. Backend, protocol, SQLite and network client are unchanged.
Only the 17:10 slot remained when this delayed run started; no missed work was
compensated. UI-20 is next on a later selected day.

## UI-20 — Cross-component headless regressions

Completed on 2026-12-20. Added 12 headless regression cases that exercise
existing visual components together. Scaled room selection is checked at four
window sizes, including fractional scaling, with empty/short/scrolling lists,
row gaps, scrollbar bounds, list shrinkage and revealing a new selection.
Snapshot-to-character checks cover square, wide, tall and single-cell maps,
all directions plus an unknown direction, multiple animation phases, and the
local-player ring staying inside its source cell. Preparing visuals must not
mutate the source DTO; clearing prepared arrays must not corrupt either the
snapshot or a subsequent preparation. Nonempty/count assertions ensure these
checks cannot pass just because preparation silently dropped the entities.

Changed files: new ScaledRoomListRegressionTests.cs, new
VisualPipelineRegressionTests.cs and this report. Restore succeeded; build had
zero warnings/errors; final full suite passed 611/611 twice before publication.
This stage changes tests and documentation only, with no production code,
backend, network client, protocol, SQLite or package changes.

Limitations: these tests exercise geometry and model composition without a
Raylib window; they do not prove native input routing, pixel appearance or
two-client gameplay. Real application screenshots remain for UI-21. Today's
first selected slot (15:10) was delayed until 15:45; the remaining selected
slot is 17:10 Moscow. Progress: 20/25 stages after publication.

## UI-21 — Illustrated player guide

Added a Russian walkthrough in [user-guide.md](user-guide.md) and linked it
from the README. Four screenshots in `docs/images/user-guide` show two live
Windows clients connected to a local server on port 5057. GuideOne created a
room and GuideTwo refreshed the list and joined by mouse. The match showed
GuideTwo as P1, so the guide explains how to identify yourself by the ring
and YOU label. The captures cover the lobby through the start of play.
Results and ranking instructions were checked against the client source.
This documentation change adds no runtime code or unit tests.

## UI-22 — UI review and leaderboard name boundaries

Reviewed lobby selection, match navigation, HUD and leaderboard formatting.
The leaderboard cut names at a raw UTF-16 offset before measuring the column.
It now uses the shared text fitting routine for the 24-unit limit so a cut
cannot split a surrogate pair, a combining accent or a joined emoji. Four
headless cases cover the boundary and unchanged source names. The built-in
font still determines which glyphs appear. Follow-up findings include a
keyboard-only result action, hidden room selection after scrolling and a
missing indication when a player drops out of play.

## UI-23 — Return to the lobby by mouse

The result screen now uses a centered Return to lobby button for every
outcome. A click and Enter use the same local return action, after help input
has been handled. Panel tests check the full button height and three new
scaled-window tests check the target and surrounding inactive space.

## UI-24 — Keep the selected room identifiable while scrolling

The room list header shows the selected room code and direction whenever
the wheel moves that row out of view. The range keeps its own space. Joining
still uses the existing selection. Two headless cases check scrolling in
both directions, missing selections and restoring the selected row.

## UI-25 — Show elimination while the match continues

The HUD marks an eliminated player with an orange OUT label alongside
the lives count. The local marker, score and opponent panel stay visible.
Six headless cases cover the server flag, zero lives, active players,
unknown values, missing opponents and reversed player order.

Restore and build succeeded with zero warnings and errors at each of the
last five stages. The full suite passed with 611, 615, 618, 620 and 626
tests respectively. Checked all four guide images and the local links.
Separate Raylib renders using test data verified the OUT label at low time,
the room hint, a full table with long names, and the result button at
800×600 and 640×480. The new result click was checked headlessly. A live
two-client run through the final result was not repeated after UI-23.
