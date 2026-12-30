# Damage Graph: Stats, skill colours and the "Show and Colours" header

Agreed with the maintainer on 2026-12-30, from mockups drawn with real saved fights. Built the same day. It changes the Stats part of the [damage graph](damage-graph.md). The mockups aren't in the repo, as they show game icons and real fights.

## Goal

After a fight, Stats answers how much each burst and buff was worth, and how well the skills were used, without the player working anything out. The panel beside the graph keeps the layout the maintainer likes; it gets the numbers that are missing.

## Approach

### Time without damage

- A switch under the kind buttons, **"Leave out time without damage"**, with how much that is, such as "(1:14)". It means the stretches with diagonal lines on the graph (`FightGraph.NoDamage`). It is on at first and remembered. In a fight without any it is greyed out and says "none in this fight".
- On, that time counts nowhere: not in the time and DPS on top, in bursts, minis and the time outside them, in buffs, or in how long a skill waited. Damage and shares stay the same.
- "Active DPS" becomes **"DPS"**: the damage shown divided by the time shown.

### Bursts

- Each line has its **damage and share**, with duration and DPS under it. In the wide window each number has a column.
- A setting beside the "Bursts" title, **"First [24] [14] s"**, with a switch: one number for Origin bursts (orange) and one for the others (yellow), 24 and 14 at first. Both can be changed; the switch and the numbers are remembered.
  - Off: each line is the whole burst.
  - On: each line is only the first seconds of its burst: damage, share and DPS. The duration reads "14 of 33 s". A burst shorter than that counts whole: "all 11 s".
  - Minis use the number for normal bursts.
  - The seconds are counted without the time that is left out.
- **Combined totals:** two boxes over the list, always there: "All bursts, whole" and "First 24 s + 14 s", which adds up the first 24 s of every Origin burst and the first 14 s of every normal one. Each has damage, share, time and DPS. The one that matches the lines is outlined. Minis are in neither. They replace the row "All bursts".
- The totals of each kind with two or more bursts stay in the list.
- Fixed "First 14 s" and "First 24 s" columns, and the line that explains them, go.
- "(end not seen)" is always readable in full; in the panel it is on the line under the name.

### Buff

- One buff at a time, picked in the box, as now.
- **Duration, damage, DPS and share**, for all its times together and for each time it was up.

### Skills

- "Off cooldown" is called **"Natural CD"**.
- **How long a skill waited** is back: the average time from coming ready to being used. It was in the first Stats window and went when Stats became a panel. Uses whose ready wasn't seen aren't in the average; with none seen it is "–". `WaitsOf` in commit `e232ec8` is a start; it left out changes of phase and has to leave out the time above too.
- A box beside the "Skills" title picks **one of five displays**, and the pick is remembered:
  1. **Bars** (at first): uses, the split into natural CD, from skips and not seen with the counts in the bar, and the average wait.
  2. **Table:** uses, natural CD, from skips, average wait and longest wait.
  3. **Per burst:** uses in each burst and mini only, stronger blue for more. No column for the time outside, the total or the wait.
  4. **Timeline:** every use over the fight, by kind of use, with bursts, minis and time without damage shaded. In the wide window also uses and average wait.
  5. **Speed:** how many uses came within 1 s of ready, after 1 to 2 s, 2 to 5 s, and over 5 s, and the average wait.
- Skills used outside of bursts only, such as Ascent in some fights, are listed like the others.

### The wide window

The same parts as the panel, spread out: the four main numbers in a row, bursts and the buff side by side, and skills over the full width. The same switches, numbers and picks apply in both.

### Skill colours

- A skill's colour starts as **its icon's most common strong colour**, the one the colour picker already offers (`IconColor`), instead of one of 8 fixed colours.
- **If two are too close, one gets a different shade**, lighter or darker, of its own colour. The outcome must not change from one fight to the next with the same skills.
- A colour the player picked always wins. "Reset colours" goes back to the icon colours.
- A skill without an icon, or with a grey one, gets one of the fixed colours that isn't taken.

### "Show and Colours"

A title, and the same buttons as Stats: the pop-out icon and the X over the graph, and the "put back" icon in its own window. They replace the text button "Open in its own window".

## Scope

- **In:** all of the above, in the panel and the window, and in a highlighted section.
- **Unchanged:** the kind buttons and the bar under them, the highlighted section, the settings card, what counts as a burst, the markings for ends that weren't seen, and "≥" for numbers with unread time.
- **Out:** damage per skill, best 30 seconds, a boss group, past fights, missed uses, a column for each burst (looked at and not chosen), all buffs in one table, colours of buffs, and new things recorded in fights.
- **Separate:** buttons that close what they opened on the second click.

## Likely files

- `src/MapleOverlay.Features/DamageGraph/Stats/`: `FightStats.cs`, `FightStats.Of.cs` (time left out, first seconds, combined totals, waits), `StatsPanel*.cs`, `StatsTable.cs`, `StatsText.cs`, and a file for each skill display
- `src/MapleOverlay.Features/DamageGraph/Graph/`: `FightGraphPane.Stats.cs`, `GraphOptions.cs` (new choices), `GraphColors.cs`, `SkillLooks.cs`, `ShowPanel.cs`, `ShowWindow.cs`
- `src/MapleOverlay.App/Alerts/IconColor.cs`: the App has it and Features can't reach it, so it needs a shared home or has to be passed in
- `tests/MapleOverlay.App.Tests/DamageGraph/` and the tests of `FightStats`
- `docs/spec.md`, `docs/decisions.md`

To watch: `GraphOptions.SkillColors` already holds an automatic number for every skill seen so far. It is not a choice of the player's; those are in `Colors`.

## Acceptance criteria

- With the switch on, time, DPS, durations and waits leave out exactly the stretches with diagonal lines; with it off they count them. Damage and shares are the same either way.
- A burst partly in such a stretch has the shorter duration and the higher DPS.
- With "First" on, every line's damage, share and DPS are of the first seconds only, and changing a number updates the lines and the combined total at once.
- The combined total is the sum of the lines it covers, with one kind of burst, with both, and in a highlighted section. Without a skill chosen as Origin there is one number.
- Each buff has duration, damage, DPS and share, together and for each time.
- The average wait is right for made-up marks: a held skill, a skipped cooldown, quickslots out of view, and time left out in between.
- All five skill displays fit the panel at 280 wide with a long fight (10 bursts or more); what is cut off shows in full on hover. The pick is the same after a restart.
- Three skills with nearly the same icon colour are told apart on the graph, the same way in every fight. Colours picked by the player haven't changed.
- "Show and Colours" has its title and buttons in both places, and they do what those of Stats do.
- Fights saved without ready times or without damage still open, and leave out what they can't tell.
- The maintainer sees pictures of each part as it is built, drawn from a real fight.

## Open questions

1. **DPS and unread time.** Today's "Active DPS" also leaves out changes of phase and time that wasn't read. Damage divided by the time shown counts them, so it is a little lower (8.4 instead of 8.7T/s in one fight). The mockups use the time shown, so that the numbers on top agree with each other.
2. **Per burst in long fights:** scroll sideways, or put minis in a second block?
3. **An Ascent used outside of a burst** counts under "Normal", as now. Should it get a part of its own?
4. **Order of building.** Suggested: the numbers and the switch, then bursts and the buff, then the skill displays, then colours, then the "Show and Colours" header.
