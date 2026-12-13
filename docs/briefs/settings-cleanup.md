# Feature brief: cleaner skill notifier and summon timer settings

Agreed 2026-12-13. Not built yet.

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

## Scope

In:
- The two pages and the slot pop-up.
- The remaining standard checkboxes in calibration and other settings screens become switches.
- "Banner and glow" defaults move under `⋯` and keep "Apply to all".

Out:
- Changes to detection, alerts, calibration behaviour or the saved settings format.
- The Fatal tracker, Home and General layouts.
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
- Existing settings load unchanged; features still reference only Core.

## Open questions

- **To discuss before building:** the design of the settings inside the sections (which controls When, Banner, Sound and Glow use, what sits under "More options", their order and labels). This brief fixes only the page layout.
- Should the ✓ status marks on Home, the calibration checklist and the quick menu change too? Suggested: keep them, since they aren't checkboxes.
