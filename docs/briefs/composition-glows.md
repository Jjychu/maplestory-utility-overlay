# Moving screen glows drawn with Windows composition

_Agreed 2027-01-01 (row of that date in decisions.md). Not built. Step 0 is done; step 1 is a prototype with two effects, and the rest depends on what it measures. First written around the Butterfly icon glow; changed the same day, when the profile showed that the screen glow is the cost._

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

- Does a composition window stay click-through with the styles alert windows use now, or does it need others? To be tried first, as it could stop the whole idea.
- How much gain is enough to go on to step 2? To be decided with the numbers from step 1.
- How much graphics memory do full-screen pictures take, and can the haze be drawn smaller and stretched without showing?
- Does a full-screen composition window change how Windows presents the game (latency, frame pacing)? See-through windows are over it today too, so the comparison is with those.
- Can tests check the look? Windows plays the animation, so a single frame can't be asked for; the pictures and key frames can be tested instead.
