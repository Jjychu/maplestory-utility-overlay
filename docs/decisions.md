# Decisions & Status

## Status

- **Built:** T1 solution skeleton: `MapleOverlay.sln` with App, Core, Capture, Vision, Calibration, Features and one test project each (plus `tests/MapleOverlay.TestSupport`); Core contracts (`IFeatureModule`, `IModuleContext`, `IDetector`, `CapturedFrame`, detector events, UI-thread `EventBus`, `IClock`, calibration requirements); App `ModuleRegistry` with a no-op `Sample` module and an empty window; architecture tests; Windows CI; single-file publish profile. No capture, overlay or detection yet. Golden screenshots for detector tests are in `tests/fixtures/screenshots/` (15 frames at 720p and 1440p; see its README).
  - T6: calibration profile model and store (`CalibrationProfile`, `IconTemplate`, per resolution + UI scale), requirement merging from enabled modules, hand-written dev profiles in `dev/calibration-profiles/` and the crop tool `tools/MapleOverlay.DevProfileTool`.
- **In progress:** nothing.
- **Next:** wave 1 of [roadmap.md](roadmap.md): T2 capture, T3 overlay window + tray, T4 settings store, T6 calibration profile + dev profile, T8 Fatal module, T13 release pipeline. First milestone: Fatal tracker working in game (T9); then the skill notifier, then the rebuff reminder.

## Decisions

