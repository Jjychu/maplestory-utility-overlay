# Manual test checklist: live pipeline (T9)

Run in the real game, windowed or borderless (exclusive fullscreen isn't treated as a window and the overlay doesn't show over it).
Start with a calibration saved for the game's current size and UI size (Home: Calibrate), with the Fatal icon boxed
from a fresh, undarkened icon, a character that can trigger Fatal, and the Fatal module enabled. Turn on
**Debug view** (General > Troubleshooting) for the checks that mention it: it draws the calibrated regions (blue), the best match for each icon with
its score (green = present, red = not) and a status block at the bottom left.

Record the result of each line (pass / fail / notes).

## Start and stop

- [ ] Start MapleOverlay with the game closed: tray shows "Detection: Waiting for the game"; no overlay is visible.
- [ ] Start the game: within about a second the overlay appears over the game's client area and the tray shows "Detection: Running".
- [ ] Tray > Detection (click): status becomes "Stopped", the debug status block stops counting frames. Click again: it resumes.
- [ ] Clicking the overlay or the debug view never takes focus from the game and clicks reach the game (outside Edit layout).

## Overlay follows the game

- [ ] Drag the game window: the overlay follows. Note the lag (expected up to ~250 ms, the tracker polls at that interval); note whether it is distracting.
- [ ] Resize the game window (windowed): the overlay resizes with it. With a new size that has no calibration the tray shows "No calibration: detection off" and the app offers to calibrate (once per size).
- [ ] Switch back to the calibrated size: detection resumes ("Running") without restarting the app.
- [ ] Minimize the game: the overlay hides, tray shows "Paused: game minimized", CPU use of MapleOverlay drops to ~0. Restore: the overlay returns and detection resumes.
- [ ] Minimize the game (after it has been on screen once), then in Skill notifier page change a watched skill's settings: it stays calibrated. Press Test: banner (with the skill's icon) and sound, but no glow anywhere on the desktop. Repeat with the game closed. Restore and Test: the glow is on the skill's quickslot cell.
- [ ] Alt+Tab to another window and back: the overlay never covers other apps' windows.

## Overlay focus

- [ ] With a Fatal widget showing (or the edit-layout placeholders), Alt+Tab to a browser: the widgets disappear within about a quarter of a second. Alt+Tab back to the game: they return. Note any lag when focus changes.
- [ ] Click the MapleOverlay settings window (or the calibration wizard) while the game is behind it: the widgets stay visible. Click the browser again: they hide.
- [ ] Turn on Edit layout from the tray, then Alt+Tab away: the widgets stay visible and can be dragged. Leave edit mode while another app has focus: they hide.
- [ ] General: turn off "Hide overlay when the game isn't focused": widgets stay visible when another app has focus. Turn it on again: they hide when unfocused.
- [ ] The debug view follows the same rule as the widgets.
- [ ] With the game unfocused, new banners and sounds still appear (a banner raised while unfocused stays for its normal time), and detection keeps running (tray status stays "Running"). Glows stop on focus loss (see the skill notifier section); the Test buttons in Skill notifier page still glow, since the settings window counts as focused.
- [ ] Minimized or closed game: the overlay is hidden as before, regardless of the setting.
- [ ] Focus-loss timing: with the Fatal widget and a glow both showing (skill notifier Test button, then click the game), Alt+Tab to a browser: the Fatal icon disappears at the same moment the glow starts fading (no slow fade of the icon). If the icon still lags, note how long and whether it fades or blinks off, and whether "Animate controls and elements inside windows" in Windows' visual effects settings changes it.
- [ ] Banners on focus loss: press "Test 3 banners", click the game, then Alt+Tab to a browser while they show: they all fade out quickly (about 150 ms; a glow goes sooner, about 50 ms), whatever the hide-overlay setting. Click the MapleOverlay settings window instead: they stay.

## Edit-layout resize

- [ ] Tray > Edit layout: every widget shows an orange label (features without a widget have no box) and a square grip in the bottom-right corner. The banner says to drag the corner handle to resize.
- [ ] Drag the Fatal widget's grip: the widget scales with its aspect ratio kept, the outline thickens, the grip turns white and the label shows the size in pixels and percent. The pixel-art icon stays crisp (no blur), the digits stay sharp.
- [ ] Try it at the smallest (about 50%), the default and the largest (about 400%, limited by the screen edge) sizes: it never goes off the right/bottom edge of the game, and the widget stays inside the game window after release.
- [ ] Drag the widget body: it still moves. Click the game through the overlay after leaving edit mode (Done and tray toggle both work): clicks reach the game again.
- [ ] Resize, press Done, quit and restart MapleOverlay: the widget comes back at the same position and size. Do it at a second Windows display scale if available.
- [ ] Old settings: with a `settings.json` that has `fatal.iconSize` of, say, 96 and no `scale` in `overlay-layout`, the widget appears at the same size as before this change (96) and Fatal tracker page has no icon-size slider.
- [ ] Alt+Tab away while editing: resizing still works and the widgets stay visible (see Overlay focus).

## Banner: fade, move and combine

