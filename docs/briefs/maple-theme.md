# MapleStory theme

> **Removed 2026-12-18:** the MapleStory looks were dropped for the Dark / Light / Warm themes and a separate UI style, see [compact-style-and-themes.md](compact-style-and-themes.md). Kept for the history of the theme mechanism.

- **Goal:** let players make the app's windows look like the game's own settings window, so the overlay feels part of the game.
- **Approach:** a second and third theme beside the current dark one, picked on the General page's Appearance card. Each theme is its own resource dictionary with the same brush and style keys as `Theme/Theme.xaml`, so feature pages need no theme-specific code. The look is drawn in XAML (shapes, gradients, colours, a bold sans-serif such as Arial); no game images or fonts are copied or shipped. Choosing a theme swaps the dictionary and reopens the open app windows on the same page.
- **Scope:**
  - Themes: **Dark** (the current one, default), **MapleStory light** (dark frame, a yellow-green title, dark rounded tab pills with a teal selected tab, a light grey content panel with dark bold section headings and grey labels, black dropdowns, small blue-checked checkboxes, lime slider knobs, green and grey buttons) and **MapleStory dark** (the same frame, tabs and buttons around a dark content panel).
  - Saved in the global `appearance` settings section (`Theme`); a missing or unknown value loads as Dark.
  - Every ordinary app window: settings, dialogs, calibration wizard and game-area window, slot picker, quick menu.
  - The highlight colour stays as it is on every look (switches, selected buttons, focus).
  - Hardcoded colours in windows that assume a dark background move onto theme brushes.
  - Not included: the overlay itself (Fatal icon, banners, glows, edit layout), which is drawn over the game and stays as it is; per-character themes.
- **Likely files:** `App/Theme/Theme.xaml`, new `App/Theme/AppTheme.cs` (colours per look) and `App/Theme/MapleStyles.xaml` (shared by both MapleStory looks), `AccentColor.cs`, `AppearanceSettingsView.cs`, `App/App.xaml(.cs)`, `App/Settings/SettingsWindow.xaml(.cs)`, `App/Alerts/SharedOptions.cs`, `Features/SkillNotifier/SkillNotifierSettingsView.xaml.cs`, `App/Calibration/*`, `App/QuickMenu/QuickMenuWindow.cs`.
- **Acceptance criteria:**
  - A fresh install looks exactly as before (Dark).
  - Picking MapleStory light or dark on the General page reopens the settings window on the General page in the new look, and it is still in that look after a restart.
  - Every page and window is readable in all three themes (no dark text on dark, no white text on light grey).
  - The overlay, banners and glows look the same in every theme.
  - No game art or font is in the repo or the build.
- **Open questions:** none. (Settled: on the MapleStory looks a feature's tab shows a clickable ON (green) / OFF (grey) word in place of the switch.)
