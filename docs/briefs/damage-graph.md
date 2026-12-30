# Post-fight damage graph

Step 1 is built ([build notes](damage-graph-build.md)); step 2 is designed below; its part "What gets recorded" and the new graph window with movable rows (A1, A2) are built (2026-12-29). Written 2026-12-28 from a design thread with the maintainer. Reading the game's Battle Analysis (BA) total was tested first with a throwaway script outside the repo, and passed (see "What was tested").

- **Goal:** after a boss fight, show what happened in it: the player's own damage per second and the boss's HP % over time, with the burst, mini burst and bind windows shaded and a mark where each watched skill was used. It answers "where did my damage come from, and what did I waste" without a video.
- **Approach:**
  - **Damage line (the main line):** read BA's "Total Damage" from its small panel and draw the change between readings as damage per second. BA updates about once a second, so one read a second or a little more is enough. Each reading is a full total, so a missed one leaves a gap and no error adds up.
  - **How the total is read:** from about 100T the number runs into the "Total Damage" label, but the game draws it **on top of** the label in one solid colour, (228, 255, 0) at 720p. So only the solid-colour pixels are kept and matched to digit pictures from right to left, starting at the `k`. Every frame is read on its own; nothing is guessed from earlier readings. A total counts only if every glyph matches; anything else is "unsure" and becomes a gap. A total lower than the last one in the same run is also refused. "0" is drawn without the `k` and needs its own rule.
  - **Boss HP line:** read the HP % number under the boss's portrait (0.1% steps). It looks the same on every bar colour. *(Changed 2026-12-29: the plan was to read the bar's fill, which is finer, but that needs to know how many layers are stacked in it, a guess for every bar not seen yet.)*
  - **Solo and party:** the graph is for both (the maintainer plays mostly solo). The damage line is always the player's own, from BA; the HP line is the boss's, so in a party it includes everyone's damage. The two are never used to correct or refuse each other, so nothing depends on knowing which it is. Solo, comparing them is a way to test the readers.
  - **Windows and marks:** from events that exist (`SkillUsed`, `BuffAppeared` / `BuffDisappeared`, `BossBind*`). "In burst" is worked out inside the Skill notifier today; it moves to a shared home in Core or `Features/Common`, as features must not depend on each other.
  - **Start and end:** `BossFightStarted` / `BossFightEnded`. With no boss bar (the training dummy) a run starts and stops with BA's own timer.
  - **Showing it:** each fight is saved. A "Fight ready" banner and the tray open it; it never opens by itself over the game. Under the graph, a table gives damage and boss HP lost for each burst.
  - **Gaps are shown as gaps:** cutscenes hide the panel, other windows can cover it, and the player may not have BA open or running. The app never fills a gap with a guess. The first total after a gap gives the damage over the whole gap, shown as an average and marked as such.
  - **BA's full window** (its green "+") hides the small panel while open. It shows the exact total with nothing overlapping, and damage by skill. Reading it is left for later.
- **Scope:**
  - In: the BA total reader, the boss HP reader, a fight recorder, saved fights, the graph window with its table, the "Fight ready" banner and tray entry, a switch and settings page.
  - Out: damage by skill, other players' damage, live DPS on the overlay, uploading or sharing, starting or resetting BA for the player (that would be input to the game).
- **Order:**
  1. Fight recorder with both readers, saving to a file, and the checks below on real fights.
  2. The graph window, windows and marks, and the burst table.
  3. The banner, tray entry and list of saved fights.
- **Likely files:** `src/MapleOverlay.Vision/BattleAnalysis/` (new), `src/MapleOverlay.Vision/BossBar/` (`BossHpDetector`, beside `BossBarFinder`), `src/MapleOverlay.Core/Events/DetectorEvents.cs` (new reading events), `src/MapleOverlay.Features/DamageGraph/` (new: recorder, saved fights, settings), `src/MapleOverlay.Features/SkillNotifier/` (the "in burst" logic moves out), `src/MapleOverlay.App/` (graph window, page, tray), the matching tests.
- **Acceptance criteria:**
  - On lossless frames the BA reader gives the right total or "unsure", never a wrong total, below 100T, from 100T and above 1,000T. Automated tests use fixtures cropped to the BA panel, which the maintainer sees before they are committed.
  - The same holds in a real boss fight, at 720p, 1080p and 1440p on both UI sizes, and with the panel moved.
  - Boss HP is the number under the portrait, read exactly or not at all, on the red and pink bars.
  - A cutscene, a covered panel and a closed BA each show as a gap, not as zero damage.
  - It works the same solo and in a party, with no setting for it; the burst table and graph label the HP line "Boss HP", never as the player's damage.
  - The readers together use under 1% of one core in a Release build, measured with the profiler (`MAPLEOVERLAY_PROFILE=1`).
  - Nothing opens over the game by itself, and nothing is ever sent to the game.