- [ ] Skill notifier > Banner: "Test banner": the banner fades in, stays for the banner time, then fades out (panel, icon and text together) instead of vanishing. Press it again while one shows: the old one fades out in place while the new one fades in.
- [ ] "Test 3 banners" with "When several banners show" = Stacked: three banners appear 0.5 s apart one under the other; as each leaves it fades out first, then the ones below slide up smoothly (no jump).
- [ ] Same with "Slight overlap": each newer banner sits a little lower over the one before, with a strip of the earlier one still showing; leaving banners fade and the rest slide.
- [ ] Same with "On top": each new banner takes the same spot and the one before fades away under it; only one is left.
- [ ] Tray > Edit layout: a "Skill notifier banner" placeholder ("Available" with a blank icon frame, orange outline and name tag, resize grip in the bottom-right corner) shows at the banner's current spot. Drag it somewhere (also under the instructions bar at the top): on Done, Skill notifier page shows "Custom" and "Test banner" appears exactly where the placeholder was.
- [ ] Drag it near the right edge: wider banners line up on their right edge; near the bottom: stacked banners grow upwards from the spot.
- [ ] Drag the placeholder's grip: it scales with its aspect ratio kept between about 50% and 400%, the tag shows `W x H px (N%)`, and it never runs off the right/bottom edge. On release (with a centred or bottom/right preset) it jumps to where the banner of that size will be. "Test banner" and "Test 3 banners" then show banners of that size with sharp text, in Stacked, Slight overlap (offset grows with the size) and On top.
- [ ] Resize, then pick another preset and drag it to a custom spot: the size is kept each time. Quit and restart: size and spot are kept. An old settings file with no banner scale shows banners at the normal size.
- [ ] Pick a preset (e.g. BottomCenter) on the Skill notifier page: the banner snaps there, and Edit layout shows the placeholder there; pick Custom again: it goes back to the dragged spot. Quit and restart: the dragged spot is kept.
- [ ] "When the same skill is ready again" = Sideways overlap, then "Test repeat": three copies of the same banner, each a little further sideways and drawn over the one before (to the right for a left/centre spot, to the left for a right spot, the other way near an edge); never more than 3 copies, they leave together at the end of the last one's time. Try with a skill that resets fast in game, too.
- [ ] Same with Counter: one banner with "2x", then "3x" beside it on the left, readable over the game; drag the banner to the left edge: the counter moves to the right side instead of off screen. After the banner has gone, "Test repeat" starts at one again.
- [ ] Same with Replace: one banner, its time restarting each time.
- [ ] Repeats with each "When several banners show" mode, at a resized banner (e.g. 200%) and at a preset and a dragged spot; Alt+Tab away while copies or a counter show: everything fades out quickly.
- [ ] Outside Edit layout nothing about the banner takes focus or blocks clicks: click and type in the game while banners fade and slide over it.

## Layout follows the resolution

Note or screenshot where the widgets are at the starting resolution first.

- [ ] Right after updating, with the game at the resolution the layout was saved at: the Fatal icon and the banner are exactly where and as big as before.
- [ ] Put the Fatal icon near a right or bottom corner and the banner spot (Edit layout) centred. Change the game's resolution (e.g. 1280x720 to 1920x1080 or 2560x1440): within about a second the icon is in the same relative place and bigger in proportion; "Test banner" appears at the same relative place, sized for the new height.
- [ ] Try a different shape if the game offers one (e.g. 1366x768 or 1024x768): items hugging an edge stay there, centred ones stay centred.
- [ ] Switch back to the first resolution: widgets and banner are exactly as at the start. Also after quitting and restarting MapleOverlay at the other resolution and switching back.
- [ ] Pick a preset (e.g. BottomRight) for the banner and repeat: it sits in that corner at every resolution.
- [ ] At the new resolution, Edit layout: drag and resize the icon and the banner placeholder (limits still about 50%-400% in the tag); switch resolutions and check they follow.
- [ ] Minimize and restore the game, and close and reopen it: nothing changes size or place.

## Monitors and display changes

- [ ] Move the game to a second monitor (different scaling if available): overlay and widgets line up exactly with the game.
- [ ] Change the primary monitor, or the display resolution or scaling, while the app runs: the overlay still matches the game (no stale size from startup).
- [ ] Unplug or disable the monitor the game is on, then bring the game back: the overlay returns on the game.

## Edit-layout chrome and digit size

- [ ] Note the Fatal icon's position in normal mode, then turn on Edit layout (tray): the icon is at exactly the same spot (top-left unchanged, nothing jumps), at scale 100% and after resizing to about 50% and 200%.
- [ ] In edit layout the orange outline hugs only the icon (not the name tag); the "Fatal tracker" tag sits above the outline, outside the icon; near the top edge of the screen it moves below the widget instead.
- [ ] While dragging the grip the readout (`W x H px (N%)`) shows in the tag, the outline thickens and the icon doesn't move; after leaving edit mode the icon is where it was.
- [ ] Fatal tracker page > "Countdown digit size": the slider goes from 20% to 70% and the digits resize live; the default (30%) is clearly smaller than before; the digits are golden with a dark outline, centered and narrower than the icon, with fine but crisp steps at several sizes (see Fixed-size icon box and Fatal digits); an old settings file without the value shows 30%.

