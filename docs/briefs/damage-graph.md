# Post-fight damage graph

Step 1 is built ([build notes](damage-graph-build.md)); step 2 is designed below, and its part "What gets recorded" is built (2026-12-29). Written 2026-12-28 from a design thread with the maintainer. Reading the game's Battle Analysis (BA) total was tested first with a throwaway script outside the repo, and passed (see "What was tested").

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

Settled with the maintainer from a mockup drawn from two recorded fights. It is two pieces that can be built apart: **the graph window** and **what gets recorded**.

**The graph window**
- One graph, about 2 minutes to a screen width, with time below. Damage is a solid blue line with its scale on the left; boss HP is a dashed orange line with its scale on the right. The burst is shaded yellow and the mini burst violet, over the whole height, with their names on top.
- **Options**, remembered between fights:
  - Damage: **per second** (default, averaged over 3 s) or **total**.
  - Boss HP: **overlaid** on the damage (default) or in a graph of its own under it.
  - **Flip** for each line on its own, which turns its scale upside down. Total damage with the boss HP flipped lie on each other in a solo fight, which shows whether the two were read well.
  - **Join phases** (only when the HP jumped back up; on by default): HP counts down over all phases, e.g. 300% to 0% for three. A line marks each phase.
- **Skill uses are drawn on the damage line** as small round icons (the skill's own picture; a coloured number without one), stacked upwards, or under the line near the top edge, where they would cover each other. Many uses in a second are normal, because of skips. A button for each skill hides or shows it.
- **Buffs, summons and the bind** are bars in rows under the graph, one row each (bind, Gene Iframe, Fatal and so on). One that was up when the fight began runs from the start.
- Pointing at the graph reads that moment: time, damage per second, total so far, boss HP, skills used.
- **Table** under it: one row for each burst and mini burst (time, damage, share of the fight, boss HP lost), then the rest and the whole fight. HP lost adds up over the phases.
- A time that wasn't read is a gap in the line, labelled, and marked in the table. Burst windows run from the use for the seconds set for that burst. Two burst marks within 1.5 s of each other mean a use of unknown kind and are shown as such.

**What gets recorded**
- The Damage Graph page gets a **list of its own**, "Recorded skills", for each character: slots picked on the quickslot grid, recorded in fights and never alerting. What the other features already watch is recorded as before, so a skill in both is recorded once.
- **Skills with charges** (ascents) show how many are left in the slot's bottom right corner, and don't go dark on every use. For a skill marked as having charges, each step the count goes down is a use. The Charge Tracker's reader (`IChargeWatcher`, `ChargeCountRead`) reads that number on any slot. A charge that comes back in the same moment as a use hides it.
- **Buffs and summons** (such as Gene Iframe) set up in the Summon Notifier or Charge Tracker are recorded already. The list says so and shows which they are.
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
