# Manual test checklist: Boss Bind

Not yet run in game: the detector was built and checked on the maintainer's 720p frames (see [../briefs/boss-bind-detection.md](../briefs/boss-bind-detection.md)). Run in the real game, windowed or borderless, against a boss that binds the player, with a character that can be bound. Turn on **Debug view** (General > Troubleshooting): it draws the "boss bind search" box.

Record the result of each line (pass / fail / notes), and note the game size and UI size.

## Setup

- [ ] Boss Bind starts off in the sidebar. Turn it on: Home or the calibration checklist asks for the **Bind icon**.
- [ ] Calibrate: while a boss has you bound, box the bind icon under the boss HP bar (leave the number out of the box or not; note which works). The icon is saved and the page's "isn't calibrated" warning goes away.
- [ ] The debug view's "boss bind search" box covers the place the icon shows (note where it really is against the box).

## Detection

- [ ] Get bound: within about half a second the debug view shows the icon matched, and the page's Test alerts look right.
- [ ] The number on the icon is read (the debug view shows the bind's time left); it goes at 2 and the icon flashes: note whether the end alert comes with the end of the flash, and whether the flash ever makes the bind show as ended early (a second "appeared").
- [ ] Early warning (default 3 s): one banner, sound and screen glow about 3 s before the bind ends. Note how many tenths of a second early or late.
- [ ] "At the end" fires when the bind ends, and only once (not again when the icon goes).
- [ ] Break the bind early (a skill or item that frees you): "Bind ended" fires once.
- [ ] A phase change or cutscene while bound (the bar goes): no end alert.
- [ ] No boss bar on screen but a similar icon (other debuffs near your buffs): nothing fires.
- [ ] Two or more early times: each fires once, longest first; a time longer than the bind itself doesn't fire.

## Page

- [ ] Banner, Sound and Screen glow each switch off on their own; their options show only while on; Test follows them.
- [ ] Times: "+ Time" adds up to four; clicking a time opens the slider; × removes; "At the end" toggles. Undo all goes back to how the page was opened.
- [ ] The settings are the same for every character.

## Cost

- [ ] With the Debug view's per-detector times: the bind detector costs well under 1 ms a frame during a fight at 1440p and nothing outside one.
