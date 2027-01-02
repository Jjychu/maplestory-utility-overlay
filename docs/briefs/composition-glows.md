# Moving screen glows drawn with Windows composition

_Agreed 2027-01-01 (row of that date in decisions.md). Step 0 is done. Step 1 is a prototype with two effects: Corner blooms and a rebuilt Sandstorm, both built and measured alone (see Results). Both were tried in game, Sandstorm's look is approved, and they are measured together: step 1 is done. In step 2 the nine other glows made of moving pictures are moved over too (2027-01-02), not yet tried in game. The ones drawn again every frame are left. First written around the Butterfly icon glow; changed the same day, when the profile showed that the screen glow is the cost._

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
  3. Icon glows. **Done** for the styles in use, see Scope.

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

**In game (2027-01-01):** two boss fights with Edges, Corner blooms and Sandstorm on the burst. The maintainer found the game's frame rate fine (no numbers noted) and approved the rebuilt Sandstorm's look. The log has no errors and no fallback to WPF, and each burst ended the glow.

**Both together, repeating** (2027-01-02, the overlay running too, median of 3 rounds): with WPF the app 42.9 and `dwm.exe` 28.4, graphics card 12.6 + 7.3; with composition the app 0.9 and `dwm.exe` 44.0, graphics card 0 + 21.1. So about 26 points of a core less in all, for about the same graphics card use.

**The other glows made of moving pictures** (2027-01-02, same way). CPU as app + `dwm.exe`, graphics card as both together, and the UI thread's time to open one:

| | CPU, WPF | CPU, composition | Graphics card, WPF | Graphics card, composition | Open, WPF | Open, composition |
|---|---|---|---|---|---|---|
| Nothing | | 0.3 + 21.3 and 0.9 + 35.5 | | 1.5 and 1.4 | | |
| Rain | 14.9 + 30.6 | 1.0 + 45.3 | 11.5 | 1.6 | 88 ms | 17 ms |
| Embers | 20.1 + 33.7 | 0.9 + 33.7 | 11.4 | 2.6 | 88 ms | 19 ms |
| Aurora | 12.2 + 26.1 | 0.9 + 43.7 | 10.4 | 1.0 | 84 ms | 16 ms |
| Sparkle edge | 12.9 + 28.7 | 0.9 + 39.6 | 13.4 | 1.2 | 88 ms | 20 ms |
| Scanline | 4.9 + 34.3 | 2.0 + 33.7 | 4.2 | 2.1 | 89 ms | 15 ms |
| Petal fall | 20.2 + 25.0 | 2.2 + 45.5 | 11.8 | 2.0 | 103 ms | 19 ms |
| Fireflies | 15.1 + 34.9 | 2.0 + 36.2 | 11.6 | 2.7 | 85 ms | 19 ms |
| Fireworks | 17.6 + 31.2 | 1.7 + 34.3 | 11.9 | 1.9 | 78 ms | 15 ms |
| Cinema bars | 5.2 + 32.5 | 1.0 + 34.3 | 5.1 | 1.0 | 88 ms | 6 ms |

