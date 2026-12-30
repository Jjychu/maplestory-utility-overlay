# Golden screenshots

Real GMS screenshots from the maintainer, used only as detector test fixtures. They are never shipped.

- Lossless PNG, full window size, taken at two settings: **720p** (1280x720, default UI) and **1440p** (2560x1440, "Ideal ratio" UI size, slightly bigger than the default).
- Character names, guild tags, other players' name tags, chat lines and the party widget are blurred. Detector regions (buff bar, buff favorites, quickslots, boss HP bar) are left untouched.
- **Fatal** is the "DAM" hourglass icon. It shows either in the main buff bar (top right) or in the player's **buff favorites** panel, wherever the player put it. Here, favorites sit just above the quickslots.

## Files

| # | File | Size | Boss HP bar | Fatal | Quickslots |
|---|------|------|-------------|-------|------------|
| 01 | `01_720p_quickslot-white-flash-R_no-boss-bar.png` | 720p | no | absent | R at peak white ready flash |
| 02 | `02_720p_quickslot-white-flash-F_no-boss-bar.png` | 720p | no | favorites | F at peak white ready flash; R on cooldown (6 s, no blink) |
| 03 | `03_720p_boss-bar_buff-timers.png` | 720p | yes | favorites | some on cooldown; many buff timers (9:19, 1:51, 28, 19…) |
| 04 | `04_720p_quickslot-5s-blink-dark-R.png` | 720p | no | absent | R in last-5 s blink, dark phase |
| 05 | `05_720p_quickslot-5s-blink-bright-R.png` | 720p | no | absent | R in last-5 s blink, bright phase |
| 06 | `06_720p_quickslot-5s-blink-dark-R.png` | 720p | no | absent | R in last-5 s blink, dark phase |
| 07 | `07_720p_quickslot-5s-blink-bright-R.png` | 720p | no | absent | R in last-5 s blink, bright phase |
| 08 | `08_1440p_no-boss-bar_cooldowns_buff-timers.png` | 1440p | no | favorites | several on cooldown (40, 8); buff timers |
| 09 | `09_1440p_boss-bar_buff-timers.png` | 1440p | yes | main buff bar | some on cooldown; many buff timers |
| 10 | `10_720p_quickslots-at-rest_favorites-no-fatal.png` | 720p | no | absent | all at rest (baseline) |
| 11 | `11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png` | 720p | no | absent | R and F partway through the white flash fade-out |
| 12 | `12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png` | 1440p | no | absent | E in last-5 s blink, bright phase |
| 13 | `13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png` | 1440p | no | absent | E in last-5 s blink, dark phase |
| 14 | `14_1440p_quickslots-at-rest_favorites-no-fatal.png` | 1440p | no | absent | all at rest (baseline) |
| 15 | `15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png` | 1440p | no | absent | R and F at peak white ready flash |

## Approximate regions (pixels, top-left origin)

Rough boxes to start a dev calibration profile; tighten them when cropping templates.

| Region | 720p | 1440p |
|--------|------|-------|
| Quickslots (2 rows x 15) | x 708–1235, y 638–708 | x 1415–2470, y 1280–1420 |
| Buff favorites | x 710–845, y 560–625 | x 1420–1690, y 1120–1260 |
| Main buff bar | x 840–1280, y 0–180 | x 1740–2560, y 0–215 |
| Boss HP bar | x 240–1040, y 0–50 | x 480–2080, y 0–110 |

## Brightness notes (mean grey level inside one icon)

| State | 720p | 1440p |
|-------|------|-------|
| At rest | ~110–135 (varies by icon) | ~113–136 |
| Last-5 s blink, dark phase | ~68–73 | ~59 |
| Last-5 s blink, bright phase | ~94–99 | ~102 |
| White ready flash, peak | ~230 | ~250 |
| White ready flash, fading (file 11) | ~195–205 | — |

The ready flash sits far above both the at-rest level and the 5 s blink, so a threshold around 180+ separates them at both scales. The blink stays at or below the at-rest level.

## Layout fixtures (16–28)

Added 2026-12-13 for the computed UI layout ([briefs/characters-and-slot-skills.md](../../../docs/briefs/characters-and-slot-skills.md)). One scene (a training map), all quickslots at rest, taken at each resolution and UI size to check the UI scale and quickslot position rules. The character's own name tag, the enemy list entry with the character's name, the chat and the bottom-left level/name block are blurred. Quickslots, HP/MP gauges and the buff favorites panel are untouched.

| # | Size | UI size | Quickslots | Notes |
|---|------|---------|------------|-------|
| 16 | 1280x720 | any (all three are the same) | right, 15 columns | |
| 17 | 1280x720 | any | left, 8 columns | |
| 18 | 1024x768 | default | right, 15 columns | the bar overlaps the HP/MP gauges at this width |
| 19 | 1024x768 | default | left, 8 columns | buff favorites moved to the top |
| 20 | 1920x1080 | default | right, 15 columns | |
| 21 | 1920x1080 | default-filtered | right, 15 columns | same geometry as 20 |
| 22 | 1920x1080 | default | left, 8 columns | |
| 23 | 1920x1080 | ideal | right, 15 columns | ideal is 1x here, smaller than default |
| 24 | 1920x1080 | ideal | left, 8 columns | |
| 25 | 1920x1200 | default | right, 15 columns | the enemy list sits over the buff bar's second row; that blur covers part of it |
| 26 | 2560x1440 | default | right, 15 columns | |
| 27 | 2560x1440 | default-filtered | right, 15 columns | same geometry as 26 |
| 28 | 2560x1440 | default | left, 8 columns | |

