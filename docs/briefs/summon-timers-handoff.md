# Handoff: summon timers (the mobbing features)

_Written 2026-12-13, after pull request 63. For the chat that builds roadmap task T17._

## Read first

`CLAUDE.md`, `docs/spec.md`, `docs/decisions.md`, then [summon-timers.md](summon-timers.md). The brief is the agreed design (behaviour, scope, acceptance criteria) and this file doesn't repeat it. This file says what already exists, what is missing and what to watch for.

## What "mobbing features" covers

Summon timers are the only mobbing feature designed: a warning before Janus, Erda Shower or a player-added class summon runs out, by banner, sound and an optional quickslot glow. An on-screen countdown and telling mobbing from bossing are out for now. Anything else needs a new brief.

## Already built

| Piece | Where | Notes |
|-------|-------|-------|
| Countdown reader | `Vision/BuffBar/CountdownReader.cs`, `CountdownGlyphs.cs` | Reads `1:56`, `35` and `116`; no calibration |
| Matching that ignores the number | `Vision/BuffBar/TemplateMatcher.cs` | Used when a template has `HasCountdown` |
| `BuffTimerRead(BuffId, Remaining, Timestamp)` | `Core/Events/DetectorEvents.cs` | Published after two equal reads, once per new value |
| Covered-view guard | `Vision/BuffBar/BuffCoverGuard.cs` | See "Traps" |
| Banner, glow, sound | `IModuleContext.Alerts` | Glow takes a tag, a length and its own tuning |
| Quickslot cells and pictures | `IModuleContext.Quickslots` | `Cell(slot)`, `CaptureCellsAsync()` |
| Per-character data | `IModuleContext.Character` | See `SkillNotifierModule.Load` and `Save` |
| Record-and-scrub for short-lived icons | Calibration wizard | Built for Fatal |

Golden screenshots 03, 08, 09 and 29 show icon timers; 29 has the all-seconds format. Nothing from the reader on has been checked in live play: **no app code marks a template as having a countdown, so `BuffTimerRead` is never published in the app today.**

## To build

1. **Mark summon templates as countdowns.** `DetectorFactory.CreateBuffBar` (`App/Pipeline/DetectorLoading.cs`) doesn't pass `hasCountdown`. The profile doesn't know which module owns an icon. Suggested: a Core interface like `IQuickslotWatcher`, where the module lists its countdown icon ids and the App passes them to the loader. Reload the detectors when the list changes.
2. **The module** (`Features/Summons`, one line in `App/Modules/ModuleRegistrations.cs`). Settle the module id before release, as it keys saved settings (suggested: `summon-timers`).
3. **Calibration requirements.** The `buff-bar` region, optional `buff-favorites`, and one icon per summon that is on. Read them live, as the skill notifier does.
   - Use fixed ids for Janus and Erda Shower, so characters share their boxes.
   - Number class summons from a counter shared by all characters and never reuse a number.
4. **Per-character settings.** Add the module id to the `CharacterStore` list in `App.xaml.cs`, or copy and delete will skip its data.
5. **Wizard hints.** The record hint is tied to the Fatal id (`CalibrationStep.FatalIconId`). Summon steps need their own.
6. **Slot picker.** `SlotPickerWindow` is in `Features/SkillNotifier`, and features can't reference each other. The brief moves it to the App behind a Core contract.
7. **Settings page.** The colour wheel and sound controls are in the skill notifier too. The architecture test counts every child namespace of `Features` as a feature, so a shared folder there would fail it. Move them the same way as the picker, or decide otherwise and record it.
8. **Docs.** Spec, the Status section and Decisions rows in `decisions.md`, and a section in `docs/manual-tests/live-pipeline.md`.

## Traps

- **Latch on the number, not on appear and disappear.** Warn when a reading is at or under the warning time and this cast hasn't warned. Re-arm when the number goes up. Detectors are rebuilt on recalibration and resize, which publishes `BuffAppeared` again, and the cover guard can delay `BuffDisappeared` by up to 30 s.
- **Readings can skip.** A covered or unreadable number publishes nothing, so compare with `<=`, never `==`. While an area is covered, a warning can come late or not at all.
- **The cover guard needs the right box size.** It does nothing if the calibrated box is a pixel or more off the icon, and it finds no outlines at 1920x1200. At 1440p Default the game draws icons 61 px wide.
- **Stop the glow** on recast, `DetectionPaused`, character switch, summon or module switched off, calibration change and module stop. `SkillNotifierModule` covers the same cases. Use a glow tag that can't collide with skill ids.
- **The 5 s floor.** The game stops showing the number after 5.
- **Cost.** An absent icon takes a full search of its areas each frame (about 2 ms per icon at 720p and 1440p, measured before countdown matching). Measure with several summons down at once.

## Suggested pull requests

1. Countdown marking, the module's alert logic with fake events, and per-character settings.
2. Wizard steps and the settings page, including the shared picker and controls.
3. Changes from the in-game check.

## Decide while building

- A summon first seen already under its warning time (detection just started): warn once, or stay quiet? Suggested: warn once.
- Whether one summon can show different icons (for example by skill level). Ask the maintainer for screenshots before assuming one template each.

## Check in game

The brief's acceptance criteria, plus: the number read in live play at the player's resolution, recast before and after the warning, a large window over the buffs around the warning time, and frame cost.
