# MapleStory Utility Overlay

A small Windows overlay for MapleStory (GMS, PC). It shows extra fight information on top of the game window, such as a Fatal countdown and alerts when a watched skill is ready again.

> This is an unofficial fan project. It is not made by, endorsed by or affiliated with Nexon. MapleStory is Nexon's game.

**It only reads the screen.** The overlay takes pictures of the game window and looks for icons. It never reads game memory, never injects into the game, and never sends keys, clicks or macros to it.

## Features

- **Fatal tracker:** when the Fatal buff appears, shows a 30-second countdown to the next trigger, with optional sound alerts.
- **Skill notifier:** pick quickslot skills to watch. When one is ready again you can get a banner, a sound and/or a glow around its quickslot.
- **Your own calibration:** you draw a few boxes on a screenshot of your game once, so it works at your resolution and UI scale.
- **Edit layout:** drag and resize the widgets and the alert banner where you want them.

Early version: the Fatal tracker and skill notifier are built, but many parts are not yet checked in the real game. The rebuff reminder is planned and not built yet.

## Requirements

- Windows (developed and tested on Windows 11).
- MapleStory (GMS, PC) in **windowed or borderless** mode. Exclusive fullscreen doesn't work, because the game is minimized as soon as it loses focus.

## Install

1. Go to the [Releases page](https://github.com/Jjychu/maplestory-utility-overlay/releases) and download the `MapleOverlay-<version>-win-x64.zip` file from the latest release.
2. Optionally, check the zip against `SHA256SUMS.txt` from the same release.
3. Unzip it and run `MapleOverlay.exe`. The build is not code-signed yet, so Windows may show a SmartScreen warning.

## First-time setup

1. Start the game in windowed or borderless mode, then start MapleOverlay. Its icon appears in the system tray.
2. Right-click the tray icon and choose **Calibrate...**. Follow the wizard and draw boxes around the regions and icons it asks for on the screenshot of your game.
3. In the tray, turn on the modules you want under **Modules**.
4. For the skill notifier, add skills under **Settings... > Skill notifier**, then run **Calibrate...** again to box each skill's quickslot cell.
5. Use **Edit layout** in the tray to move and resize the widgets and the banner.

Calibration is needed again if you change resolution, UI scale or your quickslot layout.

## Build from source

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
