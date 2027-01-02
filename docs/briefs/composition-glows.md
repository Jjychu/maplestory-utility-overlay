# Moving screen glows drawn with Windows composition

_Agreed 2027-01-01 (row of that date in decisions.md). Step 0 is done. Step 1 is a prototype with two effects: Corner blooms and a rebuilt Sandstorm, both built and measured alone (see Results). Both were tried in game and Sandstorm's look is approved. Still to do in step 1: measure both together. First written around the Butterfly icon glow; changed the same day, when the profile showed that the screen glow is the cost._

## Goal

Keep the moving screen glows, without the CPU spike they cause when a boss fight or a burst starts.

**Measured (step 0, 2027-01-01):** the maintainer's own fights, Release, 2560x1440, 6 logical processors, percent of one core averaged over the 10 s after a fight start. At the start five icon glows and the burst's screen glow open together.

| | Sandstorm, Corner blooms and Edges | Edges only |
|---|---|---|
| WPF's render thread (unnamed in the profile; told by its use rising and falling with the glows) | 18.9 | 2.0 |
| Capture thread (grab and detectors) | 10.9 | 12.8 |
| Whole app | 38.1 | 16.9 |
| UI thread time to open everything | about 280 ms (screen glow 105, icon glows 176) | about 140 ms (20 and 122) |

One fight start each. An earlier start with all three layers had 24.4 on the render thread, but the app had just been launched. Later burst glows in the same fights agree: 14-17 with all three layers, 3.1 with Edges only. Which of the two moving layers costs more was not measured.

So the detectors don't cause the spike, and icon glows cost little once they are up.

## Approach

- **Composition only** (`Windows.UI.Composition`): the app hands over pictures and animations once, and Windows plays them. No Direct2D drawing code and no drawing loop of our own.
- **WPF still draws the art, once,** to a picture as `StillGlowWindow.Picture` does now; the picture is uploaded to a composition surface.
- **Behind `IGlowWindow`:** a third kind of glow window beside `LiveGlowWindow` and `StillGlowWindow`. `FlashService` picks it for effects that have been moved over, and falls back to WPF if composition can't be set up or its graphics device is lost.
- **The two effects differ:**
  - **Corner blooms** is up to 24 flowers in two pictures that grow, turn and stay (or fade and repeat). It fits composition as it is, and should look the same.
  - **Sandstorm** works out its haze from noise and draws 330 streaks again for every frame (`SandScreen`). Composition can't play that as it is. It is to be **rebuilt** from a few large haze pictures sliding at different speeds, and streak pictures flying across. It will look close, not the same, so the maintainer judges it from a side by side before it replaces anything.
- **Steps:**
  0. Profile real fight starts. **Done**, see above.
  1. Prototype: the composition window with Corner blooms, then Sandstorm. Measure each alone and both together.
  2. Decide from the numbers and the look. If it is worth it, move the other moving screen glows over in groups: those made of moving pictures first, those drawn again every frame one by one.
  3. Icon glows, only if still wanted: see Scope.

## Results

**Click-through:** a composition window with the styles alert windows use now lets the pointer through to the window under it, also another program's and the game. With real clicks and keys in the game for 30 s, no mouse message reached it and it never took focus. Without the layered style it blocks.

**Corner blooms** (`GlowCostBenchmark.Composition`, Release, 2560x1440, the game running, the overlay closed, median of 3 rounds). CPU in percent of one core, graphics card in percent of its 3D engine:

| | App CPU | `dwm.exe` CPU | Graphics card: app + `dwm.exe` | UI thread to open |
|---|---|---|---|---|
| Nothing | 0.3 | 34.1 | 0 + 2.9 | |
| Opening (2.7 s, with the start), WPF | 24.6 | 34.0 | 5.6 + 5.7 | 92 ms |
| Opening, composition | 4.3 | 39.6 | 0.1 + 6.1 | 44 ms |
| Open and still, WPF | 0.9 | 26.0 | 0 + 2.9 | |
| Open and still, composition | 0.8 | 32.0 | 0 + 5.7 | |
| Repeating, WPF | 22.0 | 33.0 | 5.6 + 5.7 | 91 ms |
| Repeating, composition | 0.8 | 37.6 | 0 + 6.6 | 28 ms |

- The app saves about 20 points of a core while the blossoms move, and `dwm.exe` takes about 5 more. Once they are open and still, composition costs more than WPF: about 6 points of `dwm.exe` and 3 of the graphics card.
- The first such glow after the app starts took 230 ms (219 and 249 in two other runs), as the graphics device is made then. Making it at start-up would avoid that.
- Fading the corners as four groups instead of one over the whole screen took `dwm.exe`'s graphics card use from 8.1 to 5.7 while still, and from 10.1 to 6.6 repeating.
- Open, it looks the same as WPF's on a picture of the screen (mean difference 0.14 of 255; 0.4% of the values differ by more than 8, at the petals' edges). It also moves at the screen's own rate instead of 20 pictures a second.
- **Not checked:** other display scalings than the maintainer's, and a graphics device lost while a glow is up: that glow may vanish, and the next one makes a new device.

