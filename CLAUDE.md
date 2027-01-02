# CLAUDE.md

## Source of truth

- `docs/spec.md` (what we're building) and `docs/decisions.md` (status, decisions, known issues, gotchas) are the source of truth.
- At the start of every thread, pull the latest `main` and read both files before discussing or changing anything.

## Keeping docs current

- Any PR that changes behavior, scope, structure or design must update `docs/spec.md` and/or `docs/decisions.md` in the same PR, including a dated entry in the Decisions table (date | decision | why | alternatives rejected).
- Keep the Status section in `docs/decisions.md` accurate (built / in progress / next).

## Planning threads

- In planning threads, don't change code.
- When we settle something, offer a docs-only PR that records it.
- When we agree on a feature, write a Feature Brief with these sections:
  - **Goal**
  - **Approach**
  - **Scope**
  - **Likely files**
  - **Acceptance criteria**
  - **Open questions**

## Project rules

- Keep personal information out of anything public in the repo (docs, code, commit messages, PR titles and descriptions): no real names, emails, locations or time zones. Refer to people by role, e.g. "the maintainer".

- Screen-reading only. Never read game memory, inject into the game, or send input/macros to it.
- Each utility is a self-contained feature module; don't couple features to each other.

## Setup, run and test

- **Prerequisite:** .NET 8 SDK (pinned by `global.json`). Windows is needed to run the App and the Windows-only test projects (Capture, Features, App); Linux can build everything and run the Core, Vision and Calibration tests.
- **Build:** `dotnet build MapleOverlay.sln`
- **Test:** `dotnet test MapleOverlay.sln`
- **Live capture tests (Windows desktop, opt-in, skipped in CI):** set `MAPLEOVERLAY_LIVE_CAPTURE=1` to capture test windows (`LiveFrameAgeTests` prints frame age, frames per second and CPU; add `-c Release --filter "FullyQualifiedName~LiveFrameAge" --logger "console;verbosity=detailed"`), or `MAPLEOVERLAY_LIVE_GAME=1` with the game running to save a captured frame as a PNG, then run `dotnet test tests/MapleOverlay.Capture.Tests`.
- **Whole clicks on buttons that open something (opt-in, shows small windows under the pointer for a few seconds; leave the mouse alone):** set `MAPLEOVERLAY_LIVE_CLICKS=1`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~OpenToggle|FullyQualifiedName~next_click"`. The pointer isn't moved and nothing is sent to other windows. "Expected: True" means a click didn't land: put the pointer in the middle of a screen and run it again. "Expected: False" is a real reopening.
- **Run:** `dotnet run --project src/MapleOverlay.App`
- **Run for real CPU numbers:** `dotnet run --project src/MapleOverlay.App -c Release`. The default Debug build is about 14 times slower in the buff bar's template matcher (measured: 65 ms against 4.6 ms a frame for 8 absent templates), so its CPU use says little about the published app.
- **Buff bar benchmark (opt-in):** set `MAPLEOVERLAY_BENCH=1`, then `dotnet test tests/MapleOverlay.Vision.Tests -c Release --filter "FullyQualifiedName~BuffBarBenchmark" --logger "console;verbosity=detailed"` prints the buff bar detector's ms per frame on the 1440p golden screenshots (eight-icon profile, and countdowns that change).
- **Boss bind benchmark (opt-in):** set `MAPLEOVERLAY_BENCH=1`, then `dotnet test tests/MapleOverlay.Vision.Tests -c Release --filter "FullyQualifiedName~BossBindBenchmark" --logger "console;verbosity=detailed"` prints the bind detector's ms per frame on synthetic bind frames over the 720p and 1440p boss bar screenshots.
- **Character name reading (opt-in):** keep real frames outside the repo with an `expected.txt` of `file.png=Name` lines, set `MAPLEOVERLAY_NAME_FRAMES=<folder>`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~LiveFrames" --logger "console;verbosity=detailed"` prints whether each name is found, matched to a wrong one or missed, how many were read exactly and the ms per read (needs a Windows text recognition language).
- **Damage graph pictures (opt-in):** set `MAPLEOVERLAY_RENDER_DIR=<folder outside the repo>` and `MAPLEOVERLAY_RENDER_FIGHTS=$env:APPDATA\MapleOverlay\fights`, then `dotnet test tests/MapleOverlay.App.Tests -c Release --filter "FullyQualifiedName~SavedFightPicture"` draws the graph window of every saved fight of a minute or more (the fights are only read; never commit the pictures). `FullyQualifiedName~FightGraphWindow` draws invented fights.
- **Video setup pictures (opt-in):** set `MAPLEOVERLAY_RENDER_DIR=<folder outside the repo>`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~VideoSetupWindowTests"` draws "Read a Video" and the window that sets it up.
- **Banner style pictures (opt-in):** set `MAPLEOVERLAY_RENDER_DIR=<folder outside the repo>`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~BannerStyleTests.Pictures"` draws every banner style over a boss fight screenshot, and a Banners card.
- **Particle glow pictures (opt-in, nothing shows on screen):** set `MAPLEOVERLAY_RENDER_DIR=<folder outside the repo>`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~ParticleAreaTests.Pictures"` draws every particle glow (as WPF draws it) over the whole screen and along the edges, over a boss fight screenshot.
- **Composition glow pictures (opt-in, shows a small window on the primary screen for about 4.5 minutes):** set `MAPLEOVERLAY_RENDER_DIR=<folder outside the repo>`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~CompositionGlowWindowTests.Pictures" --logger "console;verbosity=detailed"` saves every glow that Windows moves as WPF and as Windows draws it, and prints how far apart they are (Sandstorm and the sketched looks are rebuilt, so they aren't the same). Add `&DisplayName~Rain` to the filter for one.
- **Choppy glow check (opt-in, shows small glows in the top left corner of the primary screen for about 35 seconds):** set `MAPLEOVERLAY_LIVE_STEPS=1`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~Choppy_glows_step_together" --logger "console;verbosity=detailed"` watches the screen and prints how often each choppy glow changes (20 times a second is right).
- **Icon glow pictures (opt-in, shows a window in the corner of the primary screen for about 6 s):** set `MAPLEOVERLAY_RENDER_DIR=<folder outside the repo>`, then `dotnet test tests/MapleOverlay.App.Tests --filter "FullyQualifiedName~CompositionIconGlowTests.Pictures"` saves every icon glow that Windows moves under the same one by WPF, at eight moments. `CompositionIconGlowTests.Play_once_pictures` does the same for the styles that can play once.
- **Detection log (for missed ready flashes):** set `MAPLEOVERLAY_DETECTION_LOG=1` before running to write what the quickslot detector sees in each watched cell to `%APPDATA%\MapleOverlay\detection-log.csv` (started over at each launch).
- **CPU profile (opt-in):** set `MAPLEOVERLAY_PROFILE=1` as a user environment variable, or create an empty `%APPDATA%\MapleOverlay\profile.on` (survives the restart as administrator; delete it to turn off). Every 10 s "Profile" lines go to `log.txt`: process and per-thread CPU, GC, UI thread busy time and each part's mean, p95 and max (grab, detectors, events, glows, banners).
- **Glow cost benchmark (opt-in, shows real click-through windows over the primary screen):** set `MAPLEOVERLAY_BENCH=1`, then `dotnet test tests/MapleOverlay.App.Tests -c Release --filter "FullyQualifiedName~GlowCostBenchmark.Glows" --logger "console;verbosity=detailed"` prints CPU by thread, pixels redrawn and start time for every look (about 4 minutes). Shorter: `MAPLEOVERLAY_BENCH_ROUNDS=1`, or `MAPLEOVERLAY_BENCH_ONLY="Edges;Radiate"` for some looks. `Openings` in the same class measures the first 0.8 s of Radiate. `Banners` measures every banner style, as it opens and while it is up. `Composition` measures the screen glows that Windows draws against the same ones by WPF, with `dwm.exe`'s CPU and the graphics card (about 8 minutes; `MAPLEOVERLAY_BENCH_ONLY="nothing;Sandstorm"` for one). `Drawn` measures the moving screen glows that WPF still draws. `Sketched` measures the rebuilt sketched looks against the same ones by WPF (about 6 minutes). `Choppy` measures a few glows smooth and choppy (about half a minute a round). `Icons` measures five icon glows by WPF and by Windows, `Icons_with_a_screen_glow` the same beside Sandstorm, and `Icon_styles` each style (about 3.5 minutes). `Area_and_frame_rate`, `Changed_part` and `The_profilers_frame_counter` show what the cost follows. Close the game for steady CPU numbers.
- **Publish (single-file .exe):** `dotnet publish src/MapleOverlay.App/MapleOverlay.App.csproj -p:PublishProfile=win-x64` → `artifacts/publish/win-x64/MapleOverlay.exe`
- **Dev calibration profile (dev-only):** `dotnet run --project tools/MapleOverlay.DevProfileTool -- build dev/calibration-profiles/720p-default.json tests/fixtures/screenshots/03_720p_boss-bar_buff-timers.png [--out <root> | --install]` crops the templates and writes the profile to `artifacts/dev-profiles/` (or AppData with `--install`); `... -- crop <screenshot.png> <x> <y> <w> <h> <out.png>` crops one box. See `dev/calibration-profiles/README.md`.
- **CI:** `.github/workflows/ci.yml` runs restore, build, test and the single-file publish on `windows-latest` for every PR and push to `main`. The job is stopped after 15 minutes, and a hung test is named after 2 minutes without progress (`--blame-hang-timeout`).
- **Cut a release (maintainer only):** on an up-to-date `main`, `git tag v1.2.3; git push origin v1.2.3` (use `v1.2.3-beta.1` for a prerelease). `.github/workflows/release.yml` sets the version from the tag, tests, publishes, and creates a GitHub Release with `MapleOverlay-1.2.3-win-x64.zip` and `SHA256SUMS.txt`. Local builds use `<Version>` in `src/MapleOverlay.App/MapleOverlay.App.csproj`; the in-app update check compares it with the latest release.
- Package versions live in `Directory.Packages.props` (central package management); shared build settings in `Directory.Build.props`. Shared test fakes (`FakeClock`, `ManualUiDispatcher`, `InMemorySettingsSection`) and architecture-rule helpers are in `tests/MapleOverlay.TestSupport`.

Keep these commands current in the same PR that changes them.
