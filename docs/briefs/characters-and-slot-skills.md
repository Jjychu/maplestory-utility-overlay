# Feature Brief: Characters, slot-based skills and computed UI layout

_Agreed 2026-12-12 in a planning thread with the maintainer. Planning only; no code yet._

## Goal

Let a player with several characters keep a different set of watched skills for each, and make changing resolution or UI size cost (almost) no recalibration. Today each watched skill is a pixel box inside the calibration profile for one client size + UI size, so a second character or a new resolution means boxing every skill again.

## Approach

Three layers, each stored separately:

1. **Screen calibration** (per client size + UI size, shared by all characters): regions, icon size, the quickslot grid, the Fatal icon. Most of it can be computed instead of boxed (see "UI layout rules" below).
2. **Characters**: a named set that holds only the skill notifier's watched skills and their per-skill options (banner / sound / glow, glow style, colour, glow until used). Nothing else is per character: Fatal, Rebuff, alerts, widget layout and calibration stay global.
3. **Global settings**: unchanged.

**Skills are stored by quickslot slot, not by pixels.** The quickslot bar is a grid of 2 rows by N columns (the player chooses N in game) aligned left or right (there is no middle option). Calibration knows the grid for the current resolution, and a skill is saved as "row r, column c, counted from the bar's start". A character's skills then work at every resolution with no re-boxing. Adding a skill means clicking its slot on a grid picker. The banner icon is taken from that slot while the skill is ready.

**Changing characters is manual.** The player picks the active character from a Characters submenu in the tray. Later, a player-chosen hotkey opens a small switcher in front of the game to swap characters or jump to that character's settings. The hotkey only listens for the key and never sends input to the game. Reading the character name to switch automatically is an optional idea for later, not the default.

**New character:** start empty, or copy another character's skills and options.

### UI layout rules (measured)

Measured on maintainer screenshots at 1024x768, 1280x720, 1920x1080, 1920x1200 and 2560x1440 (Default, Default with filter and Ideal where relevant; 1366x768 not yet), by template-matching the 720p quickslot bar at different scales (about 0.5% accuracy). H = client height, W = client width, s = UI scale.

- **Default** and **Default (filter applied)**: s = max(1, H / 768). The two are identical in size and position; the filter only smooths. Measured: 1.00 at 1024x768 and 1280x720, 1.40 at 1920x1080, 1.56 at 1920x1200, 1.87 at 2560x1440.
- **Ideal**: s = max(1, floor(H / 720)), whole-number scaling (crisp pixels). Measured: 1 at 1280x720 and 1920x1080, 2 at 2560x1440. At 1080p, Ideal is smaller than Default.
- **Quickslot bar, right-aligned:** its right edge is the client's right edge, its bottom about 8·s above the client's bottom.
- **Quickslot bar, left-aligned:** it starts just right of the HP/MP gauges. The gauges start at W/2 − 97·s, and the bar about 200·s to the right of that (≈ W/2 + 103·s). Same bottom as right-aligned. The gauges don't move with the quickslot alignment.
- **1280x720 is an exception:** its bottom HUD is shifted left (gauges at x ≈ 500, i.e. W/2 − 140; left-aligned bar at x ≈ 700), so its numbers are stored directly instead of computed.
- At 1024x768 a full 15-column right-aligned bar overlaps the HP/MP gauges.
- Cell size and spacing scale with s. The 1x values and exact edge offsets (padding to the first cell) are to be measured from the fixtures during implementation.

So the quickslot grid at any resolution follows from client size, UI size, alignment and bar length (columns). The UI size itself could be guessed by trying both scales against the frame, so the wizard may not need to ask for it.

## Scope

In:
- A Characters store (settings section keyed by character id) with the watched skills moved into it; a migration that turns today's skills into a first character.
- Slot-based skill identity and a grid picker on the Skill notifier page.
- Computed quickslot grid from client size + UI size + alignment + columns, with the 720p exception, and an overlay preview of the grid so the player confirms it lines up. The wizard (or a box drawn by the player) stays as the fallback for any size the rules don't cover.
- Tray Characters submenu; new character (empty or copy), rename, delete.

Later (not in this brief): the switcher hotkey, optional name-based switching, computing the buff bar and boss HP bar regions the same way.

Out: per-character Fatal, Rebuff, alerts or layout.

## Likely files

- `src/MapleOverlay.Core`: a character / active-character service on `IModuleContext` (only the skill notifier uses it).
- `src/MapleOverlay.Calibration`: a `UiLayout` (scale and anchor rules), the quickslot grid model, profile schema change for the grid (alignment, columns).
- `src/MapleOverlay.Features/SkillNotifier`: `WatchedSkill` keyed by slot, settings page grid picker, character-aware settings.
- `src/MapleOverlay.App`: tray Characters submenu, `DetectorFactory.CreateQuickslot` building cells from the grid, settings migration.
- `src/MapleOverlay.Vision/Quickslot`: unchanged detector, fed cells from the grid.
- Tests: layout rules checked against the maintainer's screenshots at every measured size and UI size, already committed as golden fixtures 16–28 under `tests/fixtures/screenshots/` (see its README).

## Acceptance criteria

- The computed quickslot cells line up (within 1 px) with the cells in every measured screenshot, for both alignments and a shorter bar.
- A player with two characters sees each character's own skills after switching from the tray, and alerts follow the active character only.
- Changing resolution or UI size keeps every character's watched skills, with no re-boxing.
- Existing players keep their current watched skills (migrated into one character).
- Character names stay on the player's PC: never in the repo, logs or bug reports.

## Open questions

- How the player tells the app the bar's alignment and column count: settings fields, or detecting it from the frame.
- Whether the banner icon is captured once per slot and resolution or grabbed live each time.
- What happens to a skill when the player shortens the bar so its slot no longer exists (keep it, show "slot missing").
