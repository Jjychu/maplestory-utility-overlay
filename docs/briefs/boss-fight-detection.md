# Boss fight detection and boss-only skill alerts

Roadmap task T14, plus "only during boss fights" switches for the skill notifier. Designed and built 2026-12-16; not yet checked in game (see decisions.md).

- **Goal:** know when a boss fight is on, so Fatal's "Boss fights" display mode, the skill notifier and later the rebuff reminder (T16) can use it; and let the skill notifier stay quiet outside boss fights.
- **Approach (detection):**
  - A fight is on while a boss HP bar is on screen (decided 2026-12-10). The bar's fill can't be used: it is red for some bosses and pink (in two shades, one HP layer over the next) for others, and at low HP it is almost all the empty dark grey. What stays the same is the bar's **frame**: light grey with a dark inner line and notched corners.
  - **Main cue: the bar's right end.** The frame's notched right corner, with its top and bottom lines running left from it for at least about a third of the bar. The right end sits right of the middle of the screen (about x 1040 at 720p, x 1360 at 1080p), clear of the map window at the top left, which at lower resolutions can cover the portrait and the % (seen at 720p, Altar of Desire).
  - **Second cue: the portrait and the %.** The boss portrait's frame at the bar's left end (only the frame: the picture changes per boss) with a white "%" sign under it in the number's font (`97.2%`; the value isn't read, and the number's box colour is ignored). It covers the case where something hides the right end.
  - Either cue is enough. The bar is centred on the game area, so where one cue is found tells where to expect the other.
  - The bar is always near the top of the screen, so there is no calibration step: a `BossHpBarDetector` in `Vision` searches a strip across the top of the game area, its size worked out from the game size and UI scale, along its width, from the portrait to the right end. A boss with several HP layers shows them as different colours on the same bar (seen with the pink bar), not as separate bars, so there is one bar to find. The frame corner, portrait frame and "%" shapes are drawn in code at the UI scale, like the countdown reader's digits (at 1440p they are about twice their 720p size in screenshots 03 and 09).
  - Debounce: `BossFightStarted` after the bar has been seen for about 0.5 s. `BossFightEnded` once the bar has been gone for 20 s (the player can change this on the General page, 5-120 s) **counted only while the game's UI shows**: the countdown pauses while the UI is hidden (most of the quickslot bar gone, as the covered-view guard already sees it). Both times to be tuned against more recordings.
  - Why: a phase change goes black screen, cutscene (different per boss), then the next HP bar. Debug screenshots of one (1080p, 2026-12-16) show the cutscene hides all of the game's UI (no quickslots, buffs or map window, only "SKIP"), and that the UI comes back a few seconds before the new bar does; the bar was gone for at most about 14 s in all. A plain 10 s hold would end the fight mid-cutscene and start it again (repeating the alert at fight start and briefly hiding Fatal in "Boss fights" mode).
  - The detector declares the strip it reads, so the cropped capture ([capture-crop.md](capture-crop.md)) grabs only that.
  - No boss shows a bar without the portrait and the % (the maintainer's answer). Elite and field boss bars are rare and may count as fights. Training dummies show no bar at the top, so they don't count.
- **Approach (boss-only skill alerts):**
  - Two switches on the Skill notifier page, off by default: "Only during boss fights" for the watched skills, and the same for Burst and Mini burst (one switch for the two). Added while building: a third, "Screen glow", for only the watched skills' screen glows (see decisions.md).
  - Saved per character and per keybind preset, with that preset's skills.
  - While a switch is on and no fight is on, none of the alerts it covers goes off: banner, sound, glow, screen glow and early warnings.
  - A skill, burst or mini burst that became ready before the fight (and so was not alerted) alerts once when the fight starts.
  - An alert already showing when a fight ends finishes as usual; the 20 s end hold still counts as the fight. The Test buttons ignore the switch.
- **Approach (Fatal):** the "Boss fights" choice of "When to show the Fatal icon" is shown again (it was hidden until fights could be detected). "Always on" stays the default.
- **Scope:**
  - In: the detector and its events, registered in the pipeline; the two switches with the alert at fight start; Fatal's "Boss fights" choice shown again; a "Boss fight: yes/no" line on Home or in the debug view; spec, decisions and tests.
  - Out: reading the % value; telling elite or field bosses from others; the rebuff reminder (T16). The `boss-hp-bar` calibration region is no longer asked for (the dev profiles may keep it as a test override).
- **Likely files:** `Vision/BossBar/` (`BossHpBarDetector`, the frame and "%" shapes), `App/Pipeline/DetectorFactory.cs`, `Features/SkillNotifier/SkillNotifierSettings.cs`, `BurstSettings.cs`, `SkillNotifierModule.cs`, `SkillNotifierSettingsView.xaml`, `Features/Fatal/FatalSettingsView.xaml.cs`, `App/Alerts/SoundMigration.cs` (which turns a saved "Boss fights" into "Always on"), tests in `Vision.Tests` and `Features.Tests`, `docs/spec.md`, `docs/decisions.md`, `docs/roadmap.md`.
- **Acceptance criteria:**
  - The bar is found in screenshots 03 and 09 and in the new ones: a pink bar with the portrait covered by the map window (720p) and a red bar at 99.0% and at 1.0% (1080p). It is not found in 01, 02, 08, the training dummy (1440p), the cutscene frames, the frame after the cutscene before the new bar, or other no-boss frames with busy skill effects.
  - Each cue alone is enough: with the right end hidden the portrait and % find the bar, and with the portrait hidden the right end does.
  - With the UI showing, a gap of 15 s doesn't end the fight and 20 s does; time with the UI hidden (a cutscene) doesn't count.
  - The detector costs well under a millisecond a frame in a Release build.
  - With a switch on, its alerts don't go off outside a fight; a skill or burst that became ready before the fight alerts once when it starts; burst and mini burst follow their own switch, not the skills'.
  - Switching character or keybind preset switches which settings apply.
  - Fatal's "Boss fights" mode follows real fights in game; "Always on" stays the default.
- **Open questions:** none. The maintainer's debug screenshots (2026-12-16) cover what the tests need: the pink bar at 720p with the portrait covered, a red bar at 99.0% and 1.0% at 1080p, two cutscene frames and the frame after it with no bar yet (1080p), and a training dummy (1440p). They are added to `tests/fixtures/screenshots/` with the detector code, character and guild names and chat blurred, the top strip untouched.
