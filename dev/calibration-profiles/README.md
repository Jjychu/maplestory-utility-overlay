# Dev calibration profiles

**Dev-only. Never shipped.** Hand-written calibration profiles so detectors and features can be built before the calibration wizard (T12) exists. Players always calibrate through the wizard.

| File | Client size | UI scale | Built from |
|------|-------------|----------|------------|
| `720p-default.json` | 1280x720 | `default` | `tests/fixtures/screenshots/03_720p_boss-bar_buff-timers.png` |
| `1440p-ideal.json` | 2560x1440 | `ideal` | `tests/fixtures/screenshots/08_1440p_no-boss-bar_cooldowns_buff-timers.png` |

`DevProfileTests` in `tests/MapleOverlay.Calibration.Tests` builds both from their screenshots on every test run, so a wrong coordinate fails CI.

## Build a profile

```
dotnet run --project tools/MapleOverlay.DevProfileTool -- build dev/calibration-profiles/720p-default.json tests/fixtures/screenshots/03_720p_boss-bar_buff-timers.png
```

This crops every template at its `sourceRect` and writes a profile folder to `artifacts/dev-profiles/1280x720_default/` (`profile.json` + `templates/*.png`). Options:

- `--out <root>`: write under another root folder.
- `--install`: write into the app's profile folder (`%AppData%/MapleOverlay/calibration`), where the app will look for it.

To find an icon's exact box, crop a candidate rectangle and look at it:

```
dotnet run --project tools/MapleOverlay.DevProfileTool -- crop <screenshot.png> <x> <y> <width> <height> <out.png>
```

## Format

The definition uses the same JSON as a saved `profile.json`, minus `imageFile` (the tool fills it in). Comments and trailing commas are allowed.

- All rectangles are **client-area pixels**: `x`, `y` is the top-left corner, relative to the top-left of the game's client area (not the screen or the window frame). Screenshots must be of the client area only, at full size.
- `clientSize` + `uiScale` identify the profile (folder name `<width>x<height>_<uiScale>`). `uiScale` is a short lowercase label (letters, digits, hyphens); the app uses `default` (the game's Default ratio, with or without the filter) and `ideal`.
- `iconSize`: one buff/quickslot icon, border included.
- `regions`: keyed by region id (`buff-bar`, `buff-favorites`, `quickslots`, `boss-hp-bar`, or a feature's own id). `buff-favorites` may be left out if the player doesn't use it.
- `templates`: `id` (the buff/skill id used in events, e.g. `fatal`), `name`, `searchRegionIds` (regions it is searched in; must exist in `regions`), `sourceRect` (where to crop it from the screenshot).

The region boxes are the rough ones from `tests/fixtures/screenshots/README.md`. Icon boxes were measured from the screenshots: each icon cell has a one-pixel dark border (two pixels at 1440p); icons in the favorites panel also have a dark shadow row just above the cell, which is not part of the template.

To add an icon (e.g. a quickslot skill for T10), add a template with its `sourceRect` and rebuild. To add a resolution or UI scale, add a new definition next to these and a row to the table above and to `DevProfileTests`.
