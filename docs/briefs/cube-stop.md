> **Dropped 2026-12-15:** no longer needed; nothing of this was merged. Kept for reference.

# Cube stop and Flame stop

- **Goal:** while the player rolls potentials with a cube, or bonus stats with a flame, read each result from the screen. When it matches one of the player's goals, alert them and cover the game so the next roll isn't clicked by accident. Cube stop and Flame stop are two modules.
- **Approach:**
  - The feature already exists, finished and tested, in the maintainer's separate private build. It is brought over by copying its own files and re-applying its few shared edits by hand on current `main`, not by merging or cherry-picking (the histories have diverged and the private build also holds features that stay out).
  - The potential window and the bonus stat window are read from the captured frames by two detectors in `Vision`. Line text is matched against embedded tables of the game's potential, combat power and flame lines (`cube-text.txt`, `combat-power-text.txt`, `flame-text.txt`).
  - While one of those windows is up, the pipeline gives frames to its detector alone (through a new `IScreenHolder` in Core), and to every other detector once a second, so the stop comes as fast as it can.
  - The cover is a topmost window over the game that takes the mouse but never the keyboard focus, with its dismiss button at the top, far from the game's own Reset button. It sends nothing to the game.
  - Cube/Flame detectors are loaded by the existing detector loader behind the modules' enabled switches; the private build does this inside a Warner-specific loader, which is reworked here so nothing refers to the Warner.
- **Scope:**
  - In: `Features/CubeStop` (both modules, rules, settings views); `Vision/CubeStop` (detectors, text readers, UI scaling, the three embedded tables); `Core/CubeStop.cs`, `FlameStop.cs`, `RollLatch.cs`, `IScreenHolder`; `App/CubeStop` (the cover); the pipeline holder logic; module registration; the cover hosts in `App.xaml.cs`; the Cube/Flame tests and fixtures (`tests/fixtures/cube`, `flame`); spec, decisions, manual-test checklist. Both modules go on the settings window's side list underneath the current features, off by default.
  - Out: the farming warner and everything in `Vision/Warner`; `IStoppableAlarm` and the quick menu's "Stop alarm" entry; `IconRequirement.IsOptional`; the private build's own name, data folder and disabled update check. None of these are needed by Cube/Flame, and the public app keeps its own name, folder and update check.
- **Likely files:** the lists under Scope; `Modules/ModuleRegistrations.cs`; `Pipeline/DetectionPipeline.cs`, `DetectorLoading.cs`, `LivePipeline.cs`; `Features.csproj` (`InternalsVisibleTo` for tests); `Vision.csproj` (embedded tables); `docs/spec.md`; `docs/decisions.md`; `docs/manual-tests/live-pipeline.md`.
- **Acceptance criteria:**
  - `dotnet build` and `dotnet test` pass on Linux (Core, Vision, Calibration) and on Windows CI (everything), including the architecture tests: Cube/Flame refers to Core only and to no other feature.
  - The public app still calls itself MapleOverlay, keeps `%AppData%/MapleOverlay` and its update check, and nothing from the private build's name or Warner code is present.
  - Both modules appear under the existing features, off by default; switching one on and off reloads the detectors as in the private build.
  - A matching roll shows the alert and the cover; the cover blocks clicks on the game, never takes the keyboard, and can be dismissed from its top button.
  - No other detector falls behind by more than a second while a cube or flame window is up, and all read again once it closes.
  - Fixtures carry no personal information (checked by the maintainer; they are expected to be fine).
  - Status in `decisions.md` says built, not checked in game, until the in-game check is done.
- **Open questions (answered, 2026-12-15):**
  - The cover takes the mouse: accepted. It blocks the player's own clicks over the game and sends no input, so it stays inside "screen-reading only".
  - The fixture screenshots are fine to publish.
  - `IsOptional` and `IStoppableAlarm` are only for the Warner and stay out.
  - The two modules sit under the current features on the settings window's side list.
