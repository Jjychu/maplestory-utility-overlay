# Post-fight damage graph: build notes for step 1

For whoever builds step 1 of [damage-graph.md](damage-graph.md): the two readers and the fight recorder. Three pieces, each on its own branch and pull request **into `claude/fight-recorder`** (not `main`), each owning its own files, so they never touch the same ones. `claude/fight-recorder` then goes to `main` as one pull request.

| Piece | Owns |
|---|---|
| Battle Analysis reader | `src/MapleOverlay.Vision/BattleAnalysis/`, `tests/MapleOverlay.Vision.Tests/BattleAnalysis/`, `tests/fixtures/battle-analysis/` |
| Boss HP reader | `src/MapleOverlay.Vision/BossBar/BossHp*.cs`, `tests/MapleOverlay.Vision.Tests/BossBar/BossHp*Tests.cs` (not the existing `BossHpBar*` files) |
| Recorder and app wiring | `src/MapleOverlay.Features/DamageGraph/`, `src/MapleOverlay.App/`, the matching tests, `docs/` |

The branch already has what they share, which stays as it is: the events `BattleAnalysisRead` and `BossHpRead`, `IFightReadingsWatcher`, `IMovingRegions`, and `BattleAnalysisDetector` and `BossHpDetector` with their final constructors and nothing inside. A piece that finds one of these has to change says so in its pull request.

All pixel measurements are at UI scale 1 (720p, and 1080p Ideal). At a whole scale n, one 1x pixel is an n by n block: read its middle. The HP number was checked at scale 2 (fixture 09); Battle Analysis was only ever seen at scale 1. Other scales blur the text and are not read (`IsSupported`).

## Battle Analysis reader

- **Panel:** it can be anywhere. It is found by its white "Total Damage" label. White means every channel at least 235. From the T's top left pixel (0, 0), this part is not covered by the number up to 13 digits (longer totals reach further left, so a few mismatches near the right end are fine); `#` is always white, `.` is never white, `?` varies with what is behind it:

```
#####.......#.........#.....###..
..#.........#.........#.....#...#
..#...?##..?##?.###...#.....#...#
..#..#...#..#......#..#.....#....
..#..#...#..#....###..#.....#....
..#..#...#..#...#..#..#.....#....
..#..#...#..?...#..#..#.....#...#
..#..#...#..?...#..#..#.....#...#
..#...?##....##.?#.#..#.....###..
```

  The l has one more white pixel straight above its top one, in the row above the T's top (column 22).
- **Number:** drawn over the label in solid (228, 255, 0). A pixel counts as solid with red 228 +/- 12, green at least 243 and blue at most 30. Its rows are 2 to 10 below the T's top row (the comma reaches the last two, rows 9 and 10). The `k` starts 158 pixels right of the T's left edge. Glyphs run right to left with 1 to 4 empty columns between them; the spacing isn't constant, so try each glyph at each gap, and compare the gap and one empty column on the glyph's left too, or a 1 is found inside other digits.
- **Accept only exact matches.** On 379 real frames every glyph matched with 0 pixels wrong and the runner-up had at least 4 wrong. Anything else is unsure: publish nothing.
- **No `k`:** a total of 0 is drawn as a single 0 with its last solid column 163 pixels right of the T's left edge. Read digits without a `k` from there as plain damage points.
- **Duration** (`00:00:39`) is in the same colour and digits, 20 rows above the number's rows, with its last digit ending near column 163. The colon is in the table.
- **Solid pixels of the glyphs** (the glyph headed `.` is the comma; pixels not marked are not solid):

```
0   1   2   3   4 (left to right)
..##..  ...#  .##..  .##..  ....#.
.#..#.  ..##  #..#.  #..#.  ...##.
.#..#.  #.##  ...##  ...#.  ...##.
##..##  ..##  ...#.  ..#..  ...##.
##..##  ..##  ..##.  ...#.  ...##.
##..##  ..##  ..#..  ...##  ...##.
.#..#.  ..##  .....  ...#.  ######
.#..#.  ..##  .....  #..#.  ...##.
..##..  ..##  #####  .#...  ...##.
......  ....  .....  .....  ......
......  ....  .....  .....  ......

5   6   7   8   9 (left to right)
#####  ...#..  ######  ..##..  ..##..
#....  .#..#.  ....#.  .#..#.  .#..#.
#....  .#....  ....#.  ##..##  ##..#.
#.#..  #..#..  ...#..  .#..#.  ##..##
...#.  ##..#.  ......  ..##..  .#..##
...##  ##..##  ..#...  .#..#.  ..#..#
...#.  .#..##  ..#...  ##..##  ....#.
#..#.  .#..#.  ..#...  .#..#.  .#..#.
.##..  ...#..  .##...  ..##..  ..#...
.....  ......  ......  ......  ......
.....  ......  ......  ......  ......

.   :   k (left to right)
..  ..  ##....
..  ..  ##....
..  ##  ##....
..  ##  ##....
..  ..  ##.#..
..  ..  ##....
..  ..  ##..#.
##  ##  ##..#.
##  ##  ##...#
..  ..  ......
..  ..  ......
```

