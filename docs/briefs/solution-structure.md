# Feature Brief: Solution structure and module interface

_Agreed 2026-12-10. Planning only; no code yet._

## Goal

Lay out the code so that adding a new utility (feature module) means adding one folder and one registration line, with no changes to the core, the overlay window or the calibration wizard.

## Approach

- One repo, one .NET 8 solution. Shared infrastructure lives in separate projects; all feature modules live in a single `Features` project, one folder per feature.
- `Features` references only `Core`. Features never reference each other, the App, Capture or Vision directly. An architecture test (e.g. NetArchTest) fails the build if one feature folder/namespace references another.
- Modules are compiled in and registered at startup in the App. No runtime loading of plugin DLLs.
- Published as a single-file `.exe`; players never see the individual DLLs.

### Layout

```
MapleOverlay.sln
src/
  MapleOverlay.App/          WPF exe: startup, tray icon, overlay window, settings shell, registers modules
  MapleOverlay.Core/         contracts: IFeatureModule, IModuleContext, events, alert/settings/clock services
  MapleOverlay.Capture/      Windows Graphics Capture: finds the game window, produces frames
  MapleOverlay.Vision/       shared detectors: buff bar, quickslots, boss HP bar, icon timer digits
  MapleOverlay.Calibration/  calibration wizard + CalibrationProfile storage
  MapleOverlay.Features/     all feature modules; references only Core
    Fatal/
    SkillNotifier/
    Rebuff/
tests/
  one test project per src project
  MapleOverlay.Features.Tests/  includes the "features don't reference each other" architecture test
  golden screenshots for detector tests
```

The solution and namespaces are named `MapleOverlay`.

### Dependency rules

- `Core` references nothing else in the solution.
- `Capture`, `Vision`, `Calibration` and `Features` reference `Core`.
- `App` references everything and wires it together.
- A feature folder never references another feature folder.

### Module interface (sketch)

- `IFeatureModule`: `Id`, `DisplayName`, `Initialize(IModuleContext)`, `Start()`, `Stop()`, `CreateWidget()`, `CreateSettingsView()`.
- **Calibration requirements:** each module declares the screen regions and icon templates it needs (e.g. Fatal needs the buff bar, the optional buff favorites region, and the Fatal icon). The calibration wizard builds its steps from the enabled modules' requirements.
- **`IModuleContext`** gives a module:
  - an event stream: `BuffAppeared`, `BuffDisappeared`, `BuffTimerRead`, `SkillReady`, `BossFightStarted`, `BossFightEnded`;
  - shared alert services: banner, screen flash, sound;
  - its own settings section, stored as JSON in the user's AppData folder, keyed by module `Id`;
  - events delivered on the UI thread (capture and detection run on a background thread; Core marshals events over), so modules can update widgets directly;
  - a replaceable clock, so timers (e.g. Fatal's 30 s) can be unit-tested without waiting.
- **Detectors:** shared detectors in `Vision` scan each region once per frame and publish events, so several modules watching the buff bar don't each scan it. A feature that needs a screen region no shared detector reads can ship its own `IDetector` inside its feature folder.

### Shape of a feature folder

Each feature folder holds its module class, its settings class, its widget (XAML), its settings view, and any feature-specific detector.

## Scope

In scope: project layout, dependency rules, the module interface and context, how modules declare calibration needs, where settings are stored.

Out of scope: implementing any of it; packaging/installer choice; third-party plugins.

## Likely files

- `MapleOverlay.sln`
- `src/MapleOverlay.Core/IFeatureModule.cs`, `IModuleContext.cs`, `Events/*.cs`, `IDetector.cs`
- `src/MapleOverlay.App/ModuleRegistry.cs` (the registration list)
- `src/MapleOverlay.Features/Fatal/FatalModule.cs` (first module)
- `tests/MapleOverlay.Features.Tests/ArchitectureTests.cs`

## Acceptance criteria

- The solution builds and publishes to a single `.exe`.
- `Features` references only `Core` (checked in its `.csproj`).
- The architecture test fails if one feature references another.
- Adding a no-op test module needs only a new folder plus one registration line, with no edits to Core, Capture, Vision or Calibration.
- The calibration wizard shows steps only for regions that enabled modules require.
- Each module's settings save and load from their own section of the settings file.

## Open questions

- None.