The 2560x1440 ideal layout is covered by 08–15. Measured rules (UI scale s, client width W, height H), good to about ±1–2 px:

- Default and default-filtered: s = max(1, H/768). Ideal: s = max(1, floor(H/720)).
- Right-aligned quickslots end at the right edge, about 8·s above the bottom.
- Left-aligned quickslots start about 200·s right of the HP/MP gauges, which start at W/2 − 97·s (1280x720 is an exception: gauges at x ≈ 500, bar at x ≈ 700).

## Boss fights

The maintainer's debug screenshots (2026-12-16), for `BossHpBarDetectorTests`. Everything is blurred except the top 17 % (the boss bar, buff bar and timers) and the bottom-right corner below 87 % height and right of 55 % width (the quickslots), so names, guild tags and chat are gone.

| # | File | Size | Notes |
|---|------|------|-------|
| 30 | `30_1080p-ideal_boss-bar-red-99pct.png` | 1920x1080 ideal | red bar at 99.0 %, portrait and % visible; quickslots left-aligned, 15 columns |
| 31 | `31_1080p-ideal_boss-bar-red-1pct.png` | 1920x1080 ideal | the same bar at 1.0 %: almost all empty grey |
| 32 | `32_720p_boss-bar-pink_portrait-covered.png` | 1280x720 | pink, two-toned bar; the map window covers the portrait and the bar's left end |
| 33 | `33_1080p-ideal_cutscene-a_no-ui.png` | 1920x1080 ideal | a cutscene between phases: no game UI at all |
| 34 | `34_1080p-ideal_cutscene-b_no-ui.png` | 1920x1080 ideal | the same cutscene, 3 s later |
| 35 | `35_1080p-ideal_after-cutscene_no-boss-bar.png` | 1920x1080 ideal | the UI is back, the next bar not yet |
| 36 | `36_1440p_training-dummy_no-boss-bar.png` | 2560x1440 | a training dummy: no bar at the top |

## Buff countdowns

The buff bars in 01-28 carry countdowns from `9` to `9:19` at every size above; `CountdownReaderTests` lists what each shows. Only 29 was taken with the game's all-seconds setting.

| # | File | Size | Notes |
|---|------|------|-------|
| 29 | `29_720p_all-seconds_buff-timers.png` | 720p | all-seconds setting: `116` and `7` in buff favorites, `26` in the buff bar. Everything outside those two areas is painted grey. Arrived as a lossy WebP and was converted to PNG, so it is not pixel-exact like the others |

## Boss bind

37-45 are 720p frames of one Hard practice run with a row of debuff icons under the boss HP bar (the first, blue, is a bind). Only the top 80 rows are kept; the rest is black. The icons are 32 px, the first at x 279, y 20, side by side.

| # | File | Notes |
|---|------|-------|
| 37 | `37_720p_boss-bind_12.png` | blue bind `12`; then `37`, `99`, an icon without a number, `28` |
| 38 | `38_720p_boss-bind_10.png` | bind `10`; `35`, `96`, `26` |
| 39 | `39_720p_boss-bind_7.png` | bind `7`; `32`, `94`, `23` |
| 40 | `40_720p_boss-bind_5.png` | bind `5`; `30`, `91`, `21` |
| 41 | `41_720p_boss-bind_3.png` | bind `3`; `28`, `89`, `18` |
| 42-43 | `42_..._none-flash-a.png`, `43_..._none-flash-b.png` | the bind icon with no number (it goes at 2, then the icon flashes); `26`/`24`, `87`/`86`, `17`/`15` |
| 44-45 | `44_..._gone.png`, `45_..._gone-later.png` | the bind gone; the row moved left: `22`, `83`, `13` and `19`, `80`, `9` |

## Default UI size above 768 lines

Lossless captures of 2026-12-30, for `EnlargedUiTests` and the quickslot rules. Only the boss bar strip, the two number lines of Battle Analysis and the quickslots (left, 15 columns) are kept, at their places; the rest is black.

| # | File | Boss HP | Total | Duration |
|---|------|---------|-------|----------|
| 46 | `46_1080p-default_boss-bar_battle-analysis.png` | 79.0 % | 22,698,521,577k | 00:00:29 |
| 47 | `47_1920x1200-default_boss-bar_battle-analysis.png` | 93.2 % | 689,246,474,151k | 00:00:53 |
| 48 | `48_1440p-default_boss-bar_battle-analysis.png` | 92.2 % | 785,536,421,561k | 00:01:01 |
| 49 | `49_1080p-default-filtered_boss-bar_battle-analysis.png` | 69.7 % | 776,423,317,530k | 00:01:01 |
| 50 | `50_1920x1200-default-filtered_boss-bar_battle-analysis.png` | 60.4 % | 1,010,588,674,785k | 00:01:49 |
| 51 | `51_1440p-default-filtered_boss-bar_battle-analysis.png` | 62.3 % | 963,223,400,236k | 00:01:45 |

49-51 have the game's filter applied ("Default ratio (with filter applied)"; type Vivid, Sharp and Smooth in turn) and no quickslots.
