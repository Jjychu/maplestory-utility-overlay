# Feature Brief: Summon timers

_Agreed 2026-12-13 in a planning thread with the maintainer. Planning only; no code yet._

## Goal

While mobbing, warn the player a number of seconds they choose before Janus, Erda Shower or one of their class summons runs out.

## What shows on screen

Seen on two of the maintainer's screenshots taken about 13 seconds apart (not committed):

- Each active summon has a timed icon with a large yellow countdown number on it. In those screenshots Erda Shower sat in the main buff bar, and Janus and a class summon in the buff favorites panel. The app searches both.
- The number is shown as `1:56` above a minute and `35` below. With the game's all-seconds setting on, a time over a minute is shown in seconds only (`116`).
- Some other buffs show a small number in a corner of the icon. That is minutes and is not a countdown to read.

## Approach

- Find each summon's icon in the buff bar and buff favorites, as the Fatal tracker does.
- Read the countdown number on the icon. No durations are entered, so duration bonuses and recasts need no setup.
- Alert once per cast, when the number reaches the player's warning time. A number that jumps back up means a recast and arms the alert again.
- An icon that disappears before the warning raises nothing.
- The app carries its own digit shapes, so digits need no calibration step (built and proved on the golden screenshots; see Open questions).

**Alerts.** Each summon has a banner and a sound, set up like the skill notifier's, and an optional glow on a quickslot the player picks. The glow starts when the warning fires and stays until a recast is seen on the icon, for at most 60 seconds. It also stops where skill glows stop (detection paused, game not focused, character switched). Without a picked slot there is no glow.

**Characters.** Every summon setting is per character, Janus and Erda Shower included: on/off, warning time, banner, sound, glow and slot, and which class summons the character has. Copying a character copies them. The feature's own switch (sidebar, quick menu) is global.

**Calibration.** Icons belong to the resolution and ratio, not to a character. Janus and Erda Shower are boxed once per calibration and used by every character; a new resolution or ratio needs them boxed again (where Default and Ideal draw the same, one calibration serves both). Class summons are boxed the same way and only used by the characters that added them. An icon only shows while its summon is up, so the wizard's record-and-scrub (as for Fatal) is used.

## Scope

- **In:**
  - Janus and Erda Shower always offered; class summons the player adds.
  - Per summon: on/off, warning time (default 10 s), banner, sound, glow (colour and style), Test.
  - The countdown reader, matching that ignores the changing number, the wizard steps and the settings page.
- **Out for now:** an on-screen countdown, telling mobbing from bossing (the player switches the feature off from the quick menu), and the rebuff reminder, which can reuse the reader later.

## Likely files

- `Vision/BuffBar/`: matching that ignores the number's area; a countdown reader that publishes the existing `BuffTimerRead` event (T15 in the roadmap).
- `Features/Summons/`: the new module and its settings page.
- `App`: module registration (and the list of modules that keep per-character data), detector wiring, wizard steps for added summons, and the quickslot slot picker, which moves here from `Features/SkillNotifier` so both modules can use it (features can't reference each other).
- `Core`: whatever contract the module needs to open the slot picker.
- Tests: golden screenshots 03, 08 and 09 already show icon timers.

## Acceptance criteria

1. With Janus, Erda Shower and a class summon set up, each alerts once per cast, within about 1 second of the chosen time.
2. `1:56` and `116` both read correctly, above and below a minute.
3. A recast before or after the warning gives exactly one warning for the new cast.
4. No alert comes from a corner number, an icon that disappeared, or a single misread frame.
5. It works at 720p and 1440p, with the icon in either panel; switching the feature or a summon off stops its alerts.
6. The glow appears on the chosen slot when the warning fires and stops on recast.
7. Each character keeps its own summon settings. Switching character never asks to box Janus or Erda Shower again; a new resolution or ratio does.

## Open questions

- Do the icons flash or change look in their last seconds? That could affect reading.
- ~~Can the digits be read reliably at 720p?~~ Yes on still screenshots (2026-12-13): every countdown in the golden screenshots reads correctly at all covered sizes. Not yet checked: live play, and the all-seconds format on a real screenshot.

## Needed from the maintainer to build it

Two full-size PNGs at 720p. Names are blurred before anything is committed.

1. With the all-seconds setting on, while Janus, Erda Shower and/or a class summon are up and at least one shows more than 99 seconds (also gives the summons' own icons as test fixtures).
2. One of those summons with under 10 seconds left, to see whether its icon flashes or changes look.
