# Roadmap: build tasks

_Agreed 2026-12-10._ Each task is one PR, sized for one chat/thread. To start one, paste the **common preamble** plus the task's prompt into a new thread. Mark tasks done in the Status section of `decisions.md`.

## Development-only aids

- **Dev calibration profile:** a calibration profile written by hand from a screenshot (box coordinates typed in, templates cropped by script). It lets detectors and features be built before the calibration wizard exists. Never shipped; players always calibrate through the wizard.
- **Golden screenshots:** real game captures from the maintainer, committed under `tests/`, used only as test fixtures so CI can check the detectors. Captured at two or more resolutions/UI scales where possible. Never shipped.
- **Testing:** cloud chats run on Linux and can't run WPF or screen capture. GitHub Actions on Windows is the pass/fail check; capture, overlay and wiring tasks are also tested by hand in the game.

## Common preamble (paste at the top of every task prompt)

> Follow CLAUDE.md: pull latest `main` and read `docs/spec.md`, `docs/decisions.md` and `docs/briefs/` before starting. Implement only the task below as one PR. Stay inside the listed projects/folders; don't couple features to each other. Screen-reading only. Add unit tests, update `docs/decisions.md` (Status + a dated Decisions row for any choice you make) and the setup/run/test commands in CLAUDE.md if they change. If something in the task conflicts with the docs, stop and ask.

## Dependency graph

```
T1 Skeleton
 ├─ T2 Capture ───────────────┐
 ├─ T3 Overlay window + tray  │
 ├─ T4 Settings store         │
 ├─ T5 Alert services (needs T3)
 ├─ T6 Calibration profile + dev profile
 │    └─ T7 Buff bar detector ─┤
 ├─ T8 Fatal module (fake events) 
 │                             └─ T9 Live pipeline wiring (T2,T3,T7,T8)  ← first playable milestone
 ├─ T10 Quickslot ready-flash detector (needs T6)
 │    └─ T11 Skill notifier module (needs T5, T10)
 ├─ T12 Calibration wizard UI (needs T2, T6)
 ├─ T13 Release pipeline + update check
 ├─ T14 Boss HP bar detector (needs T6)
 ├─ T15 Buff timer digit reader (needs T7)
 └─ T16 Rebuff module (needs T14, T15, T5)
```

## Waves (what can run in parallel)

| Wave | Tasks | Notes |
|------|-------|-------|
| 0 | T1 | Everything else depends on it. Run alone. |
| 1 | T2, T3, T4, T6, T8, T13 | All independent once the skeleton exists. |
| 2 | T5, T7, T10, T12 | T5 needs T3; T7/T10 need T6; T12 needs T2+T6. |
| 3 | T9, T11 | T9 = Fatal works in the real game (first milestone). |
| 4 | T14, T15, then T16 | Rebuff, lower priority. |

## Tasks

### T1. Solution skeleton and module contracts
Create `MapleOverlay.sln` with the projects from `docs/briefs/solution-structure.md` (App, Core, Capture, Vision, Calibration, Features + one test project each). In Core: `IFeatureModule`, `IModuleContext`, `IDetector`, the event types (`BuffAppeared`, `BuffDisappeared`, `BuffTimerRead`, `SkillReady`, `BossFightStarted`, `BossFightEnded`), an event bus that delivers on the UI thread, `IClock` with a fake for tests, and calibration-requirement declarations. In App: `ModuleRegistry` with a no-op sample module, plus an empty WPF window. Add the NetArchTest architecture test, a GitHub Actions workflow on `windows-latest` that builds and runs tests, single-file publish settings, and the build/test commands in CLAUDE.md. No real capture, overlay or detection yet.

### T2. Capture service
In `MapleOverlay.Capture`: find the MapleStory window (by process/window class, handle restart and minimize), capture frames with Windows Graphics Capture at a configurable rate on a background thread, expose frames to consumers, and handle the window moving/resizing. Include a file-based frame source (folder of PNGs) for tests and offline dev. No detection.

### T3. Overlay window and tray
In `MapleOverlay.App`: transparent, always-on-top, click-through WPF window that never takes focus and tracks the game window's position/size (use a stub window-tracker interface until T2 lands). Hosts module widgets at saved positions; an "edit layout" mode (toggled from the tray) makes it clickable so widgets can be dragged. Tray icon with Enable/Disable per module, Edit layout, Settings, Quit.

### T4. Settings store
JSON settings in `%AppData%/MapleOverlay/settings.json`: global options plus one section per module keyed by module `Id`, exposed through `IModuleContext`. Atomic writes, tolerate missing/corrupt file (back it up, start fresh), schema version field. Settings shell window in App that hosts each module's `CreateSettingsView()`.

### T5. Alert services (needs T3)
Shared services in Core/App behind interfaces on `IModuleContext`: banner (styled like the in-game notifier, placement configurable), full-screen flash (Kanna-skip-like, brief, click-through), and sound (bundled default + custom file, volume). Must not steal focus. Add a "test alerts" button in settings.

