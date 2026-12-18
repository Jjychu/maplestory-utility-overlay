# Boss bind detection

Designed 2026-12-18. Built against synthetic frames; not yet checked in game and not yet calibrated on real frames (see Open questions).

- **Goal:** warn the player before a boss's bind debuff ends, so they can get ready to move or attack the moment it is off.
- **Approach:**
  - **What is seen:** while a boss binds the player, the game shows the bind debuff's icon under the left end of the boss HP bar, beside the HP % number. A new `BossBindDetector` in `Vision/BossBar` looks for that icon only while the boss HP bar is on screen: it asks the existing `BossHpBarDetector` (run just before it) where the bar was seen, then template-matches the icon in a search box worked out from the bar and the UI scale. No bar, no search, so the cost outside boss fights is nothing.
  - **Icon:** the player's own picture of the bind icon, boxed once in the calibration wizard (template id `boss-bind`, an "anywhere on the screen" icon, as the skill notifier's banner pictures are, since it is not searched in a calibrated region). The icon is the same for every bind the maintainer has seen, so one template is enough; the module is off by default, so the wizard asks for it only once the player turns it on.
  - **Time left:** the number on the icon, read with the existing `CountdownReader` (yellow digits, as on buff icons) if the game shows one there. The detector publishes `BossBindAppeared`, `BossBindTimerRead` (when the read second changes, confirmed over two frames) and `BossBindEnded`.
  - **The module** (`Features/BossBind`) keeps its own estimate of the end time (`now + the last read time left`), ticks every 100 ms like the Fatal tracker, and alerts at each chosen early-warning time and when the bind ends. It does not depend on reading every second: one good read is enough. Alerts are a banner, a sound and a screen glow, each its own on/off, through the shared services (banner, sound, `FlashBorder`); there is no quickslot cell to glow, so the glow is the screen glow only.
  - **Early warning times:** up to four, shown as tags with a slider (1-30 s before the end), as on the skill notifier page. Default: one time, 3 s. "At the end" is one more tag (on or off) for the moment the bind ends.
  - **Saved globally**, not per character: a bind is a boss's, the same whichever character is played, and the page is short.
  - **Off by default:** a feature module is enabled unless listed in `module-states`; this one is listed as off until the player turns it on (new `ModuleEnablement` default-off set).
- **Scope:**
  - In: detector, three events, module with settings page, wiring in the live pipeline (the detector is added when a `boss-bind` template is calibrated), the off-by-default switch, tests with synthetic frames, a manual test, docs.
  - Out: telling which boss or which bind it is; other debuffs (stun, seal); a fallback bind length when no number is shown; reading binds with no boss bar on screen.
- **Likely files:** `Core/Events/DetectorEvents.cs`, `Vision/BossBar/BossBindDetector.cs`, `Features/BossBind/` (`BossBindModule`, `BossBindSettings`, `BossBindSettingsView`), `App/Modules/ModuleRegistrations.cs`, `App/Overlay/ModuleEnablement.cs`, `App/Pipeline/DetectorLoading.cs`, tests in `Vision.Tests`, `Features.Tests` and `App.Tests`, `docs/spec.md`, `docs/decisions.md`, `docs/manual-tests/boss-bind.md`, `README.md`.
- **Acceptance criteria:**
  - With a bar on a frame and the calibrated icon under it (synthetic frames at 1x and 2x scale), `BossBindAppeared` is published and its time left is read; with the icon gone for a few frames, `BossBindEnded`; with no bar, nothing is searched.
  - A bar lost for a moment while the icon shows doesn't end the bind at once.
  - The module alerts once per chosen time and once at the end, per alert kind only if that kind is on; a time that is already past when the icon is first read is skipped, not alerted late.
  - Detector cost in a Release build is under 1 ms a frame during a fight (measured: 0.17 ms at 720p, 0.72 ms at 1440p) and nothing without a bar.
  - The page is off by default; its settings load and save globally.
- **Open questions (need the maintainer's frames):**
  1. Where exactly the icon sits (the search box is a generous guess: under the bar's left half, from the strip bottom down about 80 px at 1x).
  2. Whether the game shows a countdown number on it, in what font and size relative to the icon.
  3. Whether the icon flashes or dims when about to end (which would hide it from the matcher).
  4. The matcher thresholds (the buff bar's 0.75 appear and 0.6 stay are used for now).