- **Regions:** while the panel is known, ask only for a box around its two rows and label. While it isn't, look at the whole frame (`RegionsOfInterest` null) for one frame, then ask for nothing for 5 s. Raise `RegionsChanged` at each change; each costs the other detectors a frame at most, so no faster. The label gone (a cutscene, the full window over it) for 3 s means look again. Whole-frame search must stay cheap: test one or two label pixels first.
- **Rate:** look about 4 times a second by the frames' timestamps, whatever the capture rate, and publish as `BattleAnalysisRead` says (on a change, and at least once a second).
- Same total and duration rules as in the brief: the reader reads each frame on its own. Refusing a total that fell belongs to the recorder.

## Boss HP reader

- The number is white (every channel at least 235) on a solid red box (about red 200, green and blue under 60), under the boss's portrait. In 1x pixels, with c the middle column of the game area: the box is x from c - 398 to c - 366, y 39 to 51; the glyphs are in rows 42 to 48, the `%` always at x c - 375 to c - 369, the `.` at c - 383. Right-aligned (1.0% has only one digit before the point). 100% has not been seen: handle `100%` and `100.0%`.
- It looks the same on every bar colour, so the bar's fill isn't read (the brief planned to; the number gives 0.1% whatever the boss, and needs no guess about stacked layers).
- Glyphs, all from the fixtures except the **6**, which was copied from a video of a real fight and has no fixture yet:

```
0   1   2   3   4 (left to right)
.###.  .#  .###.  .###.  ...#.
#...#  ##  #...#  #...#  ..##.
#...#  .#  ....#  ....#  .#.#.
#...#  .#  ...#.  ..##.  #..#.
#...#  .#  ..#..  ....#  #####
#...#  .#  .#...  #...#  ...#.
.###.  .#  #####  .###.  ...#.

5   6   7   8   9 (left to right)
#####  .###.  #####  .###.  .###.
#....  #...#  ....#  #...#  #...#
#....  #....  ....#  #...#  #...#
.###.  ####.  ...#.  .###.  .####
....#  #...#  ...#.  #...#  ....#
#...#  #...#  ..#..  #...#  #...#
.###.  .###.  ..#..  .###.  .###.

.   % (left to right)
.  .#....#
.  #.#..#.
.  .#..#..
.  ...#...
.  ..#..#.
.  .#..#.#
#  #....#.
```

- Accept only exact matches, with red pixels where nothing is white inside the box. Only look when `BossHpBarDetector.LastSighting` is not null. About 4 looks a second; publish as `BossHpRead` says.
- Expected: 03 99.7, 30 99.0, 31 1.0, 32 99.1, 09 99.0 (scale 2), 37 99.5, 38 97.2, 39 94.4, 40 94.3, 41 94.2, 42 94.1, 43 94.0, 44 93.9, 45 93.8, and nothing on every fixture without a boss bar.

## Recorder and app wiring

- **Module** `DamageGraphModule` in `Features/DamageGraph`, id `damage-graph`, name "Damage Graph", off by default (`ModuleEnablement.OffByDefault`), implements `IFightReadingsWatcher`. No widget. A small settings page in the one layout every page uses: what it does, that Battle Analysis has to be open and running in the game, the last saved fight in a line, and a button that opens the folder.
- **Detectors:** built only while the module is on, by `ProfileDetectorLoader`: `BossHpDetector` right after the boss bar detector, `BattleAnalysisDetector` on its own, each only at a scale it supports. They need no calibration, and the boss bar detector must then be there too even if nothing else is detected; check that this doesn't quiet the question to calibrate. Switching the module rebuilds the detectors (`DetectorInputs`). `RegionsChanged` leads to `DetectionPipeline.RefreshRegions()` (it comes on the capture thread inside a frame; mind the lock order in that class).
- **A boss fight** runs from `BossFightStarted` to `BossFightEnded`. The end comes about 15 s after the bar went, so the saved fight ends at its last boss HP reading. `DetectionPaused` doesn't end it. With no reading of either kind for 5 minutes it is closed at its last one (the game was closed).
- **A run with no boss** (the training dummy) starts when Battle Analysis's duration moves on and no boss fight is on, and ends when it hasn't for 15 s or went back. Under 10 s it isn't saved. A boss fight starting drops the run that led into it. A Battle Analysis run that was on during a boss fight doesn't become a run of its own afterwards, until its duration goes back.
- **Damage** in a boss fight counts from the last total before it started. A lower total with a duration that didn't go back is refused; a duration that went back is an analysis started again (usual after a boss changes phase), added in full to what was there if it started during the fight or up to 10 s before it. *(Changed 2026-12-29: counting from its first reading lost the damage done before the panel was found again.)*
- **Saved** as one JSON file for each fight in `%APPDATA%\MapleOverlay\fights\`, named by local date and time, written to a temporary file and moved into place, off the UI thread, but finished when the module stops. Contents: a format version, kind, start time (UTC), length, the damage readings and boss HP readings as [seconds, value], and raw marks as [seconds, type, id] from `SkillUsed`, `BuffAppeared`, `BuffDisappeared`, `BossBindAppeared` and `BossBindEnded`, for step 2 to draw. No character name. Nothing is deleted.
- **Not in step 1:** the graph, the burst windows (moving that logic out of the Skill notifier), the banner, the tray entry.
- **Docs:** this piece updates the spec, the brief (the HP number instead of the fill) and `decisions.md` (Status, a dated row) for all three.

## Checked later by the maintainer

The full recordings (character names in them) stay outside the repo, and the game isn't reachable from the cloud: running the readers over the recordings, a real boss fight, other resolutions, and CPU use.
