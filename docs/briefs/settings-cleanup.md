# Feature brief: cleaner skill notifier and summon timer settings

Agreed 2026-12-13. Built, not yet checked in game. Changed while building: "+ Add skill" is in the quickslot bar's card; both pages have undo (all, and the selected item); Home and calibration screens (status words, checkboxes) moved to the Fatal and calibration redesign.

## Goal

Make both pages easy to scan: the player's list first, one item's settings at a time, and no standard Windows checkboxes.

## Approach

### Skill notifier
- Top: title, preset dropdown, `⋯` menu, "+ Add skill".
- The quickslot bar is drawn as a grid with a "Realign bar" button beside it. Watched slots show their saved picture, switched-off skills are dimmed, other slots are blank.
- Clicking a watched slot shows that skill's settings under the grid.
- "+ Add skill" or an empty slot opens the slot pop-up (pictures of the whole bar, several can be picked).
- The selected skill shows rename, Test, "Change slot" and on/off, then Banner, Sound and Glow sections. A section's options show only when it is on. "Change slot" opens the pop-up, where one click picks.
- Until the bar is set up, the bar setup takes the grid's place. "Realign bar" and Home's "Set up again" show it there too.

### Summon timers
- A list on the left, the selected summon's settings on the right.
- Sections: When, Banner, Sound, Glow.
- Warning times are removable tags in place of one slider each; clicking a tag edits its value.

### Both pages
- Preset actions (new, rename, clear, delete) move under `⋯`.
- Orange switches replace checkboxes.
- The slot pop-up outlines picked slots in orange and dims watched ones, with no tick.

## Section settings

### Glow (on a skill)
- On/off; Style with a preview; Colour.
- "Glow when": Off cooldown / Only on a cooldown skip (replaces the "Only on cooldown skip" switch).
- "Stops": After a time / When you use it (replaces the "Glow until used" switch). Only the slider that applies shows: Length, or "At most".
- "At most" is 5 s to 3 minutes (was up to 10 minutes); a saved higher value becomes 3 minutes.
- "More options": Strength, "Fade time when used" (renamed from "Fade when used"), Reset glow.
- A skill set to "When you use it" still uses its Length when it becomes ready while the game is unfocused and on Test; the hidden value stays as last set.

### Glow defaults
- The same settings in the same order, now including Colour, "Glow when" and "Stops" (starting at gold, Off cooldown, After a time).
- Each visible setting keeps its own "Apply to all". There is no button that applies everything.
- New skills copy them; existing skills change only through "Apply to all" or "Reset glow". "Reset glow" copies the default colour.

### Glow (on a summon)
- Turning it on shows "Pick slot"; the other settings appear once a slot is picked (the slot can be removed).
- "Glow when": At each warning / When off cooldown.
- "Stops" (at each warning only): When you recast / After a time (1-60 s slider; a recast still stops it early). "When off cooldown" glows until the skill is used, with nothing else to set.
- Style (including "Default") and Colour, with the same controls as on a skill.
- Same three behaviours as before. Every glow still ends after 60 s; strength and fade come from the glow defaults.

### Sound
- As today: built-in or a file, play, volume. No shared default.

### Banner (on a skill or summon)
- On/off only; position and length stay shared.

### When (summon timers)
- Up to 4 warning times as tags ("10 s before", "at 0", "5 s after"). Clicking a tag opens one slider (30 s before to 30 s after); "+ Time" adds one, × removes one, and the last one stays.
- "Repeat until recast" switch; when on, "Every" 3 to 30 s.
- Timing behaviour is unchanged: a recast seen on the buff icon cancels the cast's remaining warnings and repeats.

### Status marks
- Words replace ✓ (and the checklist's – and ○): Home and the calibration checklist say "Ready", "Missing" (amber), "Optional" or "Skipped" as fits; the quick menu says "Active" beside the current character.

## Scope

In:
- Status words on Home, the calibration checklist and the quick menu.
- The two pages and the slot pop-up.
- The remaining standard checkboxes in calibration and other settings screens become switches.
- "Banner and glow" defaults move under `⋯` and keep "Apply to all".

Out:
- Changes to detection, alerts or calibration behaviour.
- Changes to the saved settings format, apart from the three new glow defaults and the lower "At most" limit.
- The Fatal tracker, Home and General layouts (only Home's status marks change).
- The shelved buff timers.

## Likely files

- `src/MapleOverlay.Features/SkillNotifier/SkillNotifierSettingsView.xaml(.cs)`
- `src/MapleOverlay.Features/Summons/SummonSettingsView.xaml(.cs)`
- `src/MapleOverlay.App/Quickslots/SlotPickerWindow.cs`, `QuickslotSetupPanel.cs`
- `src/MapleOverlay.App/Theme/Theme.xaml`, `Settings/SettingsUi.cs`, `Calibration/`
- A `MapleOverlay.Core` contract, so the skill page can get the bar's size and open the setup without features depending on the App

## Acceptance criteria

- Every setting available before is still reachable.
- Several skills can be added at once by their pictures, without knowing their slots.
- The grid matches the saved bar, up to 15 columns by 2 rows, and fits at the minimum window width of 800.
- "Realign bar" offers detection, the preview over the game, manual correction and Save, as before.
- Skills with a missing slot, or boxed before slots existed, are listed under the grid and can be edited.
- A summon without a slot can be fully set up, apart from glow.
- No standard checkboxes remain.
- Existing settings load unchanged, apart from an "At most" above 3 minutes; features still reference only Core.

## Open questions

None.