- [ ] Per-skill glow: a new skill starts with the settings at the top; changing its length or strength under "More options" changes only that skill; "Reset glow" copies the top settings again; older skills look as before.
- [ ] Switch between two resolutions with different ratios: Home, the wizard and the bar setup each show the right ratio for the resolution.
- [ ] At 1920x1080 or 2560x1440, switch the game's ratio: within about ten seconds the app follows it, and asks to calibrate (naming the ratio) if that one has none.
- [ ] Toggling Detection or a feature in the quick menu leaves it open, with the selection still on that toggle.
- [ ] The calibration window stays in front after clicking the game; Record leaves only a small bar with Stop, and Stop brings the window back with the clip.
- [ ] At 1280x720 or 1366x768, no ratio is named or asked for on Home, in the wizard, the calibration question or the bar setup.
- [ ] On a character with no skills, at a size with one ratio uncalibrated, switch to the calibrated ratio and leave the prompt unanswered: Home follows within about ten seconds.
- [ ] Decline the calibration question, switch ratio away and back: it asks again, and never stacks two questions.
- [ ] With the game running, delete the calibration for its current size and ratio under General: the question appears at once.
- [ ] Switch one skill off: using it and letting it cool down alerts nothing; switch it on again and it alerts.
- [ ] The quick menu appears over the game with no flash elsewhere.
- [ ] "Apply to all" beside each top glow setting changes only that setting on every skill.
- [ ] General: "+ Add" under "Don't ask at" takes the size picked in the list.

## Calibration wizard and Fatal digits

- [ ] "Calibrate" takes the screenshot by itself; with a saved calibration the boxes are filled in and it starts at what is missing. Clicking a checklist item redoes just that one.
- [ ] Fatal icon: clicking places a box that already fits the icon (try 720p and your usual size). Drag it; nudge it with the arrow keys while the magnifier stays on the mouse; change the size under Fine-tune.
- [ ] The magnifier moves out of the mouse's way; right or middle drag pans when zoomed in.
- [ ] Record the game, trigger Fatal, Stop, scrub to the first fresh frame and place the box on that recorded frame; Next, Save. Detection uses it at once.
- [ ] The Fatal widget shows exactly the boxed pixels, resized with the widget, with rounded corners.
- [ ] Digits at 20%, 30%, 50% and 70% (Fatal page, "Digit size"): bright yellow with a dark outline, centred on the icon.
- [ ] Edit layout: "Reset positions" puts the Fatal icon just above the HP bar, "Cancel" undoes the moves, "Done" keeps them.

## Fatal

- [ ] Trigger Fatal with the icon in the **main buff bar**: the Fatal widget appears on the first sighting of the icon and starts its 30 s countdown. Debug view: the `fatal` box turns green with a score near 1.
- [ ] Next trigger: the countdown restarts from 30 s.
- [ ] Pin the Fatal buff to the **buff favorites** panel (calibrate the favorites region): Fatal still appears on first sighting. Debug view shows the match inside `buff-favorites`.
- [ ] Watch the icon darken to the end: note the score at the end of the darkening (debug view) and whether the widget behaves (BuffDisappeared may arrive early; Fatal tolerates it).
- [ ] Stop triggering Fatal (leave the fight): the widget hides about 5 s after the countdown reaches 0.
- [ ] Open a tooltip or window over the icon: note whether it counts as absent and whether it re-triggers on return.
- [ ] Fatal tracker page: add "5 s before 0" and "10 s before 0" (and remove one again). In a fight the sound plays once at about 10 s and once at about 5 s on the countdown of each cycle, not twice, and each new Fatal trigger restarts them. With "alert at 0" on, the third sound plays at 0.
- [ ] Add a lead longer than what is left in the current cycle (e.g. 20 s with 15 s left): it does not play this cycle and plays from the next one.
- [ ] The sound is the built-in chime or the file chosen on the Fatal page, at its volume, not the Windows system sound.

## Quickslot bar setup and slots

- [ ] Skill notifier page > Quickslot bar: it finds the bar (alignment, columns, UI size) and the boxes over the game sit on the cells. Try right- and left-aligned, and a shortened bar.
- [ ] Change the columns or alignment in the window: the boxes follow. "It lines up" saves.
- [ ] Add a skill, Pick slot...: the grid shows each cell's picture as in game. Pick it while the skill is ready; the banner (Test) shows that icon.
- [ ] Use the skill and wait: banner, sound and glow come on the right cell.
- [ ] Change the game resolution (and UI size, then set the bar up again if the UI size changed): the skill still alerts, with no Calibrate... for it.
- [ ] Shorten the bar past a watched skill and set the bar up again: the skill shows "Slot missing" and doesn't alert; lengthen it again and it works.
- [ ] With skills boxed by an older version: they keep working, and after the bar setup they show their row and column.

## Quick menu

- [ ] "Restart as administrator now" prompts, restarts once, and the page says it is running as administrator. With "Always start as administrator" chosen, the next start prompts; clicking No starts the app normally with a note. Your settings and characters are unchanged.
- [ ] With "Ask me", each normal start asks: Yes leads to the Windows prompt, No starts normally with no further message. Started as administrator, it doesn't ask.
- [ ] Run as administrator, set an unbound key (such as F6): it opens the menu in game. Without administrator, Ctrl + / does.
- [ ] In game, press Ctrl + /: the menu opens centred over the game, and the game doesn't react to the key. Also try with the game running as administrator, if you run it that way.
- [ ] With a dozen characters the menu is no taller than with two: the left column scrolls (keys and mouse wheel), "more" counts are right, and it opens scrolled to the current character. ← → switches column and returns to where you were.
- [ ] It opens with the current character highlighted; ↑ ↓ and Enter pick, 1-9 swaps character, clicking works; afterwards the game has focus again without a click.
- [ ] Esc and Ctrl + / close it; clicking the game or Alt+Tab closes it.
- [ ] Note whether holding Ctrl for the hotkey also fires a skill bound to Ctrl.
- [ ] Holding or mashing a skill key while opening the menu doesn't pick anything.
- [ ] In a browser and in the app's Settings, Ctrl + / behaves as usual.
- [ ] General > Quick menu: set another Ctrl key and check it opens the menu in game. "Turn off" and "Back to Ctrl + /" work.
- [ ] Each "Open" entry opens its window in front of the game.

