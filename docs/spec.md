# MapleStory Utility Overlay — Spec

_Last updated: 2026-12-13 (summon timers agreed; transition guard and automatic switching dropped). Written from an interview with the maintainer; the repo had no code yet. Items marked *(inferred)* are assumptions and need confirming._

## Purpose

A Windows desktop overlay that sits on top of the MapleStory (GMS, PC) window and gives players better, more visible information during fights than the game itself provides. It is a collection of small utilities, built so new utilities can be added easily later. It is meant for other players to install, not just personal use, and is also a portfolio/resume project.

## Core features

The overlay is a host for independent **feature modules**. Initial modules, in priority order:

1. **Fatal tracker**
   - Watches the buff regions (main buff bar and, if used, the buff favorites panel) for the Fatal (special node) buff icon, shown as a "DAM" hourglass icon.
   - When the buff appears, shows a Fatal icon on the overlay with a countdown to the next trigger. The game's Fatal icon has no countdown digits (it darkens from the bottom up while active), so the 30 s timer starts when the icon first appears.
   - Fatal triggers every **30 seconds, measured from the start of the previous trigger**.
   - The widget shows the player's own calibrated Fatal icon (never shipped game art; a drawn placeholder if there is none), darkening from the bottom up over the 30 s like the game's own icon, with the whole-second countdown on top as small slightly smoothed pixel digits (golden with a dark outline). The icon is the template exactly as calibrated (cropped at the calibrated icon size, no automatic trimming) with its rounded corners made transparent for display only.
   - Turned on and off with its switch in the window's sidebar or the quick menu. Its settings page has its preview, display options and sound.
   - If detection stops (game closed or minimized, detection off), the running countdown finishes and no new one starts until the icon is seen again.
   - Sound alerts with its own file and volume, with an on/off switch that keeps the chosen times: optionally at 0, and any number of extra alerts N whole seconds (1-29) before 0, each at most once per 30 s cycle. Off until the player turns it on (turning it on with no time chosen adds "at 0"; the last time can't be removed).
   - Widget size is not a Fatal setting: the player resizes it in edit-layout mode (see Overlay).
   - Setting "When to show the Fatal icon": always on (default; before the first trigger and after the countdown runs out it shows the dark icon without digits), only during boss fights, or hide when Fatal stops triggering.
2. **Better skill notifier**
   - Players pick skills from their quickslots to watch, by slot on the bar, so the choice holds at every resolution.
   - Detects "off cooldown" from the quickslot icon: when a skill comes off cooldown the icon briefly flashes bright white, then returns to its normal color. The game also has an optional setting that makes icons flash during the last 5 s of a cooldown; that flash is dimmer and must not be mistaken for the ready flash.
   - Two alert styles, each usable on its own or together:
     - a banner styled like the in-game notifier, placed somewhere more visible, with a sound: a wide dark semi-transparent rounded panel with a thin lighter border, the skill's icon (the player's own calibrated template) in a small rounded frame on the left and "Available" in large bold white text; a skill ready again replaces its own banner, and the size follows the game window's height. Banners fade in and fade out (panel, icon and text together) when their time is up or they are replaced, and the others slide into place. The banner's spot is a preset placement on the Skill notifier page or wherever the player drags it in edit-layout mode (a placeholder banner shows there while editing), and its size can be changed there with the corner grip (kept when the placement changes). How banners for different skills combine is one choice on the Skill notifier page: stacked one under the other a small gap apart (default), a slight overlap (each newer banner a little further along, over the one before), or on top (each new banner takes the spot and the one before fades away). When the same skill is ready again while its banner still shows (another global choice, so a fast reset is visible as a separate trigger): a sideways overlap (default; a new copy drawn over the earlier one, a little further sideways toward the side that stays on screen, at most 3 copies), a counter (one banner with "2x", "3x", ... beside it, on its left unless there's no room; restarts once the banner has gone) or replace; each repeat restarts the banner's time;
     - a colored glow around the skill's quickslot cell, like the Kanna skip effect (per skill it can be limited to cooldown skips: a ready flash without the cell having gone dark). The cell glow is not a full-screen flash; a skill can also flash the screen's edges (next item). The glow color is configurable, and the glow needs the cell's box in client-area pixels (from calibration).
     - a screen glow flash, like the game's own skip effects: a colour in from all four edges of the game window, in at once and faded out (default 1 s, 0.2-10 s), the middle left clear. Its own section of the skill's settings, beside Glow and working with or without it, off by default, with its own colour, strength, length and "shows when": only on cooldown skips (default) or every time the skill is ready. It can be limited to the burst, the mini burst or either ("only during"). Each of the two is told, per character, by a buff icon boxed in the calibration, and lasts while the buff shows (default) or a set time from when it is first seen (burst 30 s, mini burst 20 s, 5-120 s). A newer flash replaces the one showing; it stops when detection pauses or the game loses focus.
   - **Built:** the "Skill notifier" settings page lists the watched skills: a name, the slot ("+ Add skill" and "Change slot" open the quickslot grid with a picture of each cell, where several can be added at once; the picked picture is saved as the skill's icon), an on/off switch for the whole skill (off keeps its settings), banner / sound / glow each on or off, its own sound, the glow colour and a Test button. The quickslot bar setup on that page guesses the bar's alignment, column count and UI size from a screenshot, draws the grid over the game and saves it once the player accepts or corrects it. A skill in a column the bar no longer has is kept, shown as "slot missing" and not alerted. Skills boxed during calibration (before slots) keep using their box until the bar is set up at a calibrated size, then take the slot under it. The banner shows the skill's captured icon and "Available" (text only without an icon). The glow has six styles, chosen per skill (default: the style chosen for all skills, itself "Soft glow" by default): "Soft glow" (a steady ring with a soft halo), "Radiate (steady border + pulses)" (the cell flashes white and tints, then a bright border with halos pulsing outward, kept within about 0.3 of the cell size past its edge, like the game's own effect), "Radiate (pulses only, from the centre)" (no steady border: a new pulse every 0.45 s, each starting bright at the centre of the cell and spreading out to the same tight margin, fading as it gets there, for the whole glow length), "Radiate (square pulses, from the centre)" (the same pulses, timing and reach, but square with barely rounded corners, following the cell's box, so they cover the whole icon including its corners), "Orbit (one spot)" (a bright spot circling the cell's border about once a second over a faint ring) and "Orbit (two spots)" (two such spots on opposite sides of the border, going round together). When the player uses a ready skill (its cell goes markedly darker, the cooldown overlay, for two captured frames) its glow stops almost at once (the "Fade time when used" setting, 50 ms by default, up to 1000 ms); the banner and sound are unaffected. A use is seen from the moment of the ready flash, also while the flash is still fading (the cell's level at rest comes from its calibrated box). Per skill, "Stops: When you use it" (off by default) keeps the glow on until the skill is used instead of for the glow length; its "At most" limit (5-180 s, default 60; a longer saved one became 180) ends it if the use is missed. Every glow also stops when detection pauses (game minimized or closed, detection off, detectors rebuilt after a resize or recalibration), the calibration changes, the skill is removed or its glow switched off, and when the game loses focus to another program (MapleOverlay's own windows don't count; independent of the hide-overlay setting). A skill that becomes ready while the game is unfocused still alerts, but its glow gets the normal fixed length even when set to stop on use. The glow options are hidden while the skill's glow is off. Moving a skill to another quickslot means picking its slot again. Ready-flash thresholds default to the detector's; a manual override can be set in `quickslot-thresholds.json` in the calibration folder (see decisions.md).
   - **Burst and mini burst ready alerts** *(built; [briefs/burst-ready.md](briefs/burst-ready.md))*: two fixed entries per character, "Burst" and "Mini burst", off by default, with the four alert sections. Each watches one quickslot (the button that runs the whole sequence), picked on the grid (picking switches it on). They give no white flash: ready is a bright cell with no cooldown number and no dark strip; a white diagonal line means an unusable sequence, which never alerts until it is seen on cooldown again. They share a banner of their own. Mini burst is not alerted while the burst is ready or comes off cooldown within "Ignore mini within" (0-20 s, default 10), read from the burst's cooldown number. Their windows for "only during" can also be told by the entry's own button being used.
   - **Screen glow looks:** a pattern (Edges, Vignette, Orbit with 1 or 2 orbs, Rain over the whole screen), a motion (Steady, Pulse, Heartbeat, Double flash, Ramp up) and a "Fade" button (on: fades away at the end; off: gone at once), lasting a set time (0.2-10 s) or until the skill is used (using the skill ends either). Glows and the screen glow follow the game window when it moves.
3. **Rebuff reminder** *(lower priority)*
   - Only a few buffs need this: ones that don't last a whole boss fight. It only watches poppable buffs the player activates; passive procs such as Fatal are never rebuff targets.
   - A boss fight is in progress while the boss HP bar is on screen.
   - Detects when a watched buff disappears from the buff regions mid boss fight and prompts the player to rebuff.
   - Reads the remaining-time countdown shown on the buff icon; the player sets, per buff, how many seconds before it runs out the warning should fire.
   - **Covered quickslots and buffs** *(built, checked in game)*: while a large part of the quickslot bar is covered (a game window, cutscene or screen flash), no skill alerts and no skill counts as used. While a large part of a buff area is covered, a watched buff that vanished with the rest isn't reported gone, so uncovering it doesn't restart Fatal (or, once built, repeat a summon warning). Both give up after 30 s.
4. **Summon notifier** *(built and tried in game; formerly "Summon timers"; full design in [briefs/summon-timers.md](briefs/summon-timers.md))*
   - While mobbing, warns a player-chosen number of seconds before Janus, Erda Shower or a class summon the player added runs out, by reading the countdown number on the summon's icon in the buff bar or buff favorites (`1:56` or, with the game's all-seconds setting, `116`). No durations are entered. Warning times run from 30 s before the end to 30 s after it; the game stops showing the number after 5, so from there the time is counted on from the last number read.
   - Janus and Erda Shower are always listed, switched off; the player adds class summons (up to 10). Only summons that are on ask for their icon to be calibrated, and only those are searched for.
   - Per summon: on/off, a warning time (-30 to 30 s, default 10) and up to 3 more, optional repeating every 3-30 s until recast (at most 5 minutes after the end), a banner ("<name> ending in <n>s", after the end "<name> ended <n>s ago", with the calibrated icon), its own sound and volume, an optional glow (colour and style) on a picked quickslot, and Test.
   - The glow either starts at each warning and lasts until the summon is recast (optionally also ending after 1-60 s), or, for summons whose cooldown outlasts them, starts when the slot comes off cooldown (its ready flash) and lasts until the skill is used; 60 s at most either way.
   - The summon banner is separate from the skill banner and moved on its own in edit layout (beside the middle of the screen until then).
   - The page opens calibration at the summon icons, and each summon has "Recalibrate icon". The wizard asks for the icon while completely fresh, before a timer number shows on it.
   - Each warning time warns once per cast; times passed in one reading warn once together. The number going up is a recast, and so is a reading taken after the last cast must have ended.
   - All summon settings are per character. The icons are calibrated per resolution and ratio and shared by all characters (class summon icons are numbered from one shared counter).

## Window, tray and popups

*(Redesigned 2026-12-12; full agreed design in [briefs/ui-redesign.md](briefs/ui-redesign.md).)* One dark style throughout, with switches in place of checkboxes in calibration and the feature pages, and a click beside any slider's thumb moving it one step.

- **Window** (about 820×600): a sidebar with the character picker (and a ⋯ menu: new, rename, delete), **Home**, a Features group with **Skill notifier**, **Fatal tracker** and **Summon timers** (each with its on/off switch) and an App group with **General**. A turned-off feature's page stays editable. It opens on Home.
- **Home:** the game (found, size, and ratio where the two look different; elsewhere no screen shows or asks for one), calibration (what is missing, with a collapsible list saying "Ready", "Missing" or "Optional"; optional items never warn), the quickslot bar's settings, detection (switch), edit layout ("Edit", which gets the window out of the way) and the quick menu key. Whatever needs the player is amber, with its button on the same row.
- **Skill notifier page (the selected skill):** Banner, Sound, Glow and Screen border are listed on the left, each with a box that turns it on or off; the open one's settings are on the right, and stays open when another skill is picked.
- **Skill notifier page:** the preset box with a ⋯ menu (new, rename, clear, delete), a "Defaults" button (Banner, Glow and Screen glow cards, every option visible, the first and last stacked beside Glow; Glow and Screen glow each have "Undo", back to how it was when opened, beside "Reset") and "Undo all". The quickslot bar is drawn as a grid with "+ Add skill" and "Realign bar": watched slots show their saved picture (switched-off skills dimmed), and clicking one shows that skill's settings under the grid; an empty slot opens the slot pop-up. Until the bar is set up, its setup takes that place. A skill whose column is gone, or boxed before slots existed, is listed under the grid. The selected skill has rename, Test, Change slot and on/off, then its four alerts (below), "Undo this skill's changes" and "Remove". Banner has "Edit layout". Glow has style (with a preview), colour, "When" (Every time / Skips only), "Lasts" (Set time / Until used; using the skill ends the glow either way) with the one slider that applies (Length, or "At most" from 5 s to 3 minutes), strength, "Fade when used" and "Reset glow". Screen glow has "When", colour, length, strength and "Only during" burst or mini burst. A new skill starts with the Screen glow defaults (colour, "When", length, strength), saved for all characters; each has "All" to give it to every skill.
- **Glow defaults** hold the same settings in the same order (colour, "When" and "Lasts" included). A skill copies them when it is added; changing them later doesn't touch existing skills. Each setting has its own "All" (apply to all) for the active character's skills, and "Reset glow" on a skill copies them all again.
- **Summon notifier page:** the preset box with a ⋯ menu (new, rename, clear, delete) and "Undo all"; the summons in a list on the left, with "+ Add class summon" and, while an icon is missing, "Calibrate the icons"; the selected summon on the right: on/off, rename (class summons), Test, then When, Banner, Sound and Glow listed beside their settings as on a skill (Banner, Sound and Glow with on/off boxes; the open one stays open across summons), "Undo this summon's changes", "Recalibrate icon" and "Remove". Warning times are tags ("10 s before", "at 0", "5 s after"): clicking one opens its slider, "+ Time" adds, × removes, and the last one stays. Banner has "Edit layout" (the summon banner). Glow asks for a slot first; then "When" (Each warning / Off cooldown), for a warning's glow "Lasts" (Until recast / Set time; recasting ends it either way), style, colour and a preview.
- **Undo** goes back to how things were when the window was opened, for one item or for every item and preset (and the banner and glow defaults on the Skill notifier page). It doesn't cover a dragged banner spot or the bar setup, and never carries one character's settings into another.
- **No standard checkboxes** on these pages or on General: on/off choices are orange switches.
- **Keybind presets:** the Skill notifier and Summon timers each keep up to 8 named presets of their own (watched skills or summons, slots and options) per character, for players who switch keybind presets in game. A new preset starts as a copy of the current one; the player picks, renames, clears and deletes presets at the top of the page. Switching is manual.
- **Fatal page:** two cards side by side. **Icon:** a large preview, "Edit layout", when to show it as side-by-side buttons ("Always", "While active") and digit size (with "Reset" once changed). **Sound:** a switch; when on, the times as removable tags (click one to set it in 1 s steps; "+ Time" adds one), the file ("Choose file", and "Use built-in" for a chosen file), play and volume. "Undo all" puts the page back to how it was when the window was opened. A warning with "Calibrate" shows when the icon isn't calibrated.
- **Sound** has no shared setting: every skill, summon and the Fatal tracker keep their own file and volume (the old shared ones are copied to all of them once). Volume starts at 50% and goes up to 100%. The slider is curved: 50% plays at 15% of full amplitude and 100% at full. Volumes saved before the curve are moved onto it once: each sounds as before, except that one at 70% (the old default) or lower ends no higher than 50%.
- **General:** the appearance (the highlight colour of switches, selected buttons and the like: orange by default, a few presets or any colour from the wheel; applied at once to every MapleOverlay window and the tray icon, not to what is drawn for alerts on the game); the overlay option; the quick menu (close after choosing a character, on by default; toggles never close it; hotkey; what happens at startup; restart as administrator); the calibration prompt (switch, a suggestion not to ask at 1366×768, calibrated sizes that can be deleted, silenced sizes that can be added from a list of the game's resolutions and removed); updates with "Check now" (the check at start is on by default); and Troubleshooting (debug view, "Save debug screenshot", "Open settings folder").
- **Tray:** "Open MapleOverlay" (also a left click), a status line, Characters (switch), Detection, Edit layout, Quit.
- **Popups:** buttons name what they do (calibrate, update, new character, delete, administrator).
- **Debug view:** calibrated regions, detector matches, the watched quickslot cells with their brightness and ready level, and a status panel. "Save debug screenshot" writes the clean frame and a marked-up one to `Pictures\MapleOverlay`; nothing is uploaded.

## Running and problems

- Only one copy runs at a time: starting it again says it is already running.
- Errors and warnings go to `log.txt` in `%AppData%\MapleOverlay` (one older file is kept), for bug reports. Nothing is sent anywhere.
- An unexpected error is shown once, with where the log is; the app keeps running unless it was still starting.

## Calibration (resolution and UI scale)

- Must work at any resolution and UI scale.
- Instead of shipping fixed icon images, the app has a calibration step where the player draws boxes on a screenshot of their game: the buff bar region, the buff favorites region (optional, only if the player uses buff favorites), the quickslot region, the boss HP bar region *(inferred)*, and one box per buff icon to watch, which also sets the icon size (it starts at the size expected for the client and UI size). Templates are captured from the player's own screen, so they match the player's scale.
- **Buff favorites:** the game lets players pin chosen buffs to a movable "buff favorites" panel, and a pinned buff may show there instead of the main buff bar. Buff detection therefore searches both the buff bar and the favorites region, and a buff counts as present if it is found in either.
- **UI size options:** the game offers three: "Default ratio", "Default ratio (with filter applied)" and "Ideal ratio". The app offers two, `default` (both Default ratio options, which share a size and position) and `ideal`; settings and profiles saved as `default-filtered` count as `default`. At 720p all three render the same size.
- Recalibration is needed when the player changes resolution or UI scale (not for watched skills, whose slots are computed); a changed quickslot bar is set up again on the Skill notifier page.
- **Planned (agreed 2026-12-12):** the UI layout follows fixed rules from client size and UI size (Default/filter: scale max(1, H/768); Ideal: max(1, floor(H/720)); quickslot bar anchored right or left, 1280x720 stored separately), so the quickslot grid is computed rather than boxed, and watched skills are stored by slot. The computation is built (`UiLayout`: 1x cells of 32 px on a 35 px pitch, ending 13·s above the bottom; right-aligned they end 3·s from the right edge, left-aligned they start at W/2 + 112·s, or on a 1280x720 canvas + 69 at 1280x720 and + 70·s enlarged) and used for the skill notifier's cells; a box the player draws around the whole bar in the wizard overrides it for that size. See [briefs/characters-and-slot-skills.md](briefs/characters-and-slot-skills.md).

## Quick menu *(built; agreed 2026-12-12)*

- A player-chosen hotkey (default Ctrl + `/`) opens a menu centred over the game, in two columns: characters on the left, everything else on the right. It can switch character, toggle detection and the features, start edit layout, calibrate or open MapleOverlay, save a debug screenshot (while the debug view is on) and, when something needs calibrating, show calibrate in amber at the top of the right column instead.
- The character list is never taller than the right column: with more characters it scrolls, with a count of the hidden ones above and below, so the other controls stay where they are.
- Pick with the mouse (the wheel scrolls the characters), or move with ↑ ↓ within a column and ← → between them and press Enter (it starts on the active character). A held arrow moves once, then after 160 ms every 50 ms until released; an arrow already held when the menu opened moves nothing until pressed again. 1–9 pick a character directly. S on a feature's switch closes the menu and opens that feature's settings page. Picking a character closes it unless that option is off. Esc or the hotkey closes it. It takes keyboard focus while open and gives it back to the game.
- The key is held (`RegisterHotKey`) only while the game is the foreground window, so it works normally elsewhere. The app only listens; it never sends input. With the game in front, a program without administrator rights only got Ctrl + `/` in testing; run as administrator, unbound plain keys (F6, F7, F9, F11, Pause) arrived too.
- Change or turn off the key on the General page.
- **Administrator rights are optional and off by default.** The same page chooses what happens at start (normally, ask each time, or always as administrator) and has "Restart as admin now"; Windows is asked to elevate; the text says it is for the hotkey, because the game blocks most keys without it. If declined, the app runs normally.

## Characters *(built; agreed 2026-12-12)*

- A character holds only the skill notifier's watched skills and their per-skill options and the summon timers' settings; everything else is shared. The player switches characters manually (the window, the tray or the quick menu). A new character starts empty or as a copy of any character. Character names stay on the player's PC. The window's ⋯ menu creates, renames and deletes (the last one can't be deleted); skills saved before characters became "Character 1".
- **Wizard:** opened from Home, the quick menu or the calibration question. A top bar has the in-game UI size (side-by-side "Default" / "Ideal", preselected per resolution), "Retake" and a ⋯ menu ("Load PNG", "Undo all"); the screenshot is on the left, with zoom controls floating on it; a panel on the right lists the areas and icons, each "Ready", "Missing", "Optional", "Skipped" or "Saved" (cleared but not redrawn), then "Review and save", and below it the current step with Back / Next, "Clear box" and "Undo this box". It takes the screenshot by itself when the game is found, then one box per region and per icon required by the enabled modules, and saves the profile for that client size + UI size ("Save" on the review screen). A calibration can be saved in parts: missing boxes don't block "Save" (a wrong one does), the review screen and the message after saving list what is still to do, features that need those stay off, and nothing saved before is lost (a cleared box that isn't redrawn keeps its saved version). A saved profile's boxes are filled in and kept unless redrawn; it starts at the first thing missing, and clicking an item in the list redoes just that one. Both "Undo" buttons go back to the saved profile (or to no box). The UI size can't be switched while there are new boxes. One line of instruction, with "Tips" and "Fine-tune" (which edge the arrow keys move, size, keep square) closed. A magnifier floats in a corner, smaller in a small window, follows the mouse and moves out of its way; arrow keys nudge the box; right or middle drag pans. At 1280x720 the three UI sizes share one profile. Icons must be boxed from a fresh, undarkened icon. The window stays over the game, and while recording shrinks to a small bar with Stop, with the game brought forward. "Record" (on icon steps, for icons too brief to screenshot) captures up to 60 frames a second of only the areas that icon is searched in, and keeps the last 10 seconds, less if the areas are so big that they pass 512 MB.
- **Calibration prompt:** the question names the resolution and ratio. A ratio switched at the same resolution is noticed from the quickslot bar (it takes about ten seconds, with the bar set up and detection running) and asks if that ratio has no calibration, on every switch to it. Deleting the calibration in use asks too. The question appears in front of the game and has a "Don't ask again for this resolution" box, unticked by default. The game changes resolution on the character select screen and in the cash shop; those are real resolutions a player may play at, so every uncalibrated size asks until the player ticks the box or adds it on the General page, which also suggests 1366×768. Silencing covers that client size only (saved in the settings file). The General page can turn the prompt off entirely. Home and the tray still show that calibration is needed.

## Out of scope

- Pressing keys, macros, or any automated input to the game.
- Reading or writing game memory, injecting into the game process, or intercepting network traffic. The overlay only reads the screen.
- Platforms other than Windows; versions other than GMS on PC (no MapleStory M, KMS, private servers).

## Tech stack

**Chosen and confirmed 2026-12-10.**

- C# on .NET 8, WPF for the overlay UI.
- Screen capture: Windows Graphics Capture API, client area only, at a configurable rate (default 15 fps).
- Image matching: pure managed C# template matching (grayscale normalized cross-correlation) for buff icons, no OpenCV (decided 2026-12-11 for the buff bar detector; see decisions.md).
- Distribution: GitHub Releases; packaging format and code signing not decided yet (see Open questions in decisions.md).
- Updates: on launch the app checks GitHub Releases for a newer version and prompts the player to update; it never updates silently.

## Architecture *(inferred)*

```
Capture  ──frames──▶  Detectors  ──events──▶  Feature modules  ──▶  Overlay UI
(game window)        (buff bar,               (Fatal, Skill          (transparent,
                      quickslots)              notifier, Rebuff)      click-through,
                                                                       always on top)
```

- **Capture service:** finds the MapleStory window (handling restart, minimize, move and resize) and grabs frames of its client area at a configurable rate on a background thread. A folder of PNG screenshots can stand in for the game in tests and offline work.
- **Detectors:** shared, reusable readers for screen regions (buff bar, quickslots, in-game notifier). They turn pixels into events like "buff X appeared/disappeared", "buff X has N seconds left" or "skill Y ready". For an icon with a countdown, the buff bar detector matches it without the number's area and reads the number (`1:56`, `35` or all seconds), ignoring the small corner number.
- **Feature modules:** each feature implements a common interface (enable/disable, settings, handle events, render its widget). Adding a feature means adding a module, not changing the core.
- **Overlay window:** a transparent, always-on-top, click-through WPF window aligned to the game window, which hosts each module's widgets.
- **Live pipeline (T9):** the App follows the game window with the capture tracker, captures only while detection is on, the game is visible and a calibration exists, builds the buff bar detector from the saved profile, and sends its events through the event bus to the modules. Detection can be stopped and started from the tray, Home and the quick menu; the debug view (calibrated regions and detector hits drawn over the game) is under General > Troubleshooting.
- **Settings:** per-user config file with enabled modules, watched skills/buffs, alert style, sound, and widget positions.

### Solution layout

Agreed 2026-12-10; full detail in [briefs/solution-structure.md](briefs/solution-structure.md).
Build order and task breakdown: [roadmap.md](roadmap.md).

```
src/
  MapleOverlay.App/          WPF exe: overlay window, tray, settings shell, registers modules
  MapleOverlay.Core/         contracts: IFeatureModule, IModuleContext, events, shared services
  MapleOverlay.Capture/      screen capture
  MapleOverlay.Vision/       shared detectors (buff bar, quickslots, boss HP bar, timer digits)
  MapleOverlay.Calibration/  calibration wizard + profiles
  MapleOverlay.Features/     one project, references only Core; one folder per feature
    Fatal/  SkillNotifier/  Summons/  Rebuff/
tests/
  MapleOverlay.<Project>.Tests/  one per src project
  MapleOverlay.TestSupport/      shared fakes (clock, UI dispatcher) and architecture rules
  fixtures/screenshots/          golden screenshots
tools/
  MapleOverlay.DevProfileTool/   dev-only: builds calibration profiles from a screenshot (never shipped)
dev/
  calibration-profiles/          dev-only hand-written calibration profiles (never shipped)
```

- Features reference only Core and never each other; an architecture test enforces this.
- Modules are compiled in and registered in the App; no runtime plugin DLL loading. Published as a single-file .exe.
- Each module declares the regions and icons it needs, and the calibration wizard builds its steps from the enabled modules.
- Capture and detection run on a background thread; Core delivers module events on the UI thread.
- Adding a feature = a new folder under `Features/` implementing `IFeatureModule` + one registration line.

## Data model *(inferred)*

- `AppSettings`: global options plus a settings block per module.
- `FeatureModule`: id, name, enabled, settings, widget.
- `QuickslotBar` (global settings): alignment and column count the player confirmed.
- `CalibrationProfile`: resolution, UI scale, buff bar region, buff favorites region (optional), quickslot region, boss HP bar region, icon size, captured templates.
- `IconTemplate`: id, name, reference image captured during calibration, the region it's found in (buff regions / quickslot).
- `Character`: id, name (global `characters` section); its watched skills are in the section `<character id>-skill-notifier`.
- `WatchedSkill`: id (`skill-notifier-<n>`), name, quickslot slot (row, column from the bar's start), icon captured from the slot, banner on/off, sound on/off, sound file and volume, screen glow on/off with its own "shows when" (skips only by default), colour, length and strength, glow on/off, glow colour, glow style, glow length, strength, fade when used, glow only on a cooldown skip, glow until used on/off and its limit in seconds. The skill notifier's settings hold the colour, "When", "Lasts" and "until used" limit that new skills start with.
- `FatalState`: last trigger time; next trigger = last trigger + 30 s.
- `Summon` (summon timers; per character): id (`summon-janus`, `summon-erda-shower` or `summon-<n>`), name, on/off, warning seconds, banner, sound on/off, file and volume, glow on/off, colour and style, quickslot slot. Its icon template is in the calibration profile under the same id.
- `WatchedBuff` (rebuff): icon template, warn-before seconds (set by player).

## Constraints

- Screen-reading only: must not trip anti-cheat or break Nexon's terms of service.
- The overlay must not steal focus or block clicks to the game.
- Edit-layout mode (Home, the tray or the quick menu) makes the overlay clickable, with a bar offering Reset positions, Cancel and Done: it ends by itself if the game closes; widgets can be dragged to move and resized with a corner handle (aspect ratio kept, 50%-400%); positions and scales are saved per widget in the `overlay-layout` section. The skill notifier and summon banners can be dragged too; they start just above and just below the middle of the game window, and the skill banner can be resized (a placeholder banner with the same corner grip, 50%-400%); its spot and scale are saved in `overlay-layout` under `alerts.banner`, and the scale multiplies the size that follows the game window.
- The layout follows the game's resolution: at another client size, widgets and the dragged banner spot keep their place (each axis anchored to the near edge, the centre or the far edge, whichever third it was in) and widgets grow or shrink with the client height, on top of the player's own scale (whose 50%-400% limits are unchanged). Going back to a size gives exactly the same layout; only dragging or resizing changes what is saved.
- Widgets and the debug view hide while another program has focus (setting "Hide when the game isn't in focus", on by default); they stay visible while MapleOverlay's own windows have focus and during edit-layout. The overlay hides at once, without a window animation. Alerts are not affected by this setting: glows and banners showing when the game loses focus to another program go away with a quick fade (MapleOverlay's own windows count as focused), while a banner or glow raised while the game is unfocused still shows (a glow for the fixed length); sounds ignore focus.
- The game must run in windowed or borderless mode: exclusive fullscreen minimizes the game when it loses focus, so it can't be captured or overlaid (confirmed in game).
- Detection must work at any resolution and UI scale, via player calibration.
- Low CPU/GPU cost so it doesn't hurt game performance *(inferred)*.
- Easy to add new feature modules.
