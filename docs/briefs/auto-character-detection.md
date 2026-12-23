# Feature Brief: automatic character detection

Agreed and built 2026-12-22 (not checked in game). Built as a frame watcher rather than a pipeline detector (see decisions.md). Replaces part 2 of [transition-guard-and-auto-switch.md](transition-guard-and-auto-switch.md), dropped 2026-12-13.

## Goal
The right character's settings load after the player changes characters in game, without pressing anything.

## Approach
- A switch on the General page's "Character detection" card, off by default.
- A second switch chooses whether an automatic switch shows "Switched to …"; on by default.
- A small detector looks at the name area about once a second, at the name-coloured pixels only, so map movement behind the status bar doesn't count.
- When those pixels change and then hold still for two checks, the name is read with the existing reader, off the capture thread.
- It switches only if two reads match the same known character, and only if that differs from the last character detected, so a manual pick stays until the next in-game character change.
- An unknown or unreadable name is silent: no chooser, no hint, no saved miss picture. The D key and the ◎ button work as they do now.
- It works only while detection is on.
- A switch rebuilds the detectors and stops glows, as a manual switch does.
- The detector declares the name area in its regions of interest, as capture reads back only declared regions.

## Scope
- **In:** the two settings, the change check, the automatic read and switch, the message.
- **Out:** reading level or class, creating characters automatically, detecting while detection is off.

## Likely files
- `src/MapleOverlay.Vision/CharacterName/`: the change detector
- `src/MapleOverlay.App/Characters/`: detection, settings and their view
- `src/MapleOverlay.App/Pipeline/`: registering the detector
- `docs/spec.md`, `docs/decisions.md`

## Acceptance criteria
- Changing between two known characters switches within about 3 s of the status bar appearing.
- A manual pick survives map and channel changes.
- Loading screens, cutscenes, the cash shop and an open chat box change nothing.
- An unknown character changes nothing and opens no window.
- On one character the name is rarely read again, also on bright, busy maps.
- The check's cost per frame and the extra capture cost are measured (the check is expected under 1 ms; neither is measured yet).
- With the switch off, nothing reads or captures the name area.

## Open questions
None.
