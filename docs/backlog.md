# Backlog

Potential additions and problems noted for later. Nothing here is agreed, designed or being worked on; agreed features go in [spec.md](spec.md).

## Problems

| Noted | Area | Problem | Wanted | Notes |
|-------|------|---------|--------|-------|
| 2026-12-14 | Skill notifier | With the game minimized, clicking "+ Add skill" (to pick one quickslot or several) leads to multiple windows opening once the game is back up | Only one window opens | Reported by the maintainer; not yet reproduced or investigated |
| 2026-12-15 | Fatal tracker | The Fatal timer sometimes doesn't count smoothly and skips numbers | Counts down one second at a time | Reported by the maintainer; not yet reproduced or investigated |

## Potential additions

| Noted | Area | Priority | Idea | Notes |
|-------|------|----------|------|-------|
| 2026-12-14 | Skill notifier | Not set | The whole border of the screen glows as a skill alert | Today the glow is only around the skill's quickslot cell. The 2026-12-11 decision replaced a full-screen flash with that cell glow; a border glow is a different effect, but check that reasoning when designing it |
| 2026-12-14 | Calibration | Low | Capture icons once and scale them for other resolutions, with recapture as a fallback where detection is unreliable | Spot check on test screenshots: a 32 px icon scaled up scored 0.88-0.99 against the real 45-64 px ones (buff detection needs 0.75 to appear). Not tested: the real detector, darkened or covered icons, countdowns, a 61 px buff icon, scaling down |
| 2026-12-14 | Calibration | Low | Work out the boxed areas at other resolutions from the game's UI scaling rules, so a new size needs no calibration | Quickslots are already computed. Buff bar (top right) and boss HP bar (top centre) look likely but are not measured. Buff favorites can be dragged anywhere, so it may need a one-off search of the screen. Earlier decisions rejected scaling boxes before the scaling rules were measured |
| 2026-12-14 | Quick menu | Not set | Pressing a certain key on a feature's toggle opens that feature's settings | Assumed to mean the quick menu's feature toggles. Which key is not chosen |
| 2026-12-15 | Capture / Calibration | Not set | Support the game's expanded UI, where the window is dragged bigger and the game scene stays its usual size inside it, with chat, inventory and similar windows in the extra space | The app uses the whole client area as the game size, so the scale rules, the computed quickslot cells, banner placement and the saved calibration size would all be wrong. The scene's top edge always touches the top of the window; its left edge can be anywhere. Idea: a player-drawn "game area" box saved with the calibration (maybe automatic detection later). Every place that reads the window size (capture, overlay placement, layout rules, the calibration check) would use the game area instead, so only that box needs redoing when the scene moves or changes resolution; each place needs a test with a window bigger than the scene. Today the calibration question comes up while the window is still being resized, not once the player has finished (reported by the maintainer); any fix should also wait until the size stops changing. Needs a recording at a few window sizes |
| 2026-12-18 | Skill notifier | Not set | Replaces the planned "Burst sequence glow order": an option for chosen quickslot icons to glow when the burst is popped, with no order between them | The maintainer dropped the set order. Which icons glow is picked by the player; how "popped" is told (the burst button used, or the burst buff seen) is not decided |
| 2026-12-18 | Skill notifier | Not set | A second appearance per watched skill: some skills change their icon for various reasons, so a skill can hold an alternative look for the same quickslot slot | Today a skill keeps one saved picture per slot. Not decided: how the second look is captured, whether detection matches either look, and whether both share the skill's alerts |
| 2026-12-18 | Alerts / CPU | Medium | Reuse glow windows instead of creating one per glow | Measured (Release, no game): creating and showing a glow's transparent window takes 29-37 ms on the UI thread (the first one 95-335 ms) and building its content 0.1-5 ms, so a skill use that starts three or four glows and a screen glow is 150-250 ms of UI work. Idea: a small pool of hidden `AlertWindow`s moved, filled and shown again (Hide instead of Close), and the first window made at start-up. Every `Close()` of a glow in `FlashService` would change, and the looping-animation clean-up (`AlertAnimations.Stop`) must still run; needs a game check of glow stop, layered glows and focus loss Since 2026-12-22 the soft glow and the Edges and Vignette screen glows no longer open a WPF glow window (about 6 ms and 23-33 ms to start), so a pool is only worth it for the moving looks (`LiveGlowWindow`), behind `IGlowWindow` |
| 2026-12-22 | Alerts / CPU | Low | Radiate opens at the monitor's frame rate | Its white flash, clearing tint and ring fade-in (the first 0.8 s) have no frame rate limit, so on a 164 Hz screen they are redrawn far more often than the 30 a second of everything else. Holding them to 30 would save CPU at every start but is a lower frame rate, so it needs the maintainer's OK |
| 2026-12-22 | Alerts / CPU | Low | Make the moving screen glows cheaper | Orbit costs about 20 % of a core while up, Embers 18, Rain 15, Sparkle edge 13, Aurora 12, because WPF hands over the whole screen as soon as two separate parts change (2026-12-22 glow cost row). Untried idea for the one-orb Orbit: draw the tail as shapes only as big as the tail, so that one small part changes |
| 2026-12-18 | Capture / CPU | Not set | Grab spikes of 45-330 ms | Not reproduced: needs the game. Suspects, in the order the new profile will tell apart: the wait for the GPU in `Map` after a heavy game frame (a ring of staging textures, rejected on 2026-12-16 because detection would run a frame late, is the fix if so), the capture thread being kept off the CPU (it runs at below-normal priority) while the game and its anti-cheat use the cores, and the UI thread. Read the `capture.grab cpu` and `grab.readback` lines of a profiled run |

## Code review findings (2026-12-14)

