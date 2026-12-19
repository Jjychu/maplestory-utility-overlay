# Feature brief: UI style and UI theme (Compact style, Light and Warm themes)

Agreed 2026-12-18 in an interview with the maintainer, from drawn mockups. Nothing is built yet.

## Goal

Let the player pick how the settings window is laid out (UI style) separately from how it is coloured (UI theme), and add a compact style whose pages stay one screen tall at the 830×530 window size however many skills, summons or banners there are.

## Approach

Two independent settings on General's Appearance card, both saved in the `appearance` section. A theme is a colour set (the `AppTheme` brushes); a style is a set of layout and density resources and, where the page structure differs, a different page arrangement built from the same page content. Changing either reopens the settings window on General, as the theme picker does today. The highlight colour stays its own setting and applies on every style and theme.

## Scope

### Pickers
- **UI style:** Normal (today's layout, the default) and Compact.
- **UI theme:** Dark (today's colours, the default), Light (cool grey), Warm (dark brown). The MapleStory light and MapleStory dark looks are removed, with their tab pills and ON / OFF words. A saved `Theme` of a MapleStory look loads as Dark. Unknown values load as Dark.
- A new install, and a player who changes nothing, sees exactly today's window.

### Normal style
- Same sidebar and page order as today, with the quickslot grid as the way to pick a skill.
- A flatter look on every theme: the grey gradient buttons and the cyan selected sidebar item are replaced by flat fills, one accent and a thin accent mark on the selected item. The ON / OFF pills stay.
- **Skill notifier page (Normal):** sidebar as today; header with Preset and its ⋯ menu, Defaults, a "Boss fights only" tag (opens the three switches: Skills, Screen glow, Burst/Mini) and "Undo all" (shown after a change); the bar card (summary, Realign bar, Alt skills, + Add skill, + Alt skill, Burst and Mini burst chips); then **one** skill card for the skill picked in the grid (not a stack of cards).
- The skill card uses the same header tags and tabs as Compact (Banner, Sound, Glow, Screen on/off tags; tabs with every option visible), but across the full page width with two columns of settings. Header: icon, name with rename, slot, the Alt / Main button, Test, ⋯ (Change slot, Undo this tab, Undo this skill, Reset to defaults, Remove). Nothing the page has today is removed; the audit of today's controls is the acceptance list for this page.

### Home and General (Normal)
- **Sidebar (top):** the character picker with its ⋯ menu and the Detect character (◎) button, and the Detection ON / OFF pill, so none of them is on the Home page.
- **Home:** rows in this order, each a flat card with the button on the row: **Detection** (switch, first), Game (found, size, ratio), Calibration (status, amber when something is missing, collapsible details with Ready / Missing / Optional / Scaled, Calibrate), Quickslot bar (Redo), Edit layout (Edit), Quick menu (Change key).
- **General:** folding sections with a one-line summary each: **Appearance** (open: UI style, UI theme, highlight colour, "Hide overlay when the game isn't in focus"), Quick menu (close after choosing, hotkey, at startup, restart as admin), Character detection (keybind, banner after, Detected names tags), Calibration prompt (switch, suggestion, calibrated and silenced sizes), Updates (check at start, Check now), Troubleshooting (debug view, Save debug screenshot, Open settings folder; closed).
- Boss Bind stays in the Features group after Summons; Boss fights and Banners stay App pages beside General.

### Fatal tracker and Banners (Normal)
- **Fatal tracker:** header with "Edit layout" and "Undo all". One card with the live preview, Show (Always, While active, and "Only in boss fights" as today), digit size with Reset, and the amber "Icon not calibrated" line with Calibrate. A Sound card: on/off, Test, "Play at" tags ("At 0", "5 s before", "+ Time"), built-in or file, volume with play.
- **Banners:** one tab per source (Skill Notifier, Summons, Burst / Mini, Boss Bind) instead of folded cards. Each tab: the banner preview, position (a preset or Custom) with Edit, time, how several banners combine, "Test 3 banners", "Reset banner"; the Skill Notifier tab also has what a repeated skill does and "Test skill repeat". Saved at once, as today.

### Boss Bind and Boss fights (Normal)
- **Boss Bind:** header with Test and a ⋯ menu (Recalibrate icon, Undo all). A card with the bind icon (calibrated or not), the header tags Banner, Sound, Screen, and the tabs **Times** (early warning tags "10 s before" and "At the end", a slider 1-30 s for the selected one, "+ Time"), Banner (links to the Banners page), Sound and Screen (the same options as a summon, with the live preview).
- **New: a countdown option.** Boss Bind's banner can count down a second at a time for a set number of seconds before the bind ends, with an optional tick sound each second, the same as the summon and Burst / Mini burst countdown ("Countdown" and "Countdown Tick" on the Banner tab). This is a behaviour change, not only layout: it needs the countdown to be driven from the bind's read end time, and spec and tests updated in the stage that builds it. *(Defaults to be set when building: off, as for summons.)*
- **Boss fights:** unchanged: the short note and one "Fight ends after" card (5-120 s, 20 s by default, Reset).

### Compact style (settings window only)
- **Sidebar:** a narrow icon rail that a click expands to labels with the ON / OFF pills (the pills the maintainer likes stay in the expanded rail). Tooltips name each icon. The character picker moves into the rail or the page header.
- **Skill notifier:** a header with preset, Defaults and "+ Add skill"; below it a mini quickslot grid above a scrolling list of small skill rows (icon, name, status dot), with Burst and Mini burst as rows in the same list; the selected skill's editor sits on the right with tabs Banner, Sound, Glow, Screen glow. The page is one screen at any number of skills. Clicking a grid cell or a row selects the skill.
- **Summons and Banners:** the same list plus editor arrangement (Banners: one row per banner source).
- **Home:** plain rows, no cards, amber where something needs the player, the button on the row.
- **Fatal tracker:** one small card with the preview, Show, digit size and sound, and the "play at" tags below.
- **General:** collapsible sections (Appearance open, the rest closed).

### Compact skill editor (the detail tabs)
- Header: icon, name, slot, then clickable on/off tags **Banner, Sound, Glow, Screen** (green when on; they work from any tab), then Test and a ⋯ menu ("Apply to all skills" per setting, "Reset"). Test tries the open tab.
- Tabs below the header choose which settings show: Banner, Sound, Glow, Screen ("Screen glow" is shortened to Screen). Every option is visible on its tab, no "More options" folds.
- **Glow:** Style (one dropdown), Colour, Strength, Max duration (there is no "Lasts" choice), Fade, When (Every time / Skips only), "Resets mid-cooldown".
- **Screen:** Pattern and Motion dropdowns, Speed, Colour, Strength, Max duration, Fade, When, "Only during" (Burst, Mini burst, Either, Always).
- **Sound:** Built-in or a file, volume with play. **Banner:** position summary, "Edit layout" and a link to the Banners page (position, time and stacking stay there).
- **Burst and Mini burst:** each tab has a **Ready** and an **Early warning** part (with the early time), plus "If early still on" (Skip ready, Replace, Overlap) and the "Ignore mini within" setting, as today.

### Summons page and previews (both styles)
- **Summons:** the summons in a list on the left (with "+ Add class summon" and "Calibrate the icons" while an icon is missing), the selected summon's editor on the right with the header tags Banner, Sound, Glow, Screen and the tabs When, Banner, Sound, Glow, Screen. Header: icon, name (class summons rename), Test, ⋯ (Undo this summon, Recalibrate icon, Remove). When tab: warning times as tags with a slider, "+ Time", "Repeat until recast" with its interval, "Only in boss fights" (class summons). Glow tab: the quickslot (Pick / Clear), Starts (Each warning / Off cooldown), then the same glow options as a skill, with Max duration. Screen tab: the same as a skill.
- **Previews stay:** the Glow tab and the Screen tab keep their live preview (the animated glow as drawn today) on skills and summons, in Normal and Compact, shown at the right of the tab's settings and updated as options change.

### Quick menu (both styles, one design)
- Two columns as today: **left** the characters (scrolling, 1-9, the preset flyout on hover or →) with **Detect character (D)** under them; **right** the amber "Calibrate (needed)" row when needed, **Toggle** (Detection, Skills, Fatal, Summons, each with its gear and switch) and **Open** (Edit layout, Open MapleOverlay, Save debug screenshot while the debug view is on). Keyboard behaviour, held arrows, closing rules and the hotkey are unchanged.
- Flat look; it follows the UI theme (Dark, Light, Warm), but as it is drawn over the game the Light theme uses a softer light that is never lighter than mid-grey, so it doesn't glare. This reverses the 2026-12-16 "quick menu stays dark on every look".
- Compact does not change the quick menu.

### Popups, calibration wizard, slot picker, tray (both styles)
- **Popups and the slot picker:** the same layouts and wording as today, flat buttons that name the action, colours from the theme. Compact does not change them.
- **Calibration wizard (agreed design 1, the wide layout):** a larger window than the settings window but smaller than first drawn (about 900×600, to be tuned), with no scrolling list. The checklist is chips along the top (wrapping to a second row if needed) with the UI size, Retake and ⋯; the screenshot fills the middle; a bar below holds one line of instruction, "Tips" and "Fine-tune" (popovers over the screenshot, not unfolding sections), Back, Next and "Review and save"; the review opens as an overlay. At small sizes the screenshot shrinks before anything scrolls. All current functions stay (clicking an item redoes it, Record, Load PNG, undo, magnifier, arrow-key nudging, pan, saving in parts).
- **New: "Adjust in game".** A button in the wizard's bar shrinks the wizard to a small bar with "Back to wizard" and brings the game to the front, so the player can change something in the game (a UI size, an icon that must be fresh, a window) and return to the same step with a new screenshot ready to take ("Retake"). It reuses the small bar the wizard already shows while recording. This is a behaviour addition: spec and tests are updated in the stage that builds it.
- **Tray menu:** stays the Windows menu; only the tray icon takes the highlight colour, as today.

### Themes (every app window)
- Settings window, popups, quick menu, calibration wizard, slot picker and tray menu take the theme. The overlay drawn over the game (banners, glows, Fatal icon, edit-layout bar) is unchanged on every theme.
- Compact is only for the settings window; the wizard, popups, quick menu and tray keep their layouts.

## Likely files

`src/MapleOverlay.App/Theme/` (`Theme.xaml`, `AppTheme.cs`, a new `AppStyle`; `MapleStyles.xaml` removed), `Settings/SettingsWindow.xaml(.cs)`, `Settings/HomeView.cs`, `Settings/GeneralSettingsView.cs`, `Settings/BannersSettingsView.cs`, `Features/SkillNotifier/` and `Features/Summons/` pages (the list + editor arrangement through a Core page-section contract, so Features still reference only Core), `QuickMenu/QuickMenuWindow.cs`, `Calibration/*`, tests for the saved values.

## Acceptance criteria

- A fresh install looks as before (Normal, Dark).
- Style and theme are picked separately on General; each reopens the window on General and is kept after a restart.
- Every page and window is readable in all three themes and both styles (no dark text on dark, no white on light).
- In Compact, no page needs vertical scrolling with 20 skills, and the settings window still opens at 830×530 and cannot go below 810×420.
- A saved MapleStory theme loads as Dark; other settings load unchanged.
- Features still reference only Core; the app only reads the screen.

## Open questions

- Where the character picker goes in the collapsed rail.
- Whether presets and "Defaults" sit in the header or the list pane in Compact.
- Exact Light and Warm colour values (the mockups used cool grey and dark brown).

## Build stages (proposed)

1. Split style and theme in settings and the picker; add Light and Warm; remove the MapleStory looks.
2. Compact shell: the rail and the Home and General pages.
3. Compact Skill notifier (list + editor, mini grid), then Summons and Banners.
4. Fatal tracker, polish, and the quick menu and popups following the themes.

Each stage is one PR, with screenshots shown before moving on.
