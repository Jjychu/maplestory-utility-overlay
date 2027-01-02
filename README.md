# MapleStory Utility Overlay

A small Windows overlay for MapleStory (GMS, PC). It shows alerts on top of the game (a Fatal timer, burst reminders, bind ending, skills coming off cooldown) and graphs your damage after a boss fight. Make staring at your hotbar a little more fun again!

> This is an unofficial fan project. It is not made by, endorsed by or affiliated with Nexon. MapleStory is Nexon's game. Use it at your own risk. The app only reads the screen, but no promises it won't affect your account.

<p align="center">
  <img src="docs/images/hero.gif" width="600" alt="The overlay in game: the Fatal countdown runs out and resets to 30 while stacked &quot;Available&quot; banners, glowing quickslots and a glow along the screen's edges mark skills that are off cooldown.">
</p>

**It only reads the screen.** The overlay takes pictures of the game window and looks for icons. It never reads game memory, never injects into the game, and never sends keys, clicks or macros to it. It captures the game the way Window Capture does in OBS, but it also recognizes icons and alerts you, which OBS doesn't.

## Install

You need Windows (tested on Windows 11) and MapleStory (GMS, PC) in **windowed or borderless** mode. Exclusive fullscreen doesn't work.

1. From [MapleOverlay 1.0.0-beta.10](https://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.0.0-beta.10), download `MapleOverlay-1.0.0-beta.10-win-x64.zip`.
2. Unzip it and run `MapleOverlay.exe`. There is nothing else to install.
3. The build isn't signed, so Windows may show "Windows protected your PC". Choose **More info > Run anyway**.

This is a **beta**, so some features may not work perfectly. The app tells you when a newer release or beta is out, and never downloads anything by itself.

**Tip:** with the game's **UI Size** on **Default Ratio**, small buff times in an icon's corner can go unread for a few seconds. **Ideal Ratio** reads better.

## Features

### Alerts

- **Skill Notifier:** a banner, sound, quickslot glow or screen effect when a skill is ready again, or only when its cooldown is skipped.
- **Burst and Mini Burst:** the same alerts for your burst sequences, with optional warnings up to 30 seconds ahead.
- **Summon Notifier:** warns you when Janus, Erda Shower, a class summon or a buff is running out.
- **Fatal Tracker:** a 30-second countdown to the next trigger.
- **Charge Tracker:** shows a skill's charges or a buff's stacks large, and alerts at the number you choose.
- **Boss Bind:** tells you before your bind on a boss ends (off until you turn it on).
- **Banner Styles:** eight new looks besides the classic one, with your own colour and opacity, chosen per banner.
- **Screen Effects:** glowing frames, petals, fireworks and more, which you can layer and save as presets.

### Damage Graph

*Still new and little tried in game; off until you turn it on.*

<p align="center">
  <img src="docs/images/damage-graph.png" width="800" alt="The damage graph of a 19-minute boss fight: damage per second with a peak at each burst, total damage and boss HP across three phases, and the skills used in a row underneath.">
</p>

- Logs each boss fight or training run and graphs damage, DPS and boss HP, with your bursts, skills and buffs under it.
- Stats for every burst, the time between them, your skills and buffs.
- Reads a video you recorded into a graph, without the game or a calibration, or plays it beside one.

### Characters and Controls

- **Home:** lists the banners, sounds and glows that are on for your character.
- **Characters:** each keeps its own skills and presets; the app can read the name in game and switch for you.
- **Quick Menu:** Ctrl + `/` in game to switch characters or presets, turn features on and off, or start a damage log.
- **Edit Layout:** drag and resize widgets and banners, one or several at a time, with snapping. Combine banners on one spot.

### Works With Your Setup

- Finds your quickslot bar at other resolutions and with expanded UI; you box buff icons once.
- Alerts stay quiet in menus and cutscenes.
- Three themes, and a screen reading rate you can lower to save CPU.

### Screen effects in game

<p align="center">
  <img src="docs/images/effect-petals-bars.gif" width="32%" alt="Pink petals drift over the game, then cinema bars close in from the top and bottom.">
  <img src="docs/images/effect-mist.gif" width="32%" alt="Mist rolls in from the edges of the screen with drifting green lights, then clears.">
  <img src="docs/images/effect-talisman.gif" width="32%" alt="A frame of blossom branches grows around the screen while a talisman with a star in a circle is painted in the middle.">
</p>

## Known Issues

In 1.0.0-beta.10:

- Skills that come ready without a flash on the quickslot, such as Hoyoung's Cudgel skips, don't register as ready, so they give no alerts. Burst and Mini Burst are the exception: they are read by their cooldown number.
- Classes whose skill or buff icons look very similar might run into issues, with one icon taken for another.
- The damage graph has had little use in real fights, so a use or a phase can be missed or counted wrongly. You can rename, merge and delete phases by hand.
- The banner styles and Edit Layout tools have been little tried in game.
- Most moving glows are drawn in a new way since beta 8, and some look a little different. They looked right in a first boss fight, but not every style has been tried in game, nor have Play Once and Choppy.
- Grouping saved fights by character and boss is new since beta 8 and has had little use.
- Setting up what to look for on a video has had little use. Ascent and Ring of Restraint picked that way haven't been checked on a real recording yet, and the window uses a lot of memory while it is open.
- A mini-game with its own HP bar between boss phases shows up as a jump in the boss HP line.
- A skill reused and reset again almost at once, for example while holding its key, can be missed.
- If the settings file can't be read at start, the app looks empty. The file is kept, and restarting brings everything back.

## First-Time Setup

1. Start the game, then `MapleOverlay.exe`, and click its tray icon.
2. On **Home**, press **Calibrate** and draw the boxes the wizard asks for. You can save with some missing and add them later.
3. Turn features on or off with the switches in the sidebar.
4. Open **Skill Notifier**, set up your quickslot bar, then **+ Add Skill**. Press **Burst** or **Mini Burst** to pick those slots.
5. Use **Edit Layout** to place the widgets and banners.

<p align="center">
  <img src="docs/images/quickslot-setup.png" width="800" alt="Quickslot bar setup: green boxes drawn over the quickslots in game, next to the bar settings in the app.">
</p>

If you change resolution or UI scale, calibrate again. If you change your quickslot bar's alignment or length, redo the quickslot bar setup.

### Administrator Rights (Optional)

The app runs without them, and Ctrl + `/` opens the Quick Menu in game. MapleStory blocks most other keys, such as F6, from apps without administrator rights, so you need them for hotkeys of your own:

- opening the Quick Menu,
- starting and stopping a damage log,
- detecting your character by hand.

To allow them, open **General > Quick Menu**, set **At Startup** to **Always as administrator** or **Ask whether to run as administrator**, and accept the Windows prompt. The app still only reads the screen and listens for your hotkeys.

## If Something Goes Wrong

Errors are written to `log.txt` in `%AppData%\MapleOverlay` (**General > Troubleshooting > Open Settings Folder**). Attach it to your bug report. It stays on your PC unless you send it. It can include your character's name, so look through it before posting it publicly.

## Build from Source

You need the .NET 8 SDK (pinned by `global.json`). Running the app and its Windows-only tests needs Windows. Linux can build everything and run the Core, Vision and Calibration tests.

```
dotnet build MapleOverlay.sln
dotnet test MapleOverlay.sln
dotnet run --project src/MapleOverlay.App
dotnet publish src/MapleOverlay.App/MapleOverlay.App.csproj -p:PublishProfile=win-x64
```

The single-file build is written to `artifacts/publish/win-x64/MapleOverlay.exe`.

## Docs

- [docs/spec.md](docs/spec.md): what the app is meant to do, and its design.
- [docs/decisions.md](docs/decisions.md): current status, decisions, known issues.
- [docs/roadmap.md](docs/roadmap.md): the build plan.

## License

MIT. See [LICENSE](LICENSE).