From a read-only review of the whole code base. Nothing was fixed, built or run, and none of these is reproduced in the running app. **Checked** means the finding was confirmed a second time by reading the code; **Reported** means only the first review pass traced it. Paths are under `src/MapleOverlay.*` unless shown otherwise.

### Bugs to fix first

| Status | Area | Problem | Where |
|--------|------|---------|-------|
| Checked | Skill notifier | "Undo all changes" can remove every skill in the active preset after a character switch or rename with the page open: the undo starting point is saved while the list is empty | `Features/SkillNotifier/SkillNotifierSettingsView.xaml.cs` (`ShowUndo`, `RememberForUndo`) |
| Checked | Buff detection | The cover guard isn't reset when a covered buff is found again, so a later cover may not be held. This can restart Fatal's countdown | `Vision/BuffBar/BuffCoverGuard.cs` |
| Checked | Bar setup | Changing only Default/Ideal doesn't rebuild the detectors, so they keep looking at the old positions | `App/App.xaml.cs` (`ReloadWhenCellsChange`) |
| Checked | Summon timers | Renaming or deleting any character clears running summon timers | `Features/Summons/SummonTimersModule.cs` (`OnCharacterChanged`) |
| Checked | Capture | Stopping detection doesn't close the screen capture session. Reported, not checked: the first frame after resuming may be out of date | `Capture/CaptureService.cs`, `WindowsGraphicsCaptureSource.cs` |
| Checked | Fatal | If the game closes or detection restarts while the buff is showing, the countdown and sound repeat every 30 s until Fatal is seen to appear and disappear again. Wanted: the current countdown finishes, then stops unless the icon is seen again | `Features/Fatal/FatalTracker.cs` (`Update`), `FatalModule.cs` |

### Other bugs

| Status | Area | Problem | Where |
|--------|------|---------|-------|
| Reported | Summon timers | A skill notifier change that rebuilds the detectors (preset switch, skill toggle) can lose a summon's last warnings; a summon change can likewise stop "until used" glows | `Features/Summons/SummonTimersModule.cs`, `App/App.xaml.cs` |
| Reported | Summon timers | "Undo this summon's changes" stops working after a preset switch | `Features/Summons/SummonSettingsView.xaml.cs`, `SummonSettings.cs` |
| Reported | Calibration | An already open wizard doesn't gain new summon icon steps; after Retake at another size an old recording can remain and throw when scrubbed | `App/Calibration/CalibrationWizardWindow.xaml.cs` |
| Reported | Settings window | Each window opened leaves a Fatal page subscribed to the settings (leak) | `Features/Fatal/FatalSettingsView.xaml.cs` |
| Reported | Alerts | A custom sound file that fails to decode is silent instead of falling back to the built-in sound | `App/Alerts/SoundService.cs` |
| Reported | Edit layout | Stays on after the game closes, so the next launch opens in edit mode and blocks clicks until Done | `App/Overlay/OverlayController.cs`, `App.xaml.cs` |
| Reported | Dialogs | Update and calibration prompts may take focus and accept an Enter typed during play (focus not tested) | `App/Updates/UpdateCheck.cs`, `Theme/AppDialog.cs`, `Calibration/CalibrationPromptDialog.cs` |
| Reported | Admin restart | From a standard Windows account the elevated copy reads another user's settings | `App/QuickMenu/Elevation.cs` |
| Reported | UI ratio | With the game minimized, icons can resolve against the wrong ratio's profile and show as missing; the logic is duplicated in three places | `App/App.xaml.cs`, `Quickslots/QuickslotService.cs`, `Modules/ProfileTemplateImages.cs` |
| Reported | Skill notifier | A detector reload with unlucky timing can leave a "Glow until used" glow on until its limit | `App/Pipeline/PipelineController.cs` |
| Reported | Game window | A splash or launcher window matched by process name can be kept instead of the game window | `Capture/GameWindow/GameWindowTracker.cs` |
| Reported | Settings file | A duplicated key in a hand-edited `settings.json` could stop the app starting | `Core/Settings/SettingsStore.cs` |
| Reported | Logging | The detection log isn't closed on quit (last rows can be lost); window polling errors aren't logged | `App/Pipeline/LivePipeline.cs`, `Capture/GameWindow/GameWindowTracker.cs` |

### Project health

| Status | Area | Problem | Where |
|--------|------|---------|-------|
| Checked | Privacy | Most commits record a local time zone offset in a public repo. New commits can use UTC; old ones would need a history rewrite | Git history |
| Checked | Docs | The Status section still calls finished work "in progress", "designed, not built" or unused | `docs/decisions.md` (Status) |
| Reported | Docs | Two Known issues entries are out of date (turned-off modules' settings; debug view quickslot cells) | `docs/decisions.md` (Known issues) |
| Reported | Tests | Nothing launches the app or tests its startup wiring, so a startup crash could be released | `App/App.xaml.cs`, `.github/workflows/` |
| Reported | Release | The release job has write access during build and tests, and doesn't check the tagged commit passed CI | `.github/workflows/release.yml` |
| Reported | Release | No time limit or hang detection, unlike CI | `.github/workflows/release.yml` |

### Cleanup

| Status | Area | Problem | Where |
|--------|------|---------|-------|
| Reported | Duplication | Preset, rename and undo code is copied between the skill notifier and summon timers and has started to differ | `Features/SkillNotifier`, `Features/Summons` |
| Reported | Dead code | Unused leftovers: `AppSettingsPages` registration, `SettingsUi.CheckBox`, some `TrayMenu` pipeline fields, some `FatalTracker` members | `App/Settings`, `App/Tray`, `Features/Fatal` |
| Reported | Structure | `App.xaml.cs` holds reload and recalibration logic that is hard to test | `App/App.xaml.cs` |
