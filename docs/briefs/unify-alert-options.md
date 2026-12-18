# Unify the alert options

Designed 2026-12-18 (maintainer's request). Built; not checked in game.

- **Goal:** the Skill notifier, the Summon notifier and Boss Bind offer the same banner, sound, glow and screen glow options, with the same controls and wording, where the alert makes sense for the thing (Boss Bind has no quickslot cell, so no cell glow).
- **Approach:**
  - **Found:** the banner (on/off here, look and spot on the Banners page) and the sound (file, volume, play button: `ISoundChoice` and `CreateSoundOptions`) were already one shared control on all three. The cell glow is a quickslot's, so it is for skills and summons only. What differed was the **screen glow**: a skill had pattern, motion with speed and ramp time, colour, strength, length and fade (plus "Lasts" and "At most"); a summon lacked the speed and the ramp time; Boss Bind had only a colour.
  - **One shared piece:** `IScreenGlowChoice` and `ScreenGlowOptions` (Core: pattern, motion, colour, strength, max duration, fade, speed, ramp time, with the clamping), `ScreenGlowLimits` (ranges, defaults, `LookOf` and `Flash` to show one) and `ScreenGlowNames`. A shared control `ScreenGlowOptionsView` (App, made by `IAlertServices.CreateScreenGlowOptions`, as the sound and colour controls are) draws it. Boss Bind and Summons use it; a summon's own `Border*` properties are adapted to it, so saved files keep their names.
  - **"Lasts" goes:** "Set time" and "Until used" with an "At most" limit did nearly the same, so the screen glow has one **Max duration** slider (0.2-30 s) on every page. For a skill the glow stays until the skill is used and stops after the max duration at the latest; for a summon or the bind it lasts that long. The cell glow's "Lasts" is not touched.
  - **Migration:** a saved skill (or the defaults for new skills) that was "Until used" gets its "At most" seconds as the max duration (over 30 s becomes 30 s); one that was "Set time" keeps its length. A summon file without speed and ramp time gets the shared defaults; a Boss Bind file with only a colour keeps it and gets the shared defaults for the rest.
- **Scope:**
  - In: the shared types and control, Boss Bind and Summons on it, the Skill notifier's screen glow "Max duration" (per skill and in the defaults card), migration, tests, docs, a manual test.
  - Out: the skill page's own extra screen glow rows that only a skill has (When: skips only, Only during burst, early warnings, Early tab), skill and summon cell glow, the Banners page.
- **Likely files:** `Core/Alerts/ScreenGlowOptions.cs`, `Core/Alerts/IAlertServices.cs`, `App/Alerts/ScreenGlowOptionsView.cs`, `App/Alerts/AlertServices.cs`, `Features/BossBind/*`, `Features/Summons/*`, `Features/SkillNotifier/*`, tests, docs.
- **Acceptance criteria:**
  - Boss Bind and a summon show the same screen glow controls and words as a skill (Pattern, Motion with Speed or Time, Colour, Strength, Max duration, Fade), and the glow shown follows them.
  - A skill's screen glow has no "Lasts" or "At most", one "Max duration"; older files load with the same glow length.
  - `dotnet build` and `dotnet test` stay green.
- **Open questions:** the skill page's Max duration label is wider than the other labels, so its sliders are a little out of line; check how it looks in game.
