# Quick menu: feature grid and damage line

Agreed 2026-12-30 in a design thread with the maintainer, from drawings of two layouts beside today's menu. Not built. It follows [quick-menu-refresh.md](quick-menu-refresh.md), which planned a two-column grid from about seven toggles; Damage Graph makes seven.

- **Goal:** keep the quick menu short and easy to scan now that it has seven toggles, and show in it whether a fight's damage is being recorded.
- **Approach:**
  - **Header:** the active character's name, its skill and summon presets in muted text, and at the right "Watching" / "Not watching" with the **Detection** switch. Detection leaves the feature list, because it controls all of them. It replaces the status line.
  - **Characters (left):** as today: 1-9, "Active", the scrolling list and its counts, and the presets flyout to the left of the menu.
  - **Features (right):** a grid of two columns, filled row by row in the player's own order (the sidebar's). Each cell has the name, the gear and the switch.
  - **Damage line:** under the grid, only while Damage Graph is on. It has no button for now. It says one of:

    | When | Text |
    |---|---|
    | A fight or run is being recorded | A red dot, "Recording", the time so far and "boss at 61.4%" (left out if there is no boss or its HP isn't read) |
    | In a boss fight, Battle Analysis isn't being read | "Open Battle Analysis to record damage", in the warning colour |
    | Otherwise | "Last fight", its length and damage; "No fight saved yet" before the first one |

  - **Buttons:** under a divider, two by two: "Edit layout", "Open MapleOverlay", "Detect character (D)", "Calibrate". "Save debug screenshot" (only with the debug view on) takes a fifth place.
  - **Calibration needed:** the Calibrate button stays where it is and becomes "Calibrate (needed)", with its text and outline in the warning colour. The row at the top of the column goes away, so nothing moves.
  - **Footer:** short key hints on one line in place of the paragraph: arrows move, Enter picks, 1-9 character, ← on a character for its presets, S settings, Esc closes.
  - **Light theme:** "Active" is nearly black and bold; today's brown on grey is hard to read. "Calibrate (needed)" and the Battle Analysis reminder are dark brown there, as yellow can't be read on that grey. "Active" is bold on every theme and stays the highlight colour on Dark and Warm.
  - **Size:** about 620 px wide (500 today), not counting the flyout.
- **Scope:**
  - In: the changes above, a way for the menu to get the damage line's text without the App knowing the recorder's insides, tests, spec and decisions updates.
  - Out: "View graph" on the damage line (added with the graph window, step 2 of [damage-graph.md](damage-graph.md)), a button for the fights folder, changing presets on the feature rows, starting or resetting Battle Analysis (that would be input to the game).
  - Unchanged: the hotkey, closing rules, held arrows, pointer handling, preset switching, S and the gear.
- **Likely files:** `src/MapleOverlay.App/QuickMenu/QuickMenu.cs` (entries, header, damage line), `QuickMenuWindow.cs` (layout, arrow keys, Light colours), `src/MapleOverlay.App/App.xaml.cs` (wiring), `src/MapleOverlay.Core/` (a small contract for a feature's status line), `src/MapleOverlay.Features/DamageGraph/` (`FightRecorder`, `DamageGraphModule`: what is being recorded now), the matching tests, `docs/spec.md`, `docs/decisions.md`.
- **Acceptance criteria:**
  - Every registered feature is in the grid once, in the player's order; Detection is only in the header. An odd number of features leaves the last cell empty.
  - Everything can be reached and used with the keyboard alone, the header's switch included: ← → move between cells and, from the left cells, to the characters; ↑ ↓ move within a grid column and on to the buttons. S on Detection still opens its page.
  - The damage line is there only while Damage Graph is on, and shows or goes as it is switched in the menu.
  - While the menu is open, the time and boss HP on the line move on without redrawing the menu, moving the selection or flickering.
  - The Battle Analysis reminder shows only in a boss fight, not for a short gap such as a cutscene.
  - "Calibrate (needed)" appears in the button's own place, and nothing else moves.
  - 1-9, S, D, Esc, the hotkey, held arrows and the flyout work as before.
  - It looks right on Dark, Light and Warm, and with more characters than fit.
- **Open questions** (settle when building; none changes the layout):
  - How long must Battle Analysis go unread in a boss fight before the reminder shows? Suggested: 10 s.
  - The app can't tell a closed panel from a covered one, or from a game size whose numbers it can't read (only whole UI scales are). Should the line say something else at such a size, where opening the panel doesn't help?
  - What should the line say while Detection is off, when nothing can be recorded? Suggested: "Not recording: detection is off".
  - Do the menu and its flyout still fit inside a 1280 px wide game window? By the numbers they do (620 px centred leaves 330 px at each side, and the flyout is at most 220 px); to be checked in game.
