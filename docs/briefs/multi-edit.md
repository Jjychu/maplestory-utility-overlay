# Feature brief: editing several skills at once, and a simpler Skill Notifier page

Agreed 2027-01-01 from clickable mockups. Built one part at a time, each with screenshots for the maintainer before the next.

## Goal

Change settings on many skills in one go, with fewer places to look.

## Approach

### 1. Burst Setup: start and end apart *(built)*

- **Starts With:** the burst's own button (default) or its buff icon. **Ends:** after a set time (default: burst 30 s, mini burst 15 s) or when the buff icon goes. All four combinations work.
- Button start with icon end: on from the use; if the icon is never seen, it ends after the set time ("If Not Seen").
- The icon is asked for only when the start or the end uses it. The button needs only its slot, not its alerts on; a missing slot or icon is amber with its button beside it.
- Older setups: one told by the button keeps its time. One told by a calibrated icon stays. One whose icon was never calibrated gets the new defaults.

### 2. One "+ Add Skill" *(built)*

- "+ Alt Skill" goes. "+ Add Skill" adds to the side that is open: on "Alt Skills" it opens the picker for alternative looks. Greyed out, with the reason in its tooltip, when no skill can take one.

### 3. Several skills at once, and no Defaults *(built)*

- One "Select" button on the grid's card. While selecting, the row shows "4 selected", "All" (the open side), "Cancel" (discards the changes) and "Done" in place of "Burst Setup" and "+ Add Skill". Ctrl+click starts it too; Ctrl+A is All, Esc is Done. Skills and alt skills can be selected together.
- The editor reads "4 Skills Selected" with the same three tabs. A change writes only that setting to each. What differs reads "Mixed"; a click on a mixed box turns it on for all. Rename, "Change Slot" and Test are hidden.
- Right-click on a skill: "Make Selected Match This" (every setting and the on/off switch), "Match Alerts Only", "Match Glow Only", "Match Screen Effect Only". Name, slot, icon and being an alt look are never copied.
- Undo and Delete (asks first) act on the whole selection.
- "Defaults" goes, with its two cards, their "All" buttons, and "Reset Glow" and the screen glow's reset on a skill. New skills start from the built-in values. What exists keeps its look, also summons and charges that read the glow defaults.

### 4. The same on the Summon Notifier *(built)*

- "Select", "All", "Cancel", "Done", several summons at once and the right-click menu, as in part 3.
- Alert times: the same in all, one timeline for all. Different: greyed out and "Mixed", with "Use Janus's Times" (the first one's).
- "Only in Boss Fights" and "Delete" act on the added summons only and say "1 of 3". Delete asks first.
- Glow settings are saved for a summon without a slot; a line says how many won't glow until they have one.
- Name, icon, slot and "Universal" are never copied. Rename, slot, Test, "Recalibrate Icon" and the preview are hidden.

## Scope

Not included: Burst and Mini Burst in a selection, "Copy to…", shared styles or groups, other pages. "Banner Defaults" stays (it opens the Banners page), and so does "Reset Alerts".

## Likely files

`SkillNotifierSettingsView*`, `SkillNotifierSettings.cs`, `SkillNotifierModule.cs`, `BurstSettings.cs`, `BurstOptionsView.cs`, `ScreenGlowDefaultsCard.cs` (removed), `AlertCards.cs`, `AlertServices.cs`, `IAlertServices.cs`, `SummonSettingsView*`, and what reads the glow defaults in Summons and Charges.

## Acceptance criteria

- Changing the colour on five skills leaves their other settings alone, and one undo brings all five back.
- Selecting skills or switching tabs never writes a mixed value.
- No existing skill, summon or charge looks different after the update.
- The four burst combinations are tested, with an icon that is never seen and one that flickers.

## Open questions

None.
