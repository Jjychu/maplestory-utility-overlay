# Decisions & Status

## Status

- **Built:** no code yet. Golden screenshots for detector tests are in `tests/fixtures/screenshots/` (15 frames at 720p and 1440p; see its README).
- **In progress:** project docs (this file, spec.md, CLAUDE.md). Solution structure and module interface agreed (see briefs/solution-structure.md).
- **Next:** follow [roadmap.md](roadmap.md), starting with T1 (solution skeleton). First milestone: Fatal tracker working in game (T9); then the skill notifier, then the rebuff reminder.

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

## Known issues

- None yet (no code).

## Gotchas

- Overlays generally don't draw over exclusive fullscreen games; players will likely need windowed or borderless mode *(inferred)*.
- Fatal's 30 s timer counts from the start of the previous trigger, not from when the buff ends.
- The game's optional "flash during the last 5 s of cooldown" setting also makes quickslot icons flash, but dimmer than the ready flash. The skill detector must use a brightness threshold that tells them apart.
- Reading the buff icon's countdown means recognizing small digits on the icon; this may need digit templates captured during calibration or OCR *(inferred)*.
- Calibration templates are tied to the player's resolution, UI scale and quickslot layout; changing any of them means recalibrating.
- Measured on the golden screenshots: the white ready flash peaks around 230–250 mean grey per icon, while the last-5 s blink only moves between about 60 and 100. The full table is in `tests/fixtures/screenshots/README.md`.
- Screen recordings make poor fixtures unless OBS's base and output resolution match the game and the color format is RGB; plain PNG screenshots are simpler.

## Open questions

- Packaging: portable .zip vs installer, and whether to code-sign (unsigned builds trigger a Windows SmartScreen warning). Recommendation: portable .zip on GitHub Releases, unsigned at first with SHA-256 checksums published, and apply to SignPath Foundation (free signing for open-source projects) or use Azure Artifact Signing once there are users. *(not decided)*
- Should calibration offer an "auto-detect" assist, or be fully manual?
