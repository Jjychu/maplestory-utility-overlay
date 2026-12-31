# MapleStory Utility Overlay

A small Windows overlay for MapleStory (GMS, PC). It provides information on top of the game window, such as a Fatal timer, burst/mini reminders, boss coming off bind reminder, and better notifiers for skills. Make staring at your hotbar a little more fun again!

> This is an unofficial fan project. It is not made by, endorsed by or affiliated with Nexon. MapleStory is Nexon's game. Use it at your own risk. The app only reads the screen, but no promises it won't affect your account.

<p align="center">
  <img src="docs/images/hero.gif" width="600" alt="The overlay in game: the Fatal countdown runs out and resets to 30 while stacked &quot;Available&quot; banners, glowing quickslots and a glow along the screen's edges mark skills that are off cooldown.">
</p>

**It only reads the screen.** The overlay takes pictures of the game window and looks for icons. It never reads game memory, never injects into the game, and never sends keys, clicks or macros to it. It is the equivalent of using window capture mode in OBS.

## Features

- **Damage graph** *(new in this beta, little tried in game; off until you turn it on)*: logs each boss fight, or a training run with Battle Analysis on, and draws it afterwards: damage per second, total damage and boss HP over time, with your bursts, skill uses and buffs in rows under it, phases and transitions, and a Stats panel. Logs start by themselves or from the quick menu, a log that ended early can be combined with the rest of the fight, and a video you recorded can be read into a graph or played beside one. It reads Battle Analysis and the boss HP bar from the screen; nothing here is a video recording of its own.
- **Fatal tracker:** when the Fatal buff appears, shows a 30-second countdown to the next trigger, with optional sound alerts.
- **Skill notifier:** pick quickslot skills to watch. When one is ready again you can get a banner, a sound, a glow around its quickslot and/or a screen effect, in different looks, colours and speeds. The glows and screen effects can be limited to cooldown skips.
- **Burst and mini burst ready:** pick the quickslot with your burst or mini burst sequence and get the same alerts when it is ready, plus optional early warnings up to 30 seconds ahead. A skill's screen effect can also be limited to while your burst or mini burst is ongoing; set up how the app tells on the **Burst/Mini setup** page.
- **Summon (or Buff) notifier:** warns you a few seconds before (or after) Janus, Erda Shower or a class summon/buff runs out, with a banner, and optional sound, glow on its quickslot or screen effect. A buff whose icon stays on the bar after its number runs out can be set to end when the icon goes.
- **Charge Tracker** *(new, little tried so far)*: shows the number in the corner of a skill icon (charges on a quickslot, stacks on a buff) large, in a widget you place and size, and can alert when it reaches a number you choose with a banner, sound or a glow on the icon.
- **Boss bind warning** *(new, checked in game at 720p; off until you turn it on)*: when you bind a boss, the bind icon under the boss HP bar is read and you get a banner, a sound and/or a screen effect at the times you choose before it ends and when it ends. You box the bind icon once in the calibration while bound.
- **Screen effects** *(new)*: a flash or animation over the game, such as glowing edges and frames, petals, fireworks, cinema bars, claw slashes, or ones that build up and burst, such as a talisman, a collapsing star or a spell circle. One can layer up to two patterns over a plain glow, each with its own colour, strength, movement and timing, and be saved as a preset that all your characters share. Three ready-made presets are included, and **Manage effects…** on the Skill notifier page picks which effects and glow styles the lists offer. Many of the new looks are little tested in game, and two moving layers use about twice the CPU.
- **Quick menu:** press a key in game (Ctrl + `/` by default) to switch characters, turn things on and off, start or stop a damage log, open the last graph or open the app without leaving the game.
- **Characters:** keep a different set of watched skills for each character and switch from the window, the tray or the quick menu. Drag characters into the order you want in the window's picker (or Alt + ↑ / ↓); the tray and the quick menu follow it. **Detect character** reads the name from the game and switches to that character: press D in the quick menu, click the ◎ button next to the picker, or set a keybind on the General page (off until you set one). The first time a name is new, a small chooser asks which character it is (or lets you create one, or not be asked again). Windows' built-in text recognition does the reading, only when you ask, unless you turn on **Detect automatically** *(new, off by default)*, on the Home page or under General, which switches by itself when the name in game changes.
- **Presets:** the skill notifier and summon notifier keep their own presets per character. Switch between them from the quick menu.
- **Quiet off the game screen:** skill alerts stay quiet on the login screen, character select, the cash shop and in cutscenes, wherever the quickslot bar isn't showing. Nothing alerts for coming back; a skill that came off cooldown while you were away only glows on its cell.
- **Glow through boss cutscenes:** a skill, burst or summon glow (or a skill or burst screen effect) that is showing when a cutscene hides the quickslot bar pauses and comes back for the time it had left once the bar is back (not after more than 30 seconds away).
- **Boss fights:** the app can tell when a boss fight is on from the boss HP bar. The skill notifier can limit its alerts, its burst alerts or just its screen effect to boss fights, and Fatal can be set to show only during them.
- **Screen reading rates:** under **Detection**, choose how many times a second the screen is read (8 to 30, 15 by default) and how often the quickslots, the buff bar and the boss bar and bind each check a read, to trade speed against CPU.
- **Little calibration:** the app finds your quickslot bar and works out where its slots are at other resolutions. For buff icons you draw a few boxes on a screenshot of your game once, and the icons you have already boxed at another resolution are scaled to the new one, so only the buff bar and buff favorites regions need drawing again.
- **Expanded UI:** if you drag the game window bigger than the game's resolution, you draw the game area once and everything lines up with it.
- **Alternative looks:** a skill whose icon changes on the same slot (an upgrade or a stance) can have a second look with its own banner, sound, glow colours and screen effect; the one showing when the slot comes ready alerts. Add it with **+ Alt skill** on the Skill notifier page.
- **Edit layout:** drag and resize the widgets and the alert banners where you want them.
- **Banners page:** one page under **App > Banners** holds the banner settings (position, time, how banners stack and repeat, with Test and Reset) separately for skills, summons, Burst / Mini burst and Boss bind (1.5 s by default). Each has its own placeholder in edit layout, and so does the character detection banner.
- **Settings window:** every page is laid out the same way, with tabs across the top, number boxes you can type in or drag, and one line per alert sound. Drag the features in the sidebar (or Alt + ↑ / ↓) to reorder them; the quick menu follows. Pick a UI theme (Dark, Light or Warm) under **General > Appearance**.

