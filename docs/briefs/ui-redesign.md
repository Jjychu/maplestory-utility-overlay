# Feature brief: settings and UI redesign

Agreed 2026-12-12 in a screen-by-screen walkthrough with the maintainer.

## Goal

A UI other players can understand: one dark theme, a window that starts with what needs attention, no screen that shows every option at once, and fewer places that do the same thing.

## Approach

One dark theme (maple orange accent, no light option) shared by every window, menu and dialog. Collapsible cards for anything that isn't used every day. Module pages stay in `Features/`; anything the App must put on a module's page reaches it through a Core contract, so features still reference only Core.

## Scope

### Window
- Sidebar: character dropdown with a `⋯` menu (new, rename, delete), **Home**, **Features** (Skill notifier, Fatal tracker, each with an on/off switch), **App** (General). Default size about 820×600, opens on Home.
- The Sample module is removed from the app.
- A turned-off module's page stays editable and saves.
- There is no Alerts page.

### Home
- Rows: Game (found, size), Calibration, Quickslot bar ("Default ratio, right aligned"; "Set up again" opens the Skill notifier's bar section), Detection (switch). Amber marks anything that needs the player, with its button on the row.
- The calibration row is collapsible (arrow beside the status) and lists Buff bar, Buff favorites (optional, never a warning) and Fatal icon. With the Fatal tracker off it says "Not needed".
- Edit layout ("Edit" button; minimizes the window) and Quick menu ("Change key", opens General).

### Skill notifier
- Order: header with "+ Add skill", quickslot bar line, **For all skills** (Banner, Glow), **Skills**.
- Quickslot bar: collapsible, open when not set up. Ratio, alignment, columns, "Detect again", "Save"; the boxes show over the game while open; nothing is kept until Save. Replaces the separate bar setup window.
- Banner card (closed: "Top center, 4 s" + Test): preview, position + "Edit", time; "More options": stacking, repeat behaviour, the extra test buttons, reset.
- Glow card (closed: "Soft glow, 3 s, 60%" + Test): preview, default style, length, strength; "More options": fade-out when stopped early, "Glow until used" limit, reset.
- Skill row header: icon, name with rename pencil, "Row 1, column 3 · Change", Banner / Sound / Glow toggles, Test, arrow. Open: sound (Built-in or a file, play), volume, glow style, "Glow until used", colour, reset glow, remove.
- Colour: five preset circles, the three most recent wheel colours (shared by all skills and characters), and a colour wheel with brightness and hex.
- Add skill opens the slot picker; skills are named "Skill N".

### Slot picker
- Dark. Slots already watched are dimmed with a tick and can't be picked. "Retake pictures". Adding: pick several, "Add N skills". Changing: one click picks and closes.

### Sounds
- Each skill and the Fatal tracker has its own sound (built-in or a file) and volume. No global default or volume. The current global sound and volume are copied into each on upgrade.
- Fatal is still silent by default.

### Fatal tracker
- Live preview of the icon with the existing pixel digits (unchanged), Show (with "Only during boss fights (coming later)" greyed out; a saved choice of it becomes "Always on"), digit size, "Edit" button, amber calibration line only when something is missing.
- Sound card: sound, volume, "Play at" chips ("At 0", "5 s before", "+ Add"); none = silent.
- The default widget spot is centred just above the player's HP bar (new installs and "Reset positions" only).

### General
- Overlay switch; Quick menu card (first: "Close after choosing a character", on by default; hotkey with Reset / Turn off; "At startup" dropdown; "Restart as admin now"); Calibration prompt card; Updates with "Check now"; Troubleshooting (closed): debug view, "Save debug screenshot", "Open settings folder".
- Calibration prompt card: switch; suggestion "Don't ask at 1366×768" (character select and the cash shop use it; hidden once silenced or calibrated, never applied on its own); calibrated sizes with × (confirm, deletes); silenced sizes with × and "+ Add".

### Tray
- "Open MapleOverlay" (bold; also a single left click), status line (opens Home), Characters (switch only), Detection, Edit layout, Quit.

### Quick menu
- Dark. Amber "Calibrate (needed)" row only when needed; characters; **Toggle**: Detection first, Skill notifier, Fatal tracker (switches); **Open**: Edit layout (an action, not a switch), Skills of *name*, Open MapleOverlay, "Save debug screenshot" (only while the debug view is on). No bar setup entry.
- With "Close after choosing a character" off, picking a character keeps the menu open. Toggle rows still close it.

### Calibration wizard
- Wide layout: checklist along the top, screenshot at full width, step controls below. Magnifier floats in a corner of the screenshot and moves away from the mouse.
- Clicking a checklist item redoes just that one. Opening from a warning starts at the first missing item.
- Screenshot taken automatically when the game is found; "Retake", "Load PNG".
- One-line instruction, long advice under "Tips". "Fine-tune" (closed): edge for arrow keys, size, keep square.
- No icon-size step: the Fatal box sets the icon size. No "Draw freely", no "icon from another part of the screen". The box starts at the size expected for the client and UI size if the test screenshots bear the estimate out.
- Magnifier stays on the mouse, also while nudging. Arrow keys always nudge the box (except while typing in the size fields). Right or middle drag pans the screenshot.

### Popups
- One dark style, buttons that name the action. Calibrate ("Not now" / "Calibrate"), update ("Later" / "Download"), new character (name + start empty or copy a chosen character), delete ("Cancel" / "Delete"), administrator ("Start normally" / "As administrator"). No "running without administrator rights" notice.

### Overlay and edit layout
- Fatal icon, banner and glow look as before. Edit bar: dark, "Reset positions", "Cancel", "Done". Finishing reopens the window if editing was started from it.

### Debug view
- Adds the watched quickslot cells with brightness and ready level; dark status panel with legend at the top left.
- "Save debug screenshot" writes two PNGs on the player's PC: the clean frame and a marked-up one. From the quick menu it uses the frame from when the hotkey was pressed. Nothing is uploaded.

## Likely files

`src/MapleOverlay.App/` (Settings, Tray, QuickMenu, Calibration, Quickslots, Alerts, Overlay, Debug, Characters), `src/MapleOverlay.Features/` (Fatal, SkillNotifier), `src/MapleOverlay.Core/` (sound options, page sections), `src/MapleOverlay.Calibration/Wizard/`.

## Acceptance criteria

- Each screen matches the list above.
- Settings, skills, calibration profiles and layout saved by the previous version load unchanged.
- Features still reference only Core (architecture test).
- The app still only reads the screen; no input is sent to the game.

## Open questions

- Settled: an icon is as big as a quickslot cell (32 px × UI scale), which the layout fixtures already verify, so the box starts at that size.

## Changes after the first build (2026-12-12)

- Every skill keeps its own glow style, length, strength, fade and "until used" limit ("More options" on its card), copied from the settings at the top when the skill is added. There is no "Same as all skills" choice.
- "Don't ask at" sizes are picked from a list of the game's resolutions.
- The banner time is 0.1–5 s in steps of 0.1. On a skill card the rename pencil sits above "Change", which is in line with the slot text.
- Each glow setting at the top has an "Apply to all" button.
- Home's Game row also shows the ratio. The UI size is remembered per resolution. The wizard calls the Fatal icon just "Fatal".
- Quick menu toggles leave the menu open. A ratio switch at the same resolution is detected, and the calibration question names the ratio.
- The calibration window stays over the game; recording shows only a small bar with Stop.