- **Open questions:**
  - What do phase changes and healing do to the HP line?
  - A change of phase that hides the boss bar for longer than the boss fight's end time (15 s unless changed) saves each phase as a fight of its own. Should the graph join them?

- **Settled while building step 1 (2026-12-29):** the panel is searched for by its "Total Damage" label, with no calibration; every fight is kept; BA already running before the fight counts from its last total before it. BA usually stops when a boss changes phase; once the player starts it again, its whole total is added. A boss fight ends at the last HP reading, or at the last new damage shown up to 2 s after it (BA updates about once a second).

## Step 2 design (2026-12-29)

Settled with the maintainer in two rounds: first from a mockup, then from pictures of the first window (which this replaces). Built in this order, with pictures and feedback after each: **A1** the window with the chart first *(built)*, **A2** movable rows, **A3** comparing bursts, **B** the settings page, **C** saved fights with a picture.

**A1. The graph window: the chart first** *(built 2026-12-29)*
- The chart is the main thing by far: the full width and nearly all the height, growing with the window. Everything else is thin or folded away.
- **On top:** older and newer fight, the fight in a line, and quick buttons for damage, boss HP and each skill (picture, colour, number of uses). Pointing at a skill's button makes its lines stand out.
- **"Show and colours"** opens a panel: show or hide each line, each shaded time and each skill, with a colour of its own (and back to default); flip each line; boss HP in its own graph; join phases. All remembered. Damage per second and total damage can be on together. At first the total and the shading of the bind and of buffs are off; bursts are shaded.
- **Skill uses** are thin lines in the skill's colour, all in one thin row of their own right under the chart. The burst shading runs down through it. A skill keeps its colour from fight to fight.
- **Bind, buffs and summons** are thin bars in rows below, always there.
- It opens on the whole fight. The mouse wheel zooms at the pointer, dragging moves along.
- **"Damage by burst"** is folded under the chart, with damage while the boss was bound. Stretches of 3 s or more without damage are striped in the chart and added up under the table. What wasn't read is never one.

**A2. Movable rows** *(built 2026-12-29)*
- Drag a row by its grip: above, below or **over** the chart. Drop a row or one skill on another row to combine them; drop a skill between rows to give it its own. One skill is dragged by its button on top; one skill or buff can also be pulled up or down out of a shared row by its line, dot or bar.
- Drag a row's lower edge (under the chart also its upper edge) to resize it, up to a maximum. Each row of skills shows **lines or dots**. Uses of the same skill whose dots would touch become one bigger dot with the count in it, up to twice the size; zooming in takes them apart.
- Grips and buttons only show while pointing at a row. "Reset rows" puts all back.
- Every line, skill, shaded time and bar has an **opacity** beside its colour, and so has the background of rows on the chart.
- A buff has two switches on one line, "Row" and "Shade". Only **Burst** and **Mini burst** are shaded as bursts; their buffs have no rows, and a burst wins over a mini burst it overlaps.
- Right-clicking a row, a skill, a buff, a quick button or the chart opens a menu with what can be done there, "Split into separate rows" among it.
- A row keeps its pictures left of the chart wherever it lies.
- Bind and buff bars move, resize and combine with each other the same way, but not with skills.
- Remembered for each character, so new fights save the app's own number for the character (never the name). A skill with no place yet joins the first row of skills. A row whose skills weren't used in a fight is hidden for that fight.

**A2b. Polish** *(built 2026-12-29, from a mockup with switches; replaces what A1 and A2 say about the same things)*
- The scales of DPS, total damage and boss HP are all on the left, side by side with slashes, in the colours of their lines and at the same grid lines. Pictures and names of the rows are on the right; long names end in "…".
- On top only DPS, total damage and boss HP; no buttons for skills. DPS is the average of the last x seconds (5 at first) or of the whole fight so far.
- DPS has a light fill, boss HP is thin, bursts are fainter with a strip, their damage and share. Few grid lines at first, more on request.
- Colours open in a small card, opacity goes in steps of 1%. A click on the fight's line lists all fights by day.
- Buttons for zooming and moving along, and a lock that keeps the rows in place.
- Options (fill, row lines, HP apart, phases, flips, grid lines) are on the line of the quick buttons. "Show and colours" has skills, buffs and "Unused" in drop-downs and can have its own window.
- Buffs that share a row are on one line, divided where they overlap; "Stack" puts them under each other. The chart's right and lower edges can be dragged.
- "Phases" picks which boss phases are shown and whether DPS, total damage and HP go on over all of them or start over in each.
- 5 s or more without an HP reading is a transition: shaded, named, and a new phase after it, also when both phases share one HP bar *(built 2026-12-29)*.
- Not taken from the mockup: big numbers in the header, quieter buttons, a colour of its own for each buff.

