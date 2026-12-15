# Screen border flash

- **Goal:** make a skill's ready flash hard to miss, the way the game itself shows a cooldown skip on one class: the screen's edges flash a colour.
- **Approach:** the skill notifier asks the shared alert services for a border flash; the App draws four edge washes in one click-through window over the game, fading out on its own.
- **Scope:** per skill, its own section beside Glow: on/off, shows when (skips only / every time), colour, strength, length, and "only during" burst and/or mini burst (each a calibrated buff icon; it lasts while the buff shows, or a set time from when it is first seen). Not included: a border that stays until the skill is used, defaults for all skills, other modules.
- **Likely files:** `Core/Alerts/IAlertServices.cs`, `App/Alerts/ScreenBorder.cs` and `FlashService.cs`, `Features/SkillNotifier/*`.
- **Acceptance criteria:**
  - Off by default. With it on, Test flashes the screen's edges in the chosen colour and the middle stays clear.
  - "Only on a cooldown skip" shows it only on skips; "Off cooldown" every time.
  - The cell glow, banner and sound behave as before.
  - It never takes focus or clicks, and doesn't affect detection.
- **Open questions:** none.
