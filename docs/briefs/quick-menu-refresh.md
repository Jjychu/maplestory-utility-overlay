# Quick menu refresh

Agreed 2026-12-18 in a design thread with the maintainer. Built (unit-tested; rendered on Dark, Light and Warm; checked in the running game by the maintainer). Boss Bind turned out to be in the toggle list already (the list is built from the registered modules, in registration order, so it follows Summons with its switch and gear); the build only added a test for it.

- **Goal:** make the quick menu easier to read and act on at a glance, and add the missing Boss Bind toggle, keeping today's two-column design (the maintainer looked at other layouts and chose to stay with it).
- **Approach:**
  - **Status line:** a header line at the top with the active character, its active skill and summon presets, and the detection state ("Watching" or not). It updates when they change.
  - **Footer:** unchanged: it keeps every key hint, in its present wording. Only the D hint changes if its row moves.
  - **Right column:** the gear shows on every feature row (S stays its shortcut); a stronger divider between Toggle and Open; "Edit layout" and "Open MapleOverlay" become two side-by-side buttons; "Detect character (D)" moves to the end of this column so the characters stand alone on the left; **Boss Bind** joins the toggle list after Summons, with its switch and gear.
  - **Characters:** the list uses the whole left side, from under the status line to the footer, so it shows as many rows as fit and scrolls only when they really don't (the "n more" counts show only then); it opens with the active character in view. 1-9 keep picking by position, as today.
  - **Toggle list:** one list for now. From about seven toggles a two-column grid of compact cells (name and switch; the gear on the highlighted cell; ← → moving between cells and out to the characters at the left edge) is the planned answer; it is not built now.
  - **Checked, no change:** the preset flyout opens 4 px left of the menu, at most 220 px wide, and the menu is centred on the game window, so the flyout stays inside the game at every supported size (clipped only below about 950 px of game width, which is not a supported size).
- **Scope:**
  - In: the changes above, with tests, spec and decisions updates.
  - Out: the toggle grid, other layouts (side dock, bottom bar, tiles, two levels), resizing the menu with the game, remembering its position, a flyout fallback for very small windows.
  - Unchanged: theme colours (Light stays a soft grey, never lighter than mid-grey), the hotkey, closing rules, held arrows, pointer handling, the preset flyout. The menu stays screen-reading only and sends no input to the game.
- **Likely files:** `src/MapleOverlay.App/QuickMenu/QuickMenuWindow.cs`, `QuickMenu.cs` (entries and their order), the matching tests, `docs/spec.md` (Quick menu), `docs/decisions.md`.
- **Acceptance criteria:**
  - The header shows the active character, its presets and the detection state, and changes when they do.
  - Boss Bind is in the toggle list with a switch and a gear; the switch turns it on and off, and the gear and S open its page.
  - The gear shows on every feature row; a divider separates Toggle from Open.
  - "Edit layout" and "Open MapleOverlay" sit side by side; D still detects the character from its new row.
  - With more characters than fit, the list fills the left side, the active character is in view on opening, and the counts match what is hidden; with few characters nothing scrolls and no count shows.
  - Arrows, 1-9, S, D, Esc, the hotkey, the held-arrow repeat and the flyout behave as before.
  - It looks right on Dark, Light and Warm.
- **Open questions:** none; the status line stays at the top, 1-9 stay by position, and the footer stays whole.