- **CPU in all:** clearly less for Embers, Fireflies and Fireworks (12 to 19 points). For the others the two are within what `dwm.exe` swings by itself (the two "nothing" scenes are 14 apart); Aurora came out 6 higher, Petal fall 2 and Rain 1.
- **The graphics card does much less for all nine, and they open about five times as fast.** That is why all nine are moved.
- **Each part fades on its own.** One group over the whole screen took Rain from 2.4% to 9.4% of the graphics card. Where parts overlap at part strength the glow is a little different from WPF's (by eye not to be seen; Aurora, the most overlapping, is at most 9 of 255 apart).
- **Looks:** the same numbers, places, sizes, speeds and phases, compared on screen. **Fireworks** is 8 pictures of a whole burst instead of 128 rays: its rays are thinner in the first tenth or two of a second.
- **The graphics device is made when the app starts** (`FlashService.WarmUp`), once the UI thread is idle: about 0.5 s in a test process, after which the first glow took 21 ms to open.
- **Measured on a 164 Hz screen.** Windows moves the parts at the screen's own rate (WPF's are kept to 20 a second), so `dwm.exe` probably takes less on a 60 Hz one. Not measured for these; for icon glows it does (see below).
- **Display scaling:** sizes are in WPF's units, so the parts are as large as WPF's above 100% too. Not tried at another scaling.
- **Not checked:** each of the nine in a fight (the maintainer's own setup looked right in one on 2027-01-02, styles not noted), and the game's frame rate with them.

**The moving glows that WPF still draws** (`GlowCostBenchmark.Drawn`, 2027-01-02, the game running, the overlay closed, median of 3 rounds). App CPU in percent of one core and the app's graphics card use; `dwm.exe` was within 10 points of nothing for all, and each took 70-100 ms to open:

| Once up | App CPU | Graphics card, app |
|---|---|---|
| Bloom | 27.5 | 7.1 |
| Raven flock | 24.8 | 23.9 |
| Constellation drift | 24.3 | 7.9 |
| Chaos claws | 22.3 | 18.5 |
| Talisman burst | 21.1 | 16.1 |
| Talisman burn | 19.6 | 2.5 |
| Last second | 19.3 | 3.4 |
| Spell circle | 17.6 | 4.2 |
| **Diamond dust** | 17.2 | **81.1** |
| Petal gust | 16.0 | 6.2 |
| Collapsing star | 15.9 | 5.0 |
| Blade flurry | 15.7 | 7.5 |
| Mist | 14.9 | 6.4 |
| Chaos burst | 12.4 | 5.9 |
| Speed lines | 8.8 | 3.8 |

The six that draw in and then hold still (Blade cuts, Constellation, Blossom branch, Thorn briar, Bamboo grove, Gilded deco) take 21-55 for the 0.6-1.3 s they draw in, then about 1: not worth rebuilding.

**Diamond dust repaired** (2027-01-02): it was faint by a `PushOpacity` for each of its 170 specks, each a layer of its own for the graphics card. Faint by its colour instead it looks the same and takes 6.3 instead of 81.1.

**The 14 of these that are rebuilt** (`GlowCostBenchmark.Sketched`, 2027-01-02, the game and the overlay running, median of 3 rounds; "nothing" 0.8 + 25.0). Speed lines stays on WPF, as it is cheap and redrawn 12 times a second on purpose:

| | CPU, WPF | CPU, composition | Graphics card, WPF | Graphics card, composition | Open, WPF | Open, composition |
|---|---|---|---|---|---|---|
| Bloom | 27.9 + 24.8 | 0.9 + 34.0 | 11.6 | 1.8 | 82 ms | 29 ms |
| Last second | 18.8 + 31.6 | 0.8 + 33.6 | 6.2 | 4.4 | 78 ms | 79 ms |
| Chaos claws | 24.0 + 28.1 | 0.9 + 35.9 | 21.8 | 0.9 | 75 ms | 48 ms |
| Blade flurry | 16.2 + 31.6 | 0.9 + 32.7 | 11.2 | 2.5 | 80 ms | 17 ms |
| Raven flock | 25.1 + 30.7 | 0.9 + 41.7 | 26.5 | 10.9 | 79 ms | 20 ms |
| Talisman burst | 18.6 + 31.6 | 0.8 + 36.5 | 12.7 | 4.3 | 80 ms | 129 ms |
| Chaos burst | 15.6 + 25.3 | 0.8 + 29.2 | 8.5 | 3.1 | 77 ms | 94 ms |
| Talisman burn | 15.7 + 23.9 | 0.8 + 29.2 | 4.0 | 4.2 | 72 ms | 175 ms |
| Constellation drift | 25.6 + 24.8 | 0.9 + 42.7 | 11.9 | 2.6 | 77 ms | 37 ms |
| Spell circle | 16.6 + 23.8 | 0.8 + 36.6 | 7.7 | 6.2 | 81 ms | 82 ms |
| Mist | 15.2 + 26.8 | 0.9 + 39.0 | 10.8 | 0.7 | 78 ms | 30 ms |
| Collapsing star | 15.3 + 24.8 | 0.9 + 39.0 | 9.2 | 2.3 | 78 ms | 81 ms |
| Petal gust | 16.2 + 25.4 | 0.8 + 40.9 | 10.4 | 2.3 | 79 ms | 24 ms |
| Diamond dust (after its repair; a later run) | 17.4 + 27.2 | 0.9 + 42.4 | 10.6 | 1.7 | 82 ms | 51 ms |

- **How:** each look's own formulas are sampled into key frames (`CompositionParts.Play`), with one only where the way bends; the ones that build up and burst play one round of it over and over.
- **CPU in all:** 7 to 18 points less for the first nine rows, about the same for the rest. Those move at the screen's rate instead of 20 pictures a second for the same cost.
- **A group of parts that fades as one costs the graphics card a lot, also when it is small:** Diamond dust in 32 small fading clumps took 16.5, as single parts 1.7.
- **The two talismans and Chaos burst open slower than with WPF** (up to 0.1 s more on the UI thread), as all their pictures are drawn first.
- **What looks different:** Constellation drift's chain sways as one; Mist slides and doesn't change shape; Talisman burst breaks into 40 shards instead of 80; the claws have no bright picture as they land; Collapsing star's dust comes in 24 swirls; Spell circle lights up in pieces; Diamond dust has 72 stars that twinkle more often. The rest is the same by eye on pictures of the screen. The looks go round the same few seconds again where WPF's drew new random numbers.
- **Choppy on purpose saves nothing:** Bloom and Petal gust held still between 12 or 20 steps a second cost the same as at the full rate (`dwm.exe` 39.4 and 45.0 at 12, 38.5 and 40.9 at the full rate). So a frame rate setting would be for the look only. One was added for that, for each layer of a screen effect: Smooth or Choppy (2027-01-02 row in decisions.md).
- **Not checked:** each of these 14 in a fight (see the nine above), and the game's frame rate with them.

**Icon glows** (2027-01-02, the game and the overlay running; `GlowCostBenchmark.Icons`, `Icons_with_a_screen_glow`, `Icon_styles`). Five at once: Clashing steel, Sparkle, Confetti burst, Shine sweep and Orbit, a window each. CPU in percent of one core, medians of 4 rounds:

| | App, WPF | App, composition | `dwm.exe`, WPF | `dwm.exe`, composition |
|---|---|---|---|---|
| First second (nothing: 2.1 + 41.2) | 37.8 | 19.5 | 52.1 | 53.4 |
| Up | 15.6 | 2.3 | 43.0 | 51.7 |
| Up, with Sandstorm by Windows (alone: 1.0 + 50.9) | 15.0 | 2.1 | 58.4 | 57.4 |

- **Opening is the gain:** five together hold the UI thread for 40-72 ms instead of 123-191.
- **The CPU gain is small:** the app saves about 13 points, and `dwm.exe` takes most of it back: 3 to 5 points less in all in most runs (14 in the one with Sandstorm above, 5 in the run before it), and `dwm.exe` swings by more than 5 by itself.
- **What `dwm.exe` takes doesn't follow the number of parts:** five Shine sweeps (one moving part each) cost it no less than five Confetti bursts (18 each). It seems to be the price of anything that moves at the screen's rate, so icon glows beside a composition screen glow add little.
- **At 60 Hz the saving is about three times as large** (the same benchmark with the main screen at 60 Hz instead of 164; a second screen stayed at 165 Hz). One run of 4 rounds at each rate:

  | Five icon glows up, app + `dwm.exe` | 164 Hz | 60 Hz |
  |---|---|---|
  | Nothing | 2.1 + 41.2 | 1.9 + 36.2 |
  | WPF | 15.6 + 43.0 | 15.9 + 39.1 |
  | Composition | 2.3 + 51.7 | 2.1 + 39.3 |
  | Saved | 4.6 | 13.6 |

  At 60 Hz `dwm.exe` takes as much with either, so the app's whole saving is kept; beside Sandstorm it is 12 points. So the refresh rate is most of why so little is saved at 164 Hz. Direct2D at a low frame rate might win back up to about 9 points there (not built or measured), for a rewrite and choppier movement: not worth it for icon glows.
- **A stand-in measured before they were built** (two halos, a rim and 12 sparks) promised more (`dwm.exe` 3 to 7 points). It also showed that one window for all five opens only about 15 ms sooner than a window each, so each keeps its own.
- **The settings preview shows the same look:** Blade flurry, Clashing steel, Vortex, Collapsing star and Spell circle are each one list of pictures and movements (`Sketches.IconLayers`), which Windows plays in game and WPF draws for the preview and the fallback, at 20 pictures a second. The other ten keep their WPF look, which the new one follows closely.
- **What looks a little different from before:** Clashing steel's sparks fly in three bundles and repeat after nine strikes. Vortex's streaks keep one bend. Spell circle is drawn in ten pieces that light up in turn instead of by a moving tip. Collapsing star's specks come in threes. Radiate's tint clears through four pictures. Patterns that repeat are already running when the glow opens.
- **Not moved:** the eleven moving styles the maintainer doesn't use (square pulses, Lock-on, Radar sweep, Scan line, Blade cuts, Constellation, Constellation drift, Speed lines, Frozen over, Chaos burst, Ink circle) and Soft glow, a still picture.

## Scope

- **In (step 1):** the composition window, uploading pictures, Corner blooms, a rebuilt Sandstorm, every option these two have now (colour, strength, speed, motion, fades, corners, repeat), the fallback, measurements, tests.
- **Out for now:** the other screen glows, banners and other overlay widgets, the detectors and the screen grab.
- **Icon glows:** the 14 moving styles the maintainer uses, and Orbit twin, which is the same code (2027-01-02, see Results). First left out, as their drawing takes only 2-3% of a core in a fight; taken up because opening them is the larger cost.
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
