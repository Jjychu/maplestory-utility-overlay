# MapleStory Utility Overlay — Spec

_Last updated: 2026-12-10. Written from an interview with Justin; the repo had no code yet. Items marked *(inferred)* are my assumptions and need confirming._

## Purpose

A Windows desktop overlay that sits on top of the MapleStory (GMS, PC) window and gives players better, more visible information during fights than the game itself provides. It is a collection of small utilities, built so new utilities can be added easily later. It is meant for other players to install, not just personal use, and is also a portfolio/resume project.

## Core features

The overlay is a host for independent **feature modules**. Initial modules, in priority order:

1. **Fatal tracker**
   - Watches the buff bar for the Fatal (special node) buff icon.
   - When the buff appears, shows a Fatal icon on the overlay with a countdown to the next trigger.
   - Fatal triggers every **30 seconds, measured from the start of the previous trigger**.
2. **Better skill notifier**
   - Players pick skills from their quickslots to watch.
   - When a watched skill comes off cooldown, the overlay alerts in a more eye-catching way than the in-game notifier: either a banner styled like the in-game notifier but placed somewhere more visible, plus a sound, or a screen flash *(final style not decided)*.
3. **Rebuff reminder** *(lower priority; details to be discussed later)*
   - Some buffs don't last a whole fight. When a watched buff disappears, or is about to, prompt the player to rebuff.

## Out of scope

- Pressing keys, macros, or any automated input to the game.
- Reading or writing game memory, injecting into the game process, or intercepting network traffic. The overlay only reads the screen.
- Platforms other than Windows; versions other than GMS on PC (no MapleStory M, KMS, private servers).

## Tech stack

**Chosen and confirmed 2026-12-10.**

- C# on .NET 8, WPF for the overlay UI.
- Screen capture: Windows Graphics Capture API *(inferred)*.
- Image matching: OpenCvSharp (template matching of buff and quickslot icons) *(inferred)*.
- Distribution: self-contained single-file `.exe` *(inferred)*.

## Architecture *(inferred)*

```
Capture  ──frames──▶  Detectors  ──events──▶  Feature modules  ──▶  Overlay UI
(game window)        (buff bar,               (Fatal, Skill          (transparent,
                      quickslots)              notifier, Rebuff)      click-through,
                                                                       always on top)
```

- **Capture service:** finds the MapleStory window and grabs frames of it at a fixed rate.
- **Detectors:** shared, reusable readers for screen regions (buff bar, quickslots, in-game notifier). They turn pixels into events like "buff X appeared/disappeared" or "skill Y ready".
- **Feature modules:** each feature implements a common interface (enable/disable, settings, handle events, render its widget). Adding a feature means adding a module, not changing the core.
- **Overlay window:** a transparent, always-on-top, click-through WPF window aligned to the game window, which hosts each module's widgets.
- **Settings:** per-user config file with enabled modules, watched skills/buffs, alert style, sound, and widget positions.

## Data model *(inferred)*

- `AppSettings`: global options plus a settings block per module.
- `FeatureModule`: id, name, enabled, settings, widget.
- `IconTemplate`: id, name, reference image, the region it's found in (buff bar / quickslot).
- `WatchedSkill`: quickslot position or icon template, alert style, sound.
- `FatalState`: last trigger time; next trigger = last trigger + 30 s.
- `WatchedBuff` (rebuff): icon template, warn-before seconds. *(details TBD)*

## Constraints

- Screen-reading only: must not trip anti-cheat or break Nexon's terms of service.
- The overlay must not steal focus or block clicks to the game.
- The game likely needs to run in windowed or borderless mode for an overlay to show on top *(inferred)*.
- Detection must work across UI scales and resolutions players use *(inferred)*.
- Low CPU/GPU cost so it doesn't hurt game performance *(inferred)*.
- Easy to add new feature modules.