### T6. Calibration profile model and dev profile
In `MapleOverlay.Calibration`: `CalibrationProfile` and `IconTemplate` per spec data model, save/load per resolution+UI scale, regions stored relative to the game client area. Collect calibration requirements from enabled modules. Add a hand-editable dev profile + tool/script that crops templates from a screenshot by coordinates, so detectors and features can be built before the wizard (T12).

### T7. Buff bar detector (needs T6)
In `MapleOverlay.Vision`: template-match the profile's buff icon templates inside the buff bar region and, if calibrated, the buff favorites region each frame (present if found in either); publish `BuffAppeared`/`BuffDisappeared` with debounce so a single missed frame doesn't flicker. Golden-screenshot tests (buff present, absent, partially covered). Keep CPU low: search only the region, grayscale, cached templates.

### T8. Fatal tracker module (logic + widget, fake events)
In `Features/Fatal`: declare its calibration needs (buff bar, optional buff favorites region, Fatal icon). On Fatal `BuffAppeared`, record trigger start; show the Fatal icon with a countdown to next trigger (last start + 30 s); reset on each new trigger; hide when the buff stops showing up. Widget + settings view (enable, size, optional sound at 0). Unit-test timing with the fake clock and fake events only; no detector dependency.

### T9. Live pipeline wiring (needs T2, T3, T7, T8) — milestone: Fatal works in game
In App: wire Capture → detectors → event bus → modules → overlay, start/stop with the tray, pause detection when the game window is minimized or missing. Add a debug view (toggle) showing the capture region boxes and detector hits. Manual test checklist in the PR.

### T10. Quickslot ready-flash detector (needs T6)
In `MapleOverlay.Vision`: for each watched quickslot cell, track brightness over time and publish `SkillReady` on the bright white ready flash, while ignoring the dimmer "last 5 s" flash. Threshold calibrated from the player's own captures, with a config override. Golden-frame-sequence tests covering both flash types.

### T11. Skill notifier module (needs T5, T10)
In `Features/SkillNotifier`: player picks watched skills from quickslots; on `SkillReady` fire banner+sound and/or screen flash per skill. Settings view to choose skills and alert style. Unit tests with fake events.

### T12. Calibration wizard UI (needs T2, T6)
Wizard that grabs a screenshot of the game, then walks the player through drawing boxes: one step per region/icon required by enabled modules, plus the icon-size box. Saves a `CalibrationProfile`; prompts to recalibrate when resolution changes. Replaces the dev profile flow for players.

### T13. Release pipeline and update check
GitHub Actions workflow on tag: publish single-file `.exe`, zip it, publish SHA-256 checksums, create a GitHub Release. In App: on launch, check GitHub Releases for a newer version and prompt (never silent). Settings toggle to turn the check off.

### T14. Boss HP bar detector (needs T6)
**Built 2026-12-16** (not checked in game). Designed 2026-12-16 in [briefs/boss-fight-detection.md](briefs/boss-fight-detection.md), which supersedes this: no calibrated region (the bar is searched for at the top of the screen by its portrait frame and HP % number), and it adds "only during boss fights" switches to the skill notifier. Publish `BossFightStarted`/`BossFightEnded` with debounce (phase changes: black screen, cutscene, new bar; brief disappearances). Golden-screenshot tests.

### T15. Buff timer digit reader (needs T7)
**Done 2026-12-13** (glyph shapes in code; see decisions.md). Read the remaining-time countdown on a buff icon and publish `BuffTimerRead`. Decide digit templates captured at calibration vs OCR and record the decision. Golden tests across a range of values.

### T16. Rebuff reminder module (needs T5, T14, T15)
In `Features/Rebuff`: player picks watched buffs and warn-before seconds per buff. During a boss fight, warn when a watched buff's timer falls under its threshold or the buff disappears. Uses shared alerts. Unit tests with fake events and clock.

### T17. Summon timers module (needs T15, T5)
Added 2026-12-13. In `Features/Summons`, per [briefs/summon-timers.md](briefs/summon-timers.md). Built 2026-12-13; the in-game check is left ([manual-tests/live-pipeline.md](manual-tests/live-pipeline.md)).

## Future ideas (not scheduled)

### Per-character settings (skill notifier)
**Agreed 2026-12-12, now a Feature Brief:** [briefs/characters-and-slot-skills.md](briefs/characters-and-slot-skills.md) (manual switching first, slot-based skills, computed layout). The original note follows.

Today settings and calibration are global (calibration is per client size + UI size). Players with several characters need different watched skills, and the same class can still have different keybinds, so the set is per character, not per class. Little else differs: keep everything global (Fatal, alerts, layout, calibration) and add a per-character set that only holds the skill notifier's watched skills and their per-skill options (alert style, glow style, colour). The player picks the active set manually at first. Later, detect a log-in to a different character by reading the character name, which the game always shows at the bottom left of the screen (screen-reading only, like the other detectors; a calibrated name region plus a template or letter reader), and switch the set automatically, with a prompt to create a set when the name is new. Other modules can opt in to per-character data later if they need it. Open questions: where sets are stored (a section in the settings file keyed by set id; character names are personal data: keep them local, never in the repo, logs or bug reports), whether a new character can start as a copy of an existing set, and what happens while the name can't be read (keep the last set).
