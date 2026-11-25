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
