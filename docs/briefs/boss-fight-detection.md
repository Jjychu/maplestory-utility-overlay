# Boss fight detection and boss-only skill alerts

Roadmap task T14, plus "only during boss fights" switches for the skill notifier. Designed 2026-12-16, not built.

- **Goal:** know when a boss fight is on, so Fatal's "Boss fights" display mode, the skill notifier and later the rebuff reminder (T16) can use it; and let the skill notifier stay quiet outside boss fights.
- **Approach (detection):**
  - A fight is on while a boss HP bar is on screen (decided 2026-12-10). The bar is told by two cues together: the boss **portrait frame** at the bar's left end and the **HP % number** under it (`99.7%`). Only the portrait's frame is matched (the picture inside changes per boss); for the number, only a white "%" sign in the number's font is looked for, the value is not read. The colour of the bar and of the number's box is ignored, because some bosses' bars aren't red, and the red fill shrinks as the boss loses HP.
  - The bar is always near the top of the screen, so there is no calibration step: a `BossHpBarDetector` in `Vision` searches a strip across the top of the game area, its size worked out from the game size and UI scale, along its width (bars of other widths and bosses with more than one bar still work). The frame and "%" shapes are drawn in code at the UI scale, like the countdown reader's digits (at 1440p they are about twice their 720p size in screenshots 03 and 09).
  - Debounce: `BossFightStarted` after the bar has been seen for about 0.5 s; `BossFightEnded` once it has been gone for about 10 s, so phase changes, cutscenes and brief disappearances don't end a fight. Both times to be tuned against recordings.
  - The detector declares the strip it reads, so the cropped capture ([capture-crop.md](capture-crop.md)) grabs only that.
  - No boss shows a bar without the portrait and the % (the maintainer's answer), so no third cue is needed. Elite and field boss bars are rare and may count as fights.
- **Approach (boss-only skill alerts):**
  - Two switches on the Skill notifier page, off by default: "Only during boss fights" for the watched skills, and the same for Burst and Mini burst (one switch for the two).
  - Saved per character and per keybind preset, with that preset's skills.
  - While a switch is on and no fight is on, none of the alerts it covers goes off: banner, sound, glow, screen glow and early warnings.
  - A skill, burst or mini burst that became ready before the fight (and so was not alerted) alerts once when the fight starts.
  - An alert already showing when a fight ends finishes as usual; the 10 s end hold still counts as the fight. The Test buttons ignore the switch.
- **Approach (Fatal):** the "Boss fights" choice of "When to show the Fatal icon" is shown again (it was hidden until fights could be detected). "Always on" stays the default.
- **Scope:**
  - In: the detector and its events, registered in the pipeline; the two switches with the alert at fight start; Fatal's "Boss fights" choice shown again; a "Boss fight: yes/no" line on Home or in the debug view; spec, decisions and tests.
  - Out: reading the % value; telling elite or field bosses from others; the rebuff reminder (T16). The `boss-hp-bar` calibration region is no longer asked for (the dev profiles may keep it as a test override).
- **Likely files:** `Vision/BossBar/` (`BossHpBarDetector`, the frame and "%" shapes), `App/Pipeline/DetectorFactory.cs`, `Features/SkillNotifier/SkillNotifierSettings.cs`, `BurstSettings.cs`, `SkillNotifierModule.cs`, `SkillNotifierSettingsView.xaml`, `Features/Fatal/FatalSettingsView.xaml.cs`, `App/Alerts/SoundMigration.cs` (which turns a saved "Boss fights" into "Always on"), tests in `Vision.Tests` and `Features.Tests`, `docs/spec.md`, `docs/decisions.md`, `docs/roadmap.md`.
- **Acceptance criteria:**
  - The bar is found in screenshots 03 and 09 and in the new ones (a non-red bar, a boss under 10% HP, a boss with more than one bar, 1080p), and not found in 01, 02, 08 or other no-boss frames with busy skill effects.
  - A gap of 5 s doesn't end the fight; 10 s does.
  - The detector costs well under a millisecond a frame in a Release build.
  - With a switch on, its alerts don't go off outside a fight; a skill or burst that became ready before the fight alerts once when it starts; burst and mini burst follow their own switch, not the skills'.
  - Switching character or keybind preset switches which settings apply.
  - Fatal's "Boss fights" mode follows real fights in game; "Always on" stays the default.
- **Open questions:** none on the design. Still needed from the maintainer: screenshots of a non-red bar, a boss at low HP, a boss with more than one bar, a 1080p frame, and a short recording of a phase change or cutscene. They go in `tests/fixtures/screenshots/` (character names and chat blurred, detector regions untouched).