### Screen effects in game

<p align="center">
  <img src="docs/images/effect-petals-bars.gif" width="32%" alt="Pink petals drift over the game, then cinema bars close in from the top and bottom.">
  <img src="docs/images/effect-mist.gif" width="32%" alt="Mist rolls in from the edges of the screen with drifting green lights, then clears.">
  <img src="docs/images/effect-talisman.gif" width="32%" alt="A frame of blossom branches grows around the screen while a talisman with a star in a circle is painted in the middle.">
</p>

<p align="center">
  <img src="docs/images/skill-notifier.png" width="49%" alt="The Skill notifier page: the quickslot bar with watched skills, burst and mini burst slots marked B and M, and the selected skill's Banner, Sound and Glow options.">
  <img src="docs/images/screen-glow.png" width="49%" alt="The Skill notifier page in an earlier layout: a slim sidebar, the skill slots in a list and the selected skill's glow settings (style, speed, colour, strength, fade, when it shows and its maximum duration).">
</p>

### Administrator rights (optional)

The app runs without them. MapleStory blocks most keys from apps without administrator rights, so the quick menu hotkey you choose may do nothing in game; Ctrl + `/` still works. To use other keys, such as F6, choose **Always start as administrator**, or **Ask me whether to run as administrator**, under **General > Quick menu**. Windows asks for permission each time the app starts that way. It does nothing extra with those rights: it still only reads the screen and listens for your hotkey.

