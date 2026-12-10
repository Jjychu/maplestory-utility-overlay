# Decisions & Status

## Status

- **Built:** nothing yet. The repo has only a README.
- **In progress:** project docs (this file, spec.md, CLAUDE.md).
- **Next:** project skeleton (overlay window + capture), then the Fatal tracker, then the skill notifier. Rebuff reminder after those.

## Decisions

| Date | Decision | Why | Alternatives rejected |
|------|----------|-----|-----------------------|
| 2026-12-10 | Target GMS on PC, Windows only | That's what Justin and the intended users play | MapleStory M, KMS, private servers, Mac/Linux |
| 2026-12-10 | Built for other players to install, not just personal use | Wider usefulness; also a resume project | Personal-only tool |
| 2026-12-10 | Read the screen only (buff bar, quickslots); never read memory, inject, or send input | Stay clear of anti-cheat and Nexon's ToS | Memory reading, DLL injection, packet sniffing |
| 2026-12-10 | No auto key presses or macros | Same as above; it's an information tool, not a bot | Auto-rebuff, macro features |
| 2026-12-10 | Plugin-style architecture: each utility is an independent feature module | Justin wants it easy to add features later | One monolithic app |
| 2026-12-10 | Feature priority: Fatal tracker, then skill notifier, then rebuff reminder | Rebuff is lower priority and still being designed | — |
| 2026-12-10 | Fatal timer: next trigger is 30 s after the start of the previous trigger | How the Fatal node works per Justin | — |
| 2026-12-10 | Skill notifier: players pick skills from their quickslots to watch | Lets players choose what matters to them | Only mirroring the in-game notifier |
| 2026-12-10 | Stack: C# / .NET 8 + WPF | Clean click-through overlay windows, fast capture, single-file .exe with fewer antivirus false positives; C# is close to Java, which Justin knows | Python + PySide6 (large bundle, PyInstaller AV flags), Tauri (capture/matching in Rust) |

## Known issues

- None yet (no code).

## Gotchas

- Overlays generally don't draw over exclusive fullscreen games; players will likely need windowed or borderless mode *(inferred)*.
- Template matching depends on UI scale and resolution; icon templates may need scaling or per-resolution sets *(inferred)*.
- Fatal's 30 s timer counts from the start of the previous trigger, not from when the buff ends.

## Open questions

- Skill notifier alert style: banner like the in-game notifier in a more visible spot plus sound, or a screen flash? Configurable?
- How does the overlay tell that a quickslot skill is off cooldown (cooldown shading clearing, the in-game notifier banner, or both)?
- Rebuff reminder: which buffs, how they're chosen, and how early to warn.
- Does the Fatal tracker need anything per class or node level, or is 30 s universal?
- Supported resolutions / UI scales, and windowed vs borderless vs fullscreen.
- Distribution: GitHub Releases? Installer or portable .exe? Auto-update?
- License for the repo.
