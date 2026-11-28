# UI polish progress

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