## Planned and known issues

Known issues in 1.0.0-beta.5:

- The damage graph has had little use in real fights: a use or a phase can be missed or counted wrongly. Phases can be renamed, merged and deleted by hand.
- The settings layout has had little use with a real mouse, so some controls may behave oddly.
- A skill that is reused and reset again almost at once (for example while holding its key) can be missed.
- If the settings file can't be read at start, the app looks empty without saying why. The file is kept, and a restart brings everything back.

## Requirements

- Windows (developed and tested on Windows 11).
- MapleStory (GMS, PC) in **windowed or borderless** mode. Exclusive fullscreen doesn't work, because it isn't treated as a window.

### Game settings that work best

The app reads cooldown and buff times in every way the game can show them, but one choice in the game's UI settings works less well than the others:

- **UI Size: Default Ratio** draws the numbers less sharply, so some small buff times in an icon's corner ("Side, Normal") can go unread for a few seconds. **Ideal Ratio** is better, or show the times in the middle of the icons.

## Install

The current download is a **beta, a candidate for the first stable release (1.0.0)**: some features may not work perfectly. The damage graph, the new screen effects and quickslot glows, boss fight detection, the boss bind warning (checked at 720p only), scaling buff icons between resolutions, the Charge Tracker and the new settings layout are the least tested in game so far.

1. From [MapleOverlay 1.0.0-beta.5](https://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.0.0-beta.5), download `MapleOverlay-1.0.0-beta.5-win-x64.zip`.
2. Unzip it and run `MapleOverlay.exe`. There is nothing else to install.
3. The build isn't signed, so Windows may show "Windows protected your PC". Choose **More info > Run anyway**.

From this beta on, the app tells you when it starts if a newer release or beta is out; turn **Also Tell Me About New Betas** off under **General** to hear of stable releases only. It never downloads or installs anything by itself. Beta 4 and older only tell of stable releases, so get this one from the [Releases page](https://github.com/Jjychu/maplestory-utility-overlay/releases).

## First-time setup

1. Start the game in windowed or borderless mode, then start `MapleOverlay.exe`. Its icon appears in the system tray.
2. Click the tray icon to open MapleOverlay. **Home** shows what still needs doing; press **Calibrate** and follow the wizard, drawing boxes on the screenshot of your game. If you can't capture something right now, you can save with boxes missing and add them later. If your game window is bigger than the game's resolution (expanded UI), the app first asks you to draw the game area.

   <img src="docs/images/home.png" width="600" alt="The Home page: the game status, calibration, the quickslot bar, edit layout and the quick menu key, with the feature switches in the sidebar.">

3. Turn features on or off with the switches in the sidebar.
4. For the skill notifier, open **Skill notifier**, set up the quickslot bar there (check that the boxes over the game sit on your quickslots), then **+ Add skill**. Press **Burst** or **Mini burst** to pick those slots.

   <img src="docs/images/quickslot-setup.png" width="800" alt="Quickslot bar setup: green boxes drawn over the quickslots in game, next to the bar settings in the app.">

5. With more than one character, add them with the **⋯** button above the sidebar.
6. Use **Edit layout** (Home, tray or quick menu) to move and resize the widgets and the banners.

Calibration is needed again if you change resolution or UI scale (watched skills keep working), but only for the regions: a buff icon (and the Boss Bind icon) you boxed at another size is scaled to the new one. If the app only barely recognises a scaled icon, it asks whether to box that icon at your size. Boxing an icon yourself always replaces the scaled one. If you change your quickslot bar's alignment or length, run the quickslot bar setup again.

## If something goes wrong

Errors are written to `log.txt` in `%AppData%\MapleOverlay` (**General > Troubleshooting > Open settings folder**). Attach it to your bug report. It stays on your PC unless you send it.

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