**A2c. Stats, recordings, transitions** *(built 2026-12-29; what each does is in the spec)*
- "Stats" opens a panel beside the graph *(a window until 2026-12-30)*: the main numbers, a list of the bursts, mini bursts and times between them, then skills, and buffs and binds. A part picked in the list or on the graph is marked in both, and an open recording goes to it.
- "Recording" links a video of the fight, which plays beside the graph with a line on it at that moment.
- DPS never counts transitions; "Fold transitions" also takes them out of the timeline. Leave it off to have the times match a recording.
- Graphs and lists name the character a fight was recorded on.

**A3. Comparing bursts:** folded under the chart; damage of the bursts laid over each other from their first second, also with bursts of other fights.

**B. The settings page** *(built 2026-12-29, before A3)*
- The last fight on top, with "Open graph" and "Saved fights". Then one list, "What gets recorded", in two parts: skills, and buffs and summons, with "+ Skill" and "+ Buff or summon".
- What another feature records is in the list with its name on it ("From Skill Notifier"). What is switched off there is greyed out, "Off in Skill Notifier, not recorded", with a **Record** button that adds it to this list with the same slot or icon, name and picture.
- "+ Buff or summon" adds a row whose icon is boxed in calibration. It is only recorded and never alerts.
- A line says that damage, boss HP and the bind are always recorded. "Setting up the game" is folded at the bottom.

**C. Saved fights** *(built 2026-12-29, before A3; deleting goes to the Recycle Bin)*
- A window of its own: fights by day with a small picture, time, length, damage and HP. The picked one has a large picture, rename, "Open graph", "Delete picture" and "Delete fight"; "Open folder" is here.
- Fights can be sorted into groups (folders), chosen in a column at the left under "Recent", and several picked at once. Graphs of several fights open in own windows or two in one, which are pointed at together and have one bar that moves both, with a Sync button. *(added 2026-12-29)*
- The app takes one picture of the game window when a boss fight starts (not for the dummy), 1280 wide, about 200 KB. It shows character names and chat, so it stays on the PC, can be deleted apart from its fight, and can be switched off ("Picture at the start"). The fight is saved also if the picture fails.
- The player sets the shortest fight to save (10 s at first, boss fights and runs alike), and banners say that recording has started and that the fight was saved (each can be switched off); their place and time are a card on the Banners page.
- "Setups" in the graph window saves the look under a name and uses it again on any fight.

**What gets recorded**
- The Damage Graph page gets a **list of its own**, "Recorded skills", for each character: slots picked on the quickslot grid, recorded in fights and never alerting. What the other features already watch is recorded as before, so a skill in both is recorded once.
- **Skills with charges** (ascents) show how many are left in the slot's bottom right corner, and don't go dark on every use. For a skill marked as having charges, each step the count goes down is a use. The Charge Tracker's reader (`IChargeWatcher`, `ChargeCountRead`) reads that number on any slot. A charge that comes back in the same moment as a use hides it.
- **Buffs and summons** (such as Gene Iframe) set up in the Summon Notifier are recorded already; those of the Charge Tracker only with "Each use takes 1 off" on. The list says so and shows which they are.
- The saved fight keeps each recorded id's name, so an old fight still reads well after a skill is renamed or removed. Never the character's name.

## What was tested

The maintainer's training dummy at 720p, lossless frames of the game window, 2026-12-28. The digit pictures came from three frames of the first run.

| Sample | Frames with a total | Read with every pixel matching | Wrong or unsure |
|---|---|---|---|
| 30 s run, up to 387T | 188 | 188 | 0 |
| 3.5 min run, up to 2,765T | 191 (136 above 1,000T) | 191 | 0 |

- Twelve totals of the second run and a sample of the first were also checked by eye. No total fell during a run. The biggest jump between two readings about a second apart was 58T.
- Above 1,000T the format stays the same (`2,205,460,638,112k`) and grows to the left over the label.
- On 1,000 made-up totals above 1,000T, drawn with approximate spacing over the real label, 872 were read right, 128 were unsure and none was wrong.
- A video of a real boss fight, read by eye only, showed the same format and two moments with the panel hidden. At three points, BA damage against HP lost gave the same boss HP to within about 1%, on a single-layer red bar.
- **Not tested:** other resolutions and UI sizes, a moved panel, lossless frames of a real boss fight, the cost in the app, the boss HP reader. The reading took 3.9 ms in unoptimised Python, which says little about the app.

The recordings show character names, so they stay outside the repo.
