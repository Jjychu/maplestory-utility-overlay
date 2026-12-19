# Manual test checklist: Boss Bind

Run in game by the maintainer at 720p on 2026-12-18 (placement, timing, end alert, movable banner and the At the end tag looked right; the checkboxes below were not ticked one by one, and the minimap case: passed in the one direction tried, see below; other game sizes not checked). The detector was built and checked on the maintainer's 720p frames (see [../briefs/boss-bind-detection.md](../briefs/boss-bind-detection.md)). Run in the real game, windowed or borderless, with a character that can bind the boss. Turn on **Debug view** (General > Troubleshooting): it draws the "boss bind search" box.

Record the result of each line (pass / fail / notes), and note the game size and UI size.

## Setup

- [ ] Boss Bind is listed in the Features group, directly under Summons, with its own switch.
- [ ] Edit layout shows a "Boss bind banner" placeholder; drag it, and the alert banner appears there (the card on App > Banners then shows Custom).
- [ ] App > Banners has a "Boss bind" card: its time starts at 1.5 s, and the banner stays that long; Test shows a banner, changing position, time and "when several banners show" takes effect at once, and Reset banner puts them back (1.5 s, top centre, On top).

- [ ] Boss Bind starts off in the sidebar. Turn it on: Home or the calibration checklist asks for the **Bind icon**.
- [ ] Calibrate: while you have the boss bound, box the bind icon under the boss HP bar (leave the number out of the box or not; note which works). The icon is saved and the page's "isn't calibrated" warning goes away.
- [ ] The debug view's "boss bind search" box covers the place the icon shows (note where it really is against the box).

## Detection

- [ ] Bind the boss: within about half a second the debug view shows the icon matched, and the page's Test alerts look right.
- [ ] The number on the icon is read (the debug view shows the bind's time left); it goes at 2 and the icon flashes: note whether the end alert comes with the end of the flash, and whether the flash ever makes the bind show as ended early (a second "appeared").
- [ ] Early warning (default 3 s): one banner, sound and screen glow about 3 s before the bind ends (the number is read as "at least that many seconds left", so it should come when the 2 shows). Note how many tenths of a second early or late.
- [x] **Minimap over the icon (720p):** passed, one direction only (2026-12-18): an icon calibrated without the map over it still matched, and the bind worked well, with the map window's title bar covering the top of the icon. Not tried: calibrating with the map covering the icon and then closing the map. Original check: open the map window so its title bar covers the top of the bind icon (as in the maintainer's frames), calibrate the icon that way, then bind the boss: the icon is still found, the number is read, and the alerts come on time. Try with the map window closed too, and note whether the calibration made with one still finds the other.
- [ ] "Boss bind ended" does not come when the number goes and the flash starts (the last second), but comes when the bind really ends (the estimated end, plus the Delay on the "End alert timing" card, 0.7 s by default), not after the flash ends: the game keeps the icon on screen for 1-3 s after the end. Note how many tenths early or late it is against the moment the bind really ends (the boss moving again, say), with the icon still showing.
- [ ] Extend a bind while it counts down (bind the boss again with the icon still up): the number jumps up, and the early warnings and "Boss bind ended" go off again for the new end (a warning longer than the new time left is skipped).
- [ ] The "End alert timing" card sits under the main card: the Delay slider goes 0 to 1 s in 0.05 s steps; raising it moves "Boss bind ended" later, lowering it earlier; Reset puts it back to 0.7 s; Undo all puts it back to how it was when the window opened.
- [ ] "At the end" fires when the bind ends, and only once (not again when the icon goes).
- [ ] Break the bind early (the boss is freed): "Bind ended" fires once.
- [ ] A phase change or cutscene while bound (the bar goes): no end alert.
- [ ] No boss bar on screen but a similar icon (other debuffs near your buffs): nothing fires.
- [ ] Two or more early times: each fires once, longest first; a time longer than the bind itself doesn't fire.

## Page

- [ ] Banner, Sound and Screen glow each switch off on their own; their options show only while on; Test follows them.
- [ ] Times: "+ Time" adds up to four; clicking a time opens the slider; × removes; "At the end" is a tag with a × (removing it stops the end alert; "+ At the end" brings it back). Undo all goes back to how the page was opened.
- [ ] The settings are the same for every character. "Recalibrate icon" opens the calibration on the bind icon.

## Scaled icon (2026-12-19; not yet run in game)

Needs a calibration with the bind icon boxed at one size (say 720p) and then the game at another size with its own regions but no bind icon.

- [ ] At the second size Home shows "Boss bind icon" as "Scaled" and the wizard marks the bind step "Scaled" (skippable) with the size it came from; saving the second size's regions without the bind box keeps Boss Bind working.
- [ ] In a fight with the boss bound, the bind is found (Debug view's "boss bind search" box is drawn) and the alerts go off as at the first size. Note the size and UI size, and whether it was found at once.
- [ ] If the app asks to calibrate the bind icon at this size (barely recognised), note it: the scaled picture's best score was under 0.85. Boxing it yourself replaces the scaled one.

## Cost

- [ ] With the Debug view's per-detector times: the bind detector costs well under 1 ms a frame during a fight at 1440p and nothing outside one.
