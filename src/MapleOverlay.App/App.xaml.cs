using System.Windows;
using MapleOverlay.App.Modules;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Threading;

namespace MapleOverlay.App;

public partial class App : Application
{
    private ModuleRegistry? _modules;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Created on the UI thread, so the bus delivers events there.
        var bus = new EventBus(SynchronizationContextUiDispatcher.FromCurrent());
        var context = new ModuleContext(bus, new SystemClock());

        _modules = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(_modules);
        _modules.StartAll(_ => context);

        // Capture, detectors and the overlay are wired in later tasks (T2, T3, T9).
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _modules?.StopAll();
        base.OnExit(e);
    }
}
