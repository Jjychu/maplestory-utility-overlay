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
