# Feature Briefs: transition guard and automatic character switching

**Dropped 2026-12-13. Neither feature was built or is planned.** Kept as a record of the 2026-12-12 design; see [decisions.md](../decisions.md).

## 1. Ignore screen transitions and character switches

**Goal:** no false alerts, glow cancels or Fatal restarts while the HUD is changing. False glows have been seen in game.

**Approach**
- Before the detectors run, compare the quickslot cells and the buff favorites panel with the previous frames, and with a frame from about 0.5 s earlier so a slow fade is caught.
- When most cells and much of the favorites panel change together, stop feeding frames to the detectors. Without a favorites panel, use the quickslots alone.
- Resume once the picture has been stable for about 0.5 s. A quickslot cell must then be seen at rest before it can alert.
- Keep the buff state during the pause, so an active Fatal isn't counted as a new trigger. (Today the buff bar detector would report it gone and then appeared again, restarting the 30 s countdown; inferred from the code.)
- After resuming, compare the quickslot icons with those from before. Same icons: a map or channel change, so "Glow until used" glows stay. Different icons: a character switch, so they stop. This works with automatic switching off.

**Scope:** the guard and a status line in the debug view. No player setting at first.

**Likely files:** a new guard in `Vision`; `App/Pipeline/DetectionPipeline.cs` and `DetectorLoading.cs`; `Vision/Quickslot/QuickslotReadyFlashDetector.cs`; Core events.

**Acceptance criteria**
- A map change, channel change or character switch gives no alert and doesn't restart Fatal.
- A "Glow until used" glow survives a map change and stops on a character switch.
- Using several skills at once, the last-5 s blink and busy boss effects don't trigger the guard.
- In normal play, glows start and stop as fast as before. The guard's cost per frame is measured (expected under 1 ms; not yet measured).

**Known limits**
- Alerts are held while the screen settles (about 0.5 s), so a skill that flashes then is missed.
- Two characters with identical quickslot icons look like a map change: the glow stays until the skill is used or the safety limit.

**Open questions**
- Thresholds: they need recordings of a character switch, a map change and a channel change.

## 2. Switch character from the name at the bottom left

**Goal:** the right skill list loads without using a menu, for players who turn it on.

**Approach**
- A setting, off by default. Manual switching works as before.
- Match a picture of the name (no OCR). The player links each character once ("this is who's on screen"); the crop is saved on the player's PC only.
- Read the name after the guard reports the screen has settled, and once at startup.
- Switch only when the name read differs from the last name read, so a manual pick stays until the next in-game character switch and a map change doesn't undo it.
- No confident match: keep the current character.
- Start with one crop per character per resolution and UI size.

**Scope:** linking, matching and the on/off setting. No reading of level or class, and no automatic character creation.

**Likely files:** a new matcher in `Vision`; `Calibration/UiLayout.cs` (where the name sits); `App/Characters/`; `App/Pipeline/`; the Characters settings.

**Acceptance criteria**
- With the setting on, switching between two linked characters changes the skill list within about 2 s of the HUD appearing.
- A manual pick survives map and channel changes.
- Levelling up doesn't break the match; an unlinked character changes nothing.
- A switch doesn't restart Fatal (detectors are rebuilt when watched skills change, so buff state must carry over).
- With the setting off, nothing reads the name.

**Open questions**
- Whether one crop can serve several resolutions.
- Needs unblurred bottom-left crops for testing; they stay out of the repo.