## Characters

- [ ] After updating, your watched skills are still there, under "Character 1" in the tray's Characters menu.
- [ ] New (empty): the Skill notifier page is empty. New (copy of current): same skills; removing one doesn't affect the original.
- [ ] Switch characters with the Settings window open: the list follows, and only the active character's skills alert.
- [ ] Switch while a "Glow until used" glow is showing: it stops.
- [ ] Rename and delete work; with one character there is no Delete. Quit and start again: the same character is active.

## Skill notifier glow stop and "Glow until used"

Needs a watched skill with its slot picked (Skill notifier page) and its glow on. Pick the slot again if the icon was flashing or highlighted when it was picked.

- [ ] Wait for the skill to come off cooldown and use it as soon as the white flash appears (within half a second): the glow goes almost at once (about 0.2 s after the key press) instead of playing its full length. Repeat a few times, also with the last-5 s blink setting on in the game.
- [ ] Let the skill come off cooldown and don't use it: the glow plays its normal length (fixed mode) and is never cut short by the flash fading.
- [ ] Turn on "Glow until used" for the skill: when it comes off cooldown the glow stays until you use the skill, then goes within about 0.2 s.
- [ ] Set the "Glow until used" safety limit to 10 seconds and don't use the skill: the glow fades out after about 10 s. Set it back (default 60).
- [ ] With a glow showing (either mode), minimize the game, close it, or turn Detection off in the tray: the glow stops. Save a calibration from the wizard: the glow stops.
- [ ] With a glow showing, remove the skill or untick "Glow around the cell": the glow stops. Other skills' glows keep going.
- [ ] The Test button on a "Glow until used" skill shows a glow of the Skill notifier page length (it doesn't wait for a use).
- [ ] Focus loss: with a glow showing (fixed-length and "Glow until used"), Alt+Tab to a browser: the glow goes almost at once (within about a quarter of a second, including the focus check). Banners keep showing. Repeat with General > "Hide overlay when the game isn't focused" turned off: the glow still stops.
- [ ] With a glow showing, click the MapleOverlay settings window: the glow keeps going (own windows don't count as losing focus).
- [ ] Alt+Tab to another app just before a "Glow until used" skill comes off cooldown: banner, sound and glow still appear, and the glow fades after the Skill notifier page's glow length instead of staying.
- [ ] Test buttons (Skill notifier page and Skill notifier page) still show their glow while the settings window is in front.
- [ ] If the glow ever stops right after the flash without the skill being used, note it: box the skill's cell again while the icon is at rest and retest.

## Glow style "Radiate (square pulses, from the centre)"

- [ ] Choose it for a calibrated skill and press Test, then let the skill come off cooldown: square pulses start at the middle of the icon, fill it to all four corners and fade just past its edge. Corners look barely rounded, not circular.
- [ ] Set it as the Skill notifier page's style, change the glow colour and press "Test glow". "Radiate (square pulses, from the centre)" still shows square pulses.
- [ ] With "Glow until used", using the skill fades the square pulses out.

- [ ] Record at 1440p while casting a summon: the Stop bar says it keeps about 10 s, scrubbing shows many more frames than before, and there is a frame of the buff with no number on it. Note any drop in the game's frame rate while recording.
- [ ] Box only some of the areas and icons, then "Review and save": it lists what is still to do, saves, and Home shows the same items as missing. Open the wizard again: the saved boxes are there and it starts at the first missing one.
- [ ] Clear a saved box and "Save" without redrawing it: the old one is still used.

## Calibration prompt

- [ ] Go to character select and the cash shop (or resize the game) at sizes with no calibration: each new size asks, in front of the game, with "Don't ask again for this resolution" unticked. Answer No without ticking, restart the app: it asks again.
- [ ] Tick the box (with Yes or No): that size never asks again, also after a restart; a different size still asks; the tray shows "Calibration needed" at the silenced size and Calibrate... works there.
- [ ] General lists the silenced sizes. "Forget silenced resolutions": the next time the game is at one of them it asks again.
- [ ] Untick "Ask me to calibrate when the game needs it": no size asks. Tick it again: the next new size asks.

## Redesigned screens

- [ ] After updating: watched skills, calibrations and widget positions are unchanged; each skill and Fatal have the volume and custom sound that used to be shared.
- [ ] Tray: a left click opens the window on Home; the menu has Open, status, Characters, Detection, Edit layout, Quit.
- [ ] Home: with the game closed, running, and at an uncalibrated size, each row says what is true; "Calibrate", "Set up", "Edit", "Change key" and the Detection switch work.
- [ ] Sidebar switches turn each feature off (nothing on the overlay, no alerts, no calibration questions for it) and on; the quick menu and the window agree.
- [ ] Skill notifier: set up the bar inline; "+ Add skill" adds several at once; per-skill sound, volume, colour (preset, wheel, recent) and Test work; Banner and Glow cards change what a test shows.
- [ ] Fatal page: the sound switch is off on a new install and on for someone who had a time chosen; off is silent and keeps the times. "+ Time", drag a tag's slider and remove one; "Choose file" and "Use built-in"; "Undo all changes"; the preview follows digit size.
- [ ] General > Appearance: pick a preset and a wheel colour; switches, selected buttons, the quick menu and the tray icon change at once and stay after a restart.
- [ ] Calibration window: the UI size buttons, "Retake" and ⋯ > "Load PNG" work; "Record" brings the game forward with only the Stop bar over it; "Undo this box" and "Undo all changes" bring the saved boxes back; "Review" then "Save" saves.
- [ ] General: every option is kept after a restart; add and remove a "Don't ask at" size; delete a calibration (it asks first); "Check now"; "Save debug screenshot" writes two PNGs to Pictures\MapleOverlay.
- [ ] Popups (new character, delete, calibrate, administrator) are dark, readable and do what their buttons say.
- [ ] Drag the window to its smallest size: nothing is cut off on any page.

## Keybind presets

- [ ] Skills from before presets are all there under "Preset 1".
- [ ] "+ New preset" copies the skills; change a slot in it, switch back and forth: each keeps its own slots, and alerts follow the preset shown, with no glow left over.
- [ ] The same on the Summon timers page, which has its own presets; "Clear preset" empties only the one shown.
- [ ] Rename and delete a preset; restart the app: names, skills and the chosen preset are kept. Switch character: its own presets.

## Summon timers

Calibrate with the summons out. Turn on the debug view to see the icon scores.

- [ ] With every summon off, nothing about them is asked for. Turn on Janus and Erda Shower and add a class summon: "Calibrate the icons" opens the wizard with a step for each; box them (use "Record" if needed). Test on each card shows the banner, sound and (with a slot picked) glow.
- [ ] Each summon warns once per warning time (add 30 s and 5 s to one), within about 1 s, in the buff bar and in the favorites panel; at 720p and at 1440p.
- [ ] Above a minute and below, and with the game's all-seconds setting on: the warning still comes at the right time (try a warning time over 60 s).
- [ ] Recast before the warning and after it: exactly one warning for the new cast.
- [ ] No warning from a buff with a small corner number, or from a summon dismissed before its warning time.
- [ ] The glow is on the picked slot from the warning, stops on recast, and stops when detection pauses, the game loses focus, the character is switched, the summon or the feature is switched off, or after 60 s.
- [ ] With "Glow when: it's off cooldown", nothing glows at the warning; the slot glows when it comes off cooldown and stops when the skill is used.
- [ ] "Move banner" shows a "Summon banner" placeholder apart from the skill banner; it stays where dragged, and "Reset positions" puts it back.
- [ ] With "Same, or until a set time passes", the glow stops after that time, or sooner on recast. Without a slot picked the glow chip and glow options are greyed out. In edit layout "Summon ending" is not cut off.
- [ ] With a warning at 2 s and one at -5 s: both fire about on time. With "Repeat until recast" the banner repeats and stops as soon as you recast; dismissing a summon early, or minimizing the game, gives no later warnings.
- [ ] In the wizard, "Record" brings MapleStory to the front (also when minimized) with the Stop bar in the middle of the game; Stop brings the wizard back.
- [ ] With the settings window open over the game, one click on the game puts the game on top; try several times. Alt+Tab back to the settings window: it comes to the front.
- [x] Quick menu: hold ↓ or ↑: one step at once, then after a short pause it keeps moving steadily until released (2026-12-13).
- [ ] Quick menu: open it while still holding an arrow from walking: the selection doesn't move. Held arrows work both as administrator and, with Ctrl + `/`, without; the character in game never moves while the menu is up.
- [ ] With the game in focus and a widget showing where the settings window will open, open settings from the tray and from the quick menu: the window is over the widget at once, without moving it.
- [ ] "Only on cooldown skip": a normal cooldown ending shows the banner but no glow; a skipped cooldown glows. Use the skill again while the flash is fading: it alerts again, once. A single flash never alerts twice.
- [ ] "Recalibrate icon" opens the wizard on that summon's step with no box; the new icon is the one shown and matched after saving.
- [ ] A large game window over the buffs around the warning time: note whether the warning is late or missing, and that uncovering gives no second one.
- [ ] Switch character: its own summon settings; Janus and Erda Shower are not asked to be boxed again. At another resolution or ratio they are.
- [ ] Recalibrate or resize the window while a summon is under its warning time: no second warning.
- [ ] Skill notifier page after this change: per-skill sound, volume, colours (presets, recent, wheel) and the slot picker ("+ Add skill", "Change") work as before.
- [ ] Cost: with several summons on and none out, note the debug view's milliseconds per frame.

## Burst and mini burst early warning

- [ ] On the Burst entry, set "Early" on the banner (say 10 s), the sound and the glow separately, with the screen glow off. After using the burst, each alert comes once at its own time before it is ready (the banner reads "Burst ready in 10s"), then the ready alert comes as usual.
- [ ] A time left at 0 gives no early alert; an alert that is switched off gives none even with a time set.
- [ ] Use the burst again: the early alerts come again. Using the mini burst does not set off the burst's early alerts (and the other way round).

## Window order

- [ ] With the game full screen or borderless and a widget showing, open MapleOverlay from the tray: the settings window is drawn above the overlay and the game, widgets and tint don't cover it. Do the same for tray > Calibrate... Open Settings again while it is already open (or minimized): it comes to the front.
- [ ] Trigger the recalibration prompt (launch at a new resolution, or delete the profile folder under AppData\MapleOverlay and start the app with the game running): the calibration question (Yes / No) appears in front of the game without alt-tab or minimizing, and answering it works. Yes opens the wizard, in front.
- [ ] If feasible (lower the version in the csproj, or temporarily point at a test release), the update prompt also appears in front of the game.
- [ ] After closing these windows the overlay still never takes focus and clicks still pass through to the game.

## Restart and recalibration

- [ ] Close the game with MapleOverlay running: status "Waiting for the game", overlay hidden. Start the game again: overlay and detection come back by themselves.
- [ ] Save a calibration from the wizard while the game runs: detection uses it immediately (no app restart); Fatal may restart its countdown if the icon is on screen.
- [ ] With **no calibration** at all (fresh AppData): the app asks to calibrate; declining leaves the tray at "No calibration: detection off", capture is not running and nothing crashes.

## Boss fights

Turn on the debug view (General) and watch its "Boss fight" line.

- [ ] Enter a boss: within about half a second the line says "Boss fight: yes, bar seen (right end)", with a green box on the bar. Note the resolution and UI size (Ideal or Default); at 1080p and 1440p Default the frame lines may not be found: say so if the line stays "no bar".
- [ ] Drag the map window over the portrait: the bar is still seen. Drag another window over the bar's right end only: "bar seen (portrait)".
- [ ] A phase change: during the cutscene the line says "UI hidden" and the fight stays on; after the cutscene, the fight stays on until the next bar shows (watch "bar gone N s of 20").
- [ ] Leave the boss (or kill it): the fight ends about 20 s later. A training dummy never starts one.
- [ ] App > Boss fights: set "Fight ends after" to 8 s; the debug line now says "of 8" and the fight ends about 8 s after the bar goes. It is kept after a restart.
- [ ] Fatal: set Show to "Boss fights": the icon shows only during the fight.
- [ ] Skill notifier, "Only in boss fights: Skills" on: outside a boss no skill alerts; a skill that came ready before the fight alerts once when the fight starts; in the fight skills alert as usual. Same with "Burst/Mini" for Burst and Mini burst, including their early warnings. With only "Screen glow" on, outside a boss the banner, sound and icon glow still go off but the screen glow doesn't, and it shows once at the fight's start. Ticking "Skills" shows "Screen glow" ticked and greyed. Switch keybind preset: each preset keeps its own three boxes.
- [ ] Fight-start glow for skills up since the app started: start MapleOverlay with watched skills ready and don't use them; enter a boss with no intro cutscene: each glows once as the fight starts (not only Burst). Nothing alerts when the app starts. A skill used a moment before entering and still cooling doesn't glow.
- [ ] Fight-start glow, all "Only in boss fights" boxes off: let a few watched skills (glow on, not "Skips only") and Burst come ready in town and wait for their glows to end. Enter a boss with no intro cutscene: as the fight starts (debug line "Boss fight: yes") each of them glows around its cell once, with no banner, sound or screen glow. A skill used before entering doesn't glow, nor one with glow off or "Skips only". Mini burst doesn't glow while Burst is ready. Using a glowing skill ends its glow. Leave, wait for the fight to end, enter again: they glow again.
- [ ] Fight-start glow with "Only in boss fights: Skills" on: every watched skill up when the fight starts shows its cell glow and screen glow once, with no banner or sound, also one used and come ready again in town, and after a map change or a short hide of the bar on the way in; a skill still cooling doesn't. A Burst up at the start (also one up since MapleOverlay started) shows its cell glow and screen glow, no banner or sound. Leave the boss and wait for the fight to end ("Boss fight: no"): the glows of whatever has its "Only in boss fights" box ticked stop at once; the others run on. `log.txt` has a "fight start look" line naming what was up and what wasn't, and the detection log's `look` column says why a cell wasn't (strip, number, dark). A boss with an intro cutscene: a glow that was showing comes back after the cutscene for the time it had left, and each ready skill that wasn't glowing glows once when the fight starts, not twice.
- [ ] Cost: with a bar on screen, the debug view's "detectors" milliseconds go up by under 1 ms.

## Alternative look

Needs the quickslot bar set up and a skill that changes its icon on the same slot (a stance or an upgrade), added with "+ Add skill" while it shows its normal look.

- [ ] While the skill shows its other look, click "+ Alt skill", pick the skill's slot (marked "alt") and confirm. The skill page shows an "Alt" button beside Test (and "Main" on the alternative look) that switches between the two. Give the two different glow colours, a different sound and a screen glow on one only.
- [ ] Turn "Alt skills" on beside the bar summary: the grid shows the alternative look in its slot (the main skill faint); turn it off again.
- [ ] Use the skill in its normal look and wait for the ready flash: the main skill's banner, sound and glow colour alert, not the alternative's. Then change to the other look, use it and wait: the alternative's alerts go off instead. Repeat each a few times.
- [ ] With "Glow until used" on both, use the skill: the glow ends, and only that look's.
- [ ] A skill ready as one look and then reset (a cooldown reset) as the other: the first glow ends, the second look alerts.
- [ ] Switch one look off: only the other alerts, whatever the slot shows.
- [ ] Move the main skill to another slot ("Change slot"): the alternative follows. Remove the main skill: the alternative stays as a skill of its own.
- [ ] Cost: the debug view's quickslot detector time with one skill and with a two-look slot (Release); write both in the 2026-12-17 alternative look row.
- [ ] Save a debug screenshot of each look on the slot (General > Troubleshooting) and send them for the tests. Note any ready that picked the wrong look.

## Off the game screen

Needs the quickslot bar set up and a few watched skills with a banner and sound (one with "Glow until used", one with a screen glow every time), plus Burst if you use it. Turn on the debug view and watch its "Quickslot bar" line. For the cost line, run a Release build:

```powershell
dotnet run --project src/MapleOverlay.App -c Release
```

To see what the detector saw afterwards (the `covered` column is 1 on every held frame), start it with the detection log on:

```powershell
$env:MAPLEOVERLAY_DETECTION_LOG = "1"; dotnet run --project src/MapleOverlay.App -c Release
```

```powershell
Import-Csv "$env:APPDATA\MapleOverlay\detection-log.csv" | Select-Object -Last 20 | Format-Table
```

- [ ] In game the line says "Quickslot bar: showing" and skills alert as usual (busy effects, the last-5 s blink, several skills used at once).
- [ ] Use a watched skill, then change character (character select): within about half a second the line says "gone (skill alerts held)" and any glow or screen glow goes. Stay there over 2 minutes: no banner, sound or glow at all. Pick the same character again: no banner or sound for the return, no glow comes back, and nothing glows for skills that came ready meanwhile (over 30 s away); a skill still cooling alerts only on its own flash.
- [ ] The same through the cash shop, and from the login screen (log out, wait, log in).
- [ ] Start MapleOverlay at the login screen: nothing alerts there, nor once in game.
- [ ] A short cash shop visit (under 30 s, at a resolution that doesn't change): a skill or Burst that was cooling when you went in and is ready when you come out glows on its cell only (no banner, sound or screen glow); a skill that was ready all along doesn't alert, and using it after you are back is still seen.
- [ ] **Glow through a boss cutscene:** set one watched skill to "Glow until used" (At most 30 s), one with a set-time glow of about 10 s, one with "Skips only" that you skip, and a screen glow; with Burst, an early-warning glow; with a summon, a quickslot glow at a warning. Get them all glowing, then enter a boss with a cutscene. During it: the line says "gone", the glows and screen glows go, nothing alerts. When the HUD is back: each glow shows again for about the time it had left (the "Until used" one until you use the skill, which ends it); a skill that came ready during the cutscene glows on its cell only; no banner or sound for the return. Recasting the summon ends its glow. Afterwards `log.txt` in `%APPDATA%\MapleOverlay` should show "quickslot bar gone ... N glow(s) paused" with N above 0, and no "seen used ... its glow ended" lines just before it.
- [ ] With "Only in boss fights: Skills" on: a skill that came ready while away doesn't glow on return outside a fight, and alerts once when a fight starts.
- [ ] Open a big game window over the bar (not all of it): the line stays "showing" and the cover guard holds alerts as before.
- [ ] Cost: the debug view's "Detectors" line shows quickslot-bar at well under 0.1 ms with the bar showing and under 0.5 ms with it gone (Release). Write both numbers in the 2026-12-17 cost row.
- [ ] Save a debug screenshot on character select, the cash shop and the login screen (General > Troubleshooting) and send the clean PNGs (character names blurred) for the tests.

## Scaled icons

Needs two sizes: calibrate Fatal (or a summon) completely at one, then at the other draw only the regions and skip the icon.

- [ ] At the second size the calibration checklist says nothing is missing and the icon is found in game (the Fatal icon appears, the summon warns), with no new icon boxed.
- [ ] The wizard at the second size labels that icon as scaled (the list says "Scaled", its step title says "(scaled)" and names the calibration it came from, the review screen lists it), doesn't stop at it while stepping through, and the finished save doesn't say it's still to do; boxing it for real replaces the scaled one and detection keeps working. At a size with no calibration yet, the wizard asks only for the regions.
- [ ] At a size with no calibration at all, Home lists the icons as "Scaled" (not Missing) and only the regions as missing, and the Fatal page shows the scaled icon instead of asking for calibration; after the regions are saved, Fatal is detected.
- [ ] If the scaled icon is recognised only barely (Debug view: its score stays under 0.85 while the buff shows), after about 2 s in view the app asks once whether to calibrate it at this size; "Not now" doesn't ask again this run; "Don't ask again for this resolution" silences the size.
- [ ] At two sizes with the same UI scale (for example 1280x720 and 1366x768) the icon works with no scaling at all (the picture is copied).

## Calibration wizard layout

- [ ] With many items in the list (several summons and icons), "Review and save" stays in view under the list and works without scrolling.
- [ ] While dragging out a box (an area), the magnifier shows its outline growing; on an icon step it follows the fixed box as it is dragged.

- [ ] The pinned button opens the review on the first click and saves on the second.
- [ ] Closing the wizard after drawing a box asks Save / Discard / Keep working; each does what it says.

- [ ] With the Summon notifier off, the wizard still lists its summon icons as "(feature off)", optional; one can be boxed and saved, and Home doesn't count it as missing.

- [ ] Quick menu: with the pointer resting over the presets, arrowing between characters doesn't highlight the preset under the pointer; moving the pointer does. The same goes for the menu's other rows: the pointer highlights them once it moves. Opening the menu with the pointer over it doesn't highlight the row under it either.

## Summons: only in boss fights

- [ ] A class summon with "Only in boss fights" on stays quiet (no banner, tick, sound or glow) at its warning times outside a boss fight, and warns normally during one. Janus and Erda Shower don't show the switch.

## Cost

- [ ] Task Manager (or Resource Monitor) with detection running at the default 15 fps: note MapleOverlay's CPU and GPU use and the game's frame rate with and without it. The debug status block shows milliseconds per frame (expected well under 5 ms).
- [ ] Fresh frames (2026-12-22): against the last release, a skill's ready alert, a summon's countdown and the Boss Bind countdown feel no later (they should be slightly earlier), and the app's CPU in Task Manager is the same standing still and in combat.
- [ ] With the debug view on, note its extra cost (it redraws about 5 times a second).
- [ ] Per-detector cost (Release build, game in front, detection on, standing still and then in combat): note the debug view's "Detectors" line (each detector's ms per frame) and the "Per frame" line at 720p and at 1440p.
- [ ] Buff bar at high resolutions (Release build, 2560x1440, Default and then Ideal UI): with summons, a burst icon and other buffs showing, note the "Detectors" line's buff-bar time standing still and in a boss fight. It should be about the 720p figure (about 4 ms), not 8-19 ms, with no jumps when a countdown changes. Check a summon's countdown is still read (its warning fires on time) and Fatal is still found in the buff bar and favorites. Write the numbers in the 2026-12-17 high-resolution row. Then, with no buff showing at Default UI, buff-bar should be about 4.5 ms (absent buffs every sixth frame, Fatal every second), and Fatal's widget should still start as soon as Fatal shows.
- [ ] Capture crop (Release build, game in front, detection on): note the debug view's "Per frame" grab time and the app's CPU at 1080p or 1440p and compare with a build from before the change (`git stash` or the last release). The grab should be clearly lower; write both numbers in the 2026-12-16 decisions row. Also: with the game left alone, the app's CPU should no longer jump every 3 s.
- [ ] Capture crop, still working: Fatal's icon is found in the buff bar and in the favorites; a summon's countdown is read (the number at the icon's edges); a skill's ready flash alerts and its glow stops on use; Burst and Mini burst alert; cover the quickslot bar with a game window and no alert fires. Save a debug screenshot and open Calibrate: both show the whole game (they use their own full capture).
- [ ] Capture crop, changes while running: add and remove a watched skill, switch a keybind preset, save a calibration, resize the game window, and switch the in-game UI size at 1080p or 1440p (the app notices it within about 10 s): detection carries on each time, with no stuck "missing" icon.

## Log, single copy and icon

- [ ] Start MapleOverlay twice: the second says it is already running and quits.
- [ ] "Restart as administrator now" and "Always start as administrator" still end with one running copy; then start it normally again: "already running", with no Windows prompt.
- [ ] `log.txt` in the settings folder has a "starting" line for this run.
- [ ] The published `MapleOverlay.exe` and the settings window show the orange "M" icon.

- Burst/Mini burst banner: add two early warning times and a countdown of 5 s with the tick sound on; check each time warns once, the banner counts 5, 4, 3, 2, 1 with a tick each second, and nothing repeats until the next cooldown.

## Detect character

- [ ] With two characters named as in game: on a field map, press D in the quick menu; the app switches to the character on screen within about a second and a "Switched to ..." banner shows. Repeat from the ◎ button beside the picker and from a keybind set on the General page (the keybind does nothing while another window is in front, and is off until set).
- [ ] A character the app doesn't know: the chooser opens once with the name read; pick an existing character, detect again, and no chooser opens. "Create new character" makes it and switches; "Don't ask again" changes nothing and asks no more; Cancel asks again.
- [ ] Rename a character to something else (a class), add its in-game name in General > Character detection > Names, and detect: it switches to that character. Remove the entry and the chooser asks again.
- [ ] At the character select screen or a loading screen: nothing changes and the banner says it couldn't read a name. With the game minimised the ◎ button says the game isn't in view.
- [ ] Set "After a detection" to "Show nothing": detection still switches, with no banner.
- [ ] Fatal's countdown and running summon timers keep going across a switch; no new alert for a skill that was already ready.
- [ ] Try at 720p, 1080p and 1440p and both UI sizes, and with the expanded UI.
- [ ] General > Character detection > "Detect automatically" on: change between two characters and each switches within a few seconds, with a banner.
- [ ] Pick another character by hand, then change map and channel: the pick stays.
- [ ] Open the chat box, watch a cutscene, visit the cash shop and walk around a bright map: nothing switches by itself (`log.txt` shows few "Automatic character detection" lines).
- [ ] A character the app doesn't know: nothing happens and no window opens.
- [ ] Detection > Screen Reading > "Name check every" at 5 s: a switch takes about 10 to 15 s; at 0.5 s about 1 to 2 s.