| Date | Decision | Why | Alternatives rejected |
|------|----------|-----|-----------------------|
| 2026-12-10 | Target GMS on PC, Windows only | That's what the maintainer and the intended users play | MapleStory M, KMS, private servers, Mac/Linux |
| 2026-12-10 | Built for other players to install, not just personal use | Wider usefulness; also a resume project | Personal-only tool |
| 2026-12-10 | Read the screen only (buff bar, quickslots); never read memory, inject, or send input | Stay clear of anti-cheat and Nexon's ToS | Memory reading, DLL injection, packet sniffing |
| 2026-12-10 | No auto key presses or macros | Same as above; it's an information tool, not a bot | Auto-rebuff, macro features |
| 2026-12-10 | Plugin-style architecture: each utility is an independent feature module | Must be easy to add features later | One monolithic app |
| 2026-12-10 | Feature priority: Fatal tracker, then skill notifier, then rebuff reminder | Rebuff is lower priority and still being designed | — |
| 2026-12-10 | Fatal timer: next trigger is 30 s after the start of the previous trigger | How the Fatal node works | — |
| 2026-12-10 | Skill notifier: players pick skills from their quickslots to watch | Lets players choose what matters to them | Only mirroring the in-game notifier |
| 2026-12-10 | Stack: C# / .NET 8 + WPF | Clean click-through overlay windows, fast capture, single-file .exe with fewer antivirus false positives | Python + PySide6 (large bundle, PyInstaller AV flags), Tauri (capture/matching in Rust) |
| 2026-12-10 | Skill notifier offers both a banner+sound and a screen flash, usable separately or together | Players differ in what catches their eye | Single fixed alert style |
| 2026-12-10 | Skill ready = bright white flash on the quickslot icon | That's how the game signals cooldown end on the icon | Reading the in-game notifier banner |
| 2026-12-10 | Rebuff: detect a watched buff disappearing mid boss fight; player sets warn-before seconds per buff | Only a few buffs need it; timing differs per player | Fixed warning time; tracking every buff |
| 2026-12-10 | Fatal's 30 s timer is the same for all classes and node levels | Confirmed by the maintainer | Per-class/per-level timers |
| 2026-12-10 | Support any resolution/UI scale via player calibration (draw boxes for regions, icon size and watched icons) | Templates captured from the player's own screen match their scale | Shipping fixed icon sets per resolution |
| 2026-12-10 | Distribute through GitHub Releases; app prompts for updates instead of updating silently | Free, public, and players stay in control | Silent auto-update; third-party hosting |
| 2026-12-10 | A boss fight is detected by the boss HP bar being on screen | Visible, reliable screen cue; no manual toggle needed | Manual toggle/hotkey |
| 2026-12-10 | MIT license | Simple and permissive; lets others use, fork and contribute; common for portfolio projects | GPL-3.0, no license (default copyright would bar others from legally using or modifying it) |
| 2026-12-10 | Rebuff warning reads the remaining-time countdown shown on the buff icon | Accurate even when durations vary (gear, links, extensions); no setup for the player | Player enters each buff's duration |
| 2026-12-10 | Keep personal information (names, emails, locations, time zones) out of anything public in the repo | The repo is public | — |
| 2026-12-10 | Shared infrastructure (App, Core, Capture, Vision, Calibration) as separate projects; all features in one `Features` project, one folder per feature | Simple for a solo project while keeping infrastructure boundaries; features can only see Core | One project per feature (more .csproj files), everything in one project (no boundaries) |
| 2026-12-10 | Enforce "features don't reference each other" with an architecture test | Keeps the no-coupling rule without one project per feature | Relying on convention only |
| 2026-12-10 | Feature modules are compiled in and registered at startup; ship as a single-file .exe | Fewer antivirus flags, no loading of unknown DLLs, third-party plugins aren't a goal | Runtime plugin DLLs loaded from a folder |
| 2026-12-10 | Modules declare the calibration regions/icons they need; the wizard builds steps from enabled modules | New features don't require editing the calibration wizard | Hard-coded calibration steps |
| 2026-12-10 | Shared detectors publish events that modules subscribe to; a feature may ship its own detector | Each region is scanned once per frame; new screen areas don't need core changes | Each module scans the screen itself |
| 2026-12-10 | Name the solution and namespaces `MapleOverlay` | Short and describes the app | — |
| 2026-12-10 | Capture and detection run on a background thread; Core delivers module events on the UI thread | Modules can update WPF widgets directly and can't hit cross-thread crashes; event volume is tiny | Each module marshals to the UI thread itself |
| 2026-12-10 | Break the build into 16 PR-sized tasks in waves (docs/roadmap.md), each delegable to its own chat | Lets independent work run in parallel with clear dependencies | One long build thread; feature-by-feature without shared infrastructure first |
| 2026-12-10 | Use a hand-made dev calibration profile until the wizard exists | Detectors and Fatal can be built in parallel with the wizard | Building the wizard first and blocking detector work on it |
| 2026-12-10 | Detector tests use golden screenshots from the maintainer as fixtures, at 2+ resolutions/UI scales where possible | Proves detection works across scales without shipping images | Synthetic images only; no detector tests |
| 2026-12-10 | GitHub Actions on Windows is the build/test gate; capture, overlay and wiring are also tested by hand in game | Cloud chats run on Linux and can't run WPF or capture | Linux-only CI |
| 2026-12-11 | Golden screenshots are full-size lossless PNG game screenshots in `tests/fixtures/screenshots/`, with names, guild tags, other players' names and chat blurred | Detectors see native pixels; blurring keeps personal info out of the public repo | Frames from screen recordings (the first recordings were downscaled to half size and chroma-subsampled) |
| 2026-12-11 | Calibration includes an optional buff favorites region; buff detection searches it as well as the main buff bar | Players can pin buffs (Fatal included) to a movable favorites panel, where they show instead of the main bar | Main buff bar only (would miss Fatal for players who use favorites); requiring players to unpin buffs |
| 2026-12-10 | Core, Vision and Calibration target plain `net8.0`; Capture, Features and App target `net8.0-windows` (Features and App use WPF). `IFeatureModule.CreateWidget()`/`CreateSettingsView()` return `object?` (a WPF `UIElement` or null) | Keeps Core free of WPF so contracts and detector logic build and test on Linux (cloud chats); only the App and Features need WPF | Core referencing WPF and returning `UIElement` (Core tests would need Windows) |
| 2026-12-10 | The event bus delivers through an `IUiDispatcher` (`SynchronizationContext` in the app, a manual queue in tests); handlers subscribe by exact event type; a throwing handler is reported and doesn't stop the others; disposing a subscription also drops events already queued for it | Core stays WPF-free and the UI-thread rule is testable; one bad module can't break the rest | WPF `Dispatcher` inside Core; polymorphic (base-type) subscriptions |
| 2026-12-10 | `IClock.Now` is a monotonic `TimeSpan` used for timers and event timestamps; `UtcNow` is for display only | Timers must not jump when the system clock changes | `DateTime.Now`-only clock |
| 2026-12-10 | `IDetector.Process` takes a Core `CapturedFrame` (32-bit BGRA, width/height/stride, timestamp) and publishes to `IEventPublisher` | `IDetector` lives in Core, so its frame type must too; BGRA is what Windows Graphics Capture produces. T2 may extend it | Detectors depending on Capture or OpenCvSharp types |
| 2026-12-10 | Calibration regions are identified by string ids with `KnownRegions` constants (`buff-bar`, `buff-favorites`, `quickslots`, `boss-hp-bar`); an icon requirement must name regions declared alongside it | A feature with its own detector can add a region without editing Core | An enum of regions in Core |
| 2026-12-10 | Module ids are lowercase letters, digits and single hyphens, unique, checked by `ModuleRegistry`; modules start in registration order and stop in reverse | Ids key the settings file, so they must be stable and safe | Free-form ids |
| 2026-12-10 | A no-op `Features/Sample` module is registered in the app | Shows the "one folder + one line" pattern and gives the registry and architecture tests a real module | Putting the sample in App (outside the Features rules) |
| 2026-12-10 | Shared test helpers (`FakeClock`, `ManualUiDispatcher`, architecture rules) live in `tests/MapleOverlay.TestSupport`, referenced only by test projects; each test project checks its project's dependency rules with NetArchTest | Feature tests (T8+) reuse the same fakes; test code never ships | Fakes inside Core; copying fakes per test project |
| 2026-12-10 | The architecture test treats each child namespace of `MapleOverlay.Features` as a feature and fails if one depends on another; it is self-tested against fixture namespaces | Proves the rule really catches coupling, not just that it passes today | Checking only project references |
| 2026-12-10 | xUnit for tests; central package versions (`Directory.Packages.props`); `global.json` pins the .NET 8 SDK (latest feature band) | Common, simple defaults; one place to bump versions | MSTest/NUnit; per-project versions |
| 2026-12-10 | Publish as a self-contained, compressed, single-file `win-x64` exe via the `win-x64` publish profile; PDBs embedded; CI fails if publish produces more than `MapleOverlay.exe` | Players need no .NET install and get one file | Framework-dependent exe (players must install .NET 8 Desktop Runtime) |
| 2026-12-10 | Calibration profiles are keyed by client-area size + a UI-scale label (e.g. `1280x720_default`); rectangles are stored as integer pixels relative to the client area's top-left | A profile only applies at one resolution and scale, so pixels are exact and easy to hand-edit; a label records the in-game option rather than a guessed factor | Fractions of the client size (lossy, hard to hand-edit); numeric scale factor |
| 2026-12-10 | A profile is a folder: `profile.json` (schema version, client size, UI scale, icon size, regions by region id, templates with id/name/search regions/source rect/image file) plus one PNG per template; stored under `%AppData%/MapleOverlay/calibration/<key>/`, root injectable; saves go to a temp folder and are swapped in | Readable, diffable, hand-editable; images stay lossless; a failed save keeps the old profile; tests never touch AppData | Templates embedded as base64 in JSON; one JSON file for all profiles |
| 2026-12-10 | Templates keep their `sourceRect`; a hand-written definition (the profile JSON without images) plus a screenshot fully defines a profile | The dev profile tool and the wizard (T12) both build profiles by cropping boxes from a screenshot | Hand-cropping PNGs in an image editor |
| 2026-12-10 | PNG I/O via StbImageSharp + StbImageWriteSharp (public domain, pure managed) in Calibration | Works on Linux so Calibration tests stay cross-platform; tiny; no native binaries or license terms | ImageSharp (split license), System.Drawing (Windows-only), OpenCvSharp (native runtime per OS) |
| 2026-12-10 | Requirements from enabled modules are merged by `CalibrationRequirementsCollector`: a shared region is required if any module requires it; a shared icon is searched in the union of regions; first-seen order and names win. `CalibrationProfile.FindGaps` lists required regions/icons a profile lacks | The wizard asks for each region/icon once; the app can tell when to prompt for recalibration. No Core change needed | Wizard reading module requirements directly; Core-side merging |
| 2026-12-10 | Dev profiles live in `dev/calibration-profiles/` (720p `default`, 1440p `ideal`, each with a `fatal` template) and are built by `tools/MapleOverlay.DevProfileTool`; output goes to `artifacts/dev-profiles` (git-ignored) or, with `--install`, AppData; tests rebuild them from the golden screenshots | Detectors and Fatal can be built before the wizard; CI catches wrong coordinates; nothing dev-only ships | Committing generated profile folders; dev profiles inside the App project |
| 2026-12-11 | UI-scale labels match the game's three UI size options: default, default-filtered, ideal; the 1440p golden screenshots are ideal ratio | Confirmed by the maintainer; labels should match what players see in game | Made-up size names (e.g. "large") |