**Sandstorm** (the same benchmark, but with the overlay running too; median of 3 rounds):

| | App CPU | `dwm.exe` CPU | Graphics card: app + `dwm.exe` | UI thread to open |
|---|---|---|---|---|
| Nothing | 0.2 | 32.0 | 0 + 3.1 | |
| Up, WPF | 23.0 | 30.5 | 6.7 + 6.1 | 78 ms |
| Up, 330 streaks moved one by one (an earlier run) | 0.9 | 56.2 | 0 + 16.2 | 36 ms |
| Up, streaks in 42 clumps (what is built) | 1.0 | 45.9 | 0 + 18.3 | 56 ms |

- **What Windows moves costs `dwm.exe` about the same each, however small.** Moved one by one, the streaks took as much CPU there as the app saved. So they fly in clumps of twelve of about the same speed, each clump one picture.
- The app saves 22 points of a core. `dwm.exe` takes some of it back: 15 points more than with WPF in this run, 1 in the run before (clumps of eight), as its use swings by itself while the game runs. The graphics card does about 5 points more in all.
- The haze is two pictures sliding over each other behind a mask that keeps the middle clear. It slides where WPF's also changes shape, and has a little less contrast (spread of the green values 7.9 against 9.0; about the same mean). Leaving it out saved about 8 points of `dwm.exe`'s CPU, in one short run.
- Streaks are as fast and as bright as before and about as many are in sight, but those of a clump keep their places to each other.
- **Not checked:** the cost of both effects together.

**In game (2027-01-01):** two boss fights with Edges, Corner blooms and Sandstorm on the burst. The maintainer found the game's frame rate fine (no numbers noted) and approved the rebuilt Sandstorm's look. The log has no errors and no fallback to WPF, and each burst ended the glow.

## Scope

- **In (step 1):** the composition window, uploading pictures, Corner blooms, a rebuilt Sandstorm, every option these two have now (colour, strength, speed, motion, fades, corners, repeat), the fallback, measurements, tests.
- **Out for now:** the other screen glows, banners and other overlay widgets, the detectors and the screen grab.
- **Icon glows, later if at all.** Composition could save at most the 2-3% of a core their drawing takes. Their larger cost is opening a window each, about 24 ms; composition helps there only together with one shared window for all of them, which is the part worth doing.
- **Stays as it is:** the soft glow, Edges and Vignette, which are still pictures already.

## Likely files

- `src/MapleOverlay.App/Alerts/GlowWindow.cs` (or a new file beside it): the composition window
- `src/MapleOverlay.App/Alerts/FlashService.cs`: choosing the window (`Open`)
- `src/MapleOverlay.App/Alerts/ScreenBorder.cs`: Corner blooms' pictures and timing
- `src/MapleOverlay.App/Alerts/Sketches.cs`: Sandstorm (`SandScreen`), its haze and streak pictures
- `src/MapleOverlay.App/Overlay/NativeMethods.cs`: window styles and composition set-up
- `tests/MapleOverlay.App.Tests/Alerts/`: the glow benchmark and `GlowCpuMeter`, new window tests

## Acceptance criteria

Step 1, in Release at 2560x1440, against the current version on the same machine:

- Each effect alone and both together: the app's CPU, `dwm.exe`'s CPU, graphics card use and UI thread time to open are measured for both versions and recorded in `decisions.md`.
- While they are up, the app's CPU is close to Edges only, and `dwm.exe` doesn't rise by as much as the app saves.
- The game's frame rate is not lower than with the current version.
- In game: clicks and keys go through to the game, the glow never takes focus, stays above the game, and isn't in Alt+Tab.
- Corner blooms looks the same side by side, at 100% and 150% scaling. The maintainer has approved the rebuilt Sandstorm.
- Stopping when the burst is used, fading, game focus loss, layered glows, and moving or resizing the game window work as now.
- No window, surface or animation is left after a glow closes.
- If composition can't be set up, or its device is lost while a glow is up, the WPF glow is used instead and the log says so once.

## Open questions

- Why does a still composition glow cost `dwm.exe` more than a still WPF one? The layered style, which click-through needs, may make it blend the whole window.
- How much gain is enough to go on to step 2? To be decided with the numbers from step 1.
- How much graphics memory do full-screen pictures take, and can the haze be drawn smaller and stretched without showing?
- Does a full-screen composition window change how Windows presents the game (latency, frame pacing)? See-through windows are over it today too, so the comparison is with those.
- Can tests check the look? Windows plays the animation, so a single frame can't be asked for; the pictures and key frames can be tested instead.