## Known issues

- None currently.

## Gotchas

- Overlays generally don't draw over exclusive fullscreen games; players will likely need windowed or borderless mode *(inferred)*.
- Fatal's 30 s timer counts from the start of the previous trigger, not from when the buff ends.
- The game's optional "flash during the last 5 s of cooldown" setting also makes quickslot icons flash, but dimmer than the ready flash. The skill detector must use a brightness threshold that tells them apart.
- Reading the buff icon's countdown means recognizing small digits on the icon; this may need digit templates captured during calibration or OCR *(inferred)*.
- Calibration templates are tied to the player's resolution, UI scale and quickslot layout; changing any of them means recalibrating.
- At 720p all three UI size options (default, default-filtered, ideal) render the same, so switching between them at 720p shouldn't need recalibration (relevant to the recalibration prompt in T12).
- Measured on the golden screenshots: the white ready flash peaks around 230–250 mean grey per icon, while the last-5 s blink only moves between about 60 and 100. The full table is in `tests/fixtures/screenshots/README.md`.
- Screen recordings make poor fixtures unless OBS's base and output resolution match the game and the color format is RGB; plain PNG screenshots are simpler.
- The Fatal icon darkens from the bottom up while active. Golden screenshot 09 (1440p) caught the main buff bar icon partway through, so it looks darker than the fresh icon in screenshot 08 (mean grey difference ~30, versus ~6 between two fresh captures and ~80 where Fatal is absent). The 1440p dev profile is correctly built from the undarkened icon in screenshot 08; templates must be captured from a fresh, undarkened icon.

## Open questions

- Packaging: portable .zip vs installer, and whether to code-sign (unsigned builds trigger a Windows SmartScreen warning). Recommendation: portable .zip on GitHub Releases, unsigned at first with SHA-256 checksums published, and apply to SignPath Foundation (free signing for open-source projects) or use Azure Artifact Signing once there are users. *(not decided)*
- Should calibration offer an "auto-detect" assist, or be fully manual?
