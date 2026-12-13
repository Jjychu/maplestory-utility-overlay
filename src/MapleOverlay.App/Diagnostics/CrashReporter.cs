using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Diagnostics;

/// <summary>
/// Logs errors nothing else caught and tells the player where the log is. An error on the UI thread once the app is up
/// leaves it running (one broken button shouldn't take the overlay away mid fight) and is shown once per run. An error
/// during startup quits, as there may be no tray icon to quit from. An error on another thread ends the process; that
/// can't be stopped, only reported.
/// </summary>
internal sealed class CrashReporter(Action<string> tell, Action quit)
{
    private int _told;

    /// <summary>Set once the tray icon is there.</summary>
    public bool Started { get; set; }

    public void Install(Application app)
    {
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            OnUiError(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => OnFatalError(app.Dispatcher, e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Trace.TraceError($"Background task failed: {e.Exception}");
            e.SetObserved();
        };
    }

    internal void OnUiError(Exception error)
    {
        Trace.TraceError($"Unhandled error: {error}");
        var started = Started;
        Tell(started
            ? "Something went wrong in MapleOverlay. It is still running, but restart it if anything looks off."
            : "MapleOverlay couldn't start.");
        if (!started)
        {
            quit();
        }
    }

    private void OnFatalError(Dispatcher dispatcher, object error)
    {
        Trace.TraceError($"Fatal error: {error}");
        try
        {
            // Times out rather than hang if the UI thread is waiting on the thread that failed.
            dispatcher.Invoke(
                () => Tell("MapleOverlay has to close because of an error."),
                DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            Trace.TraceError($"Couldn't show the error: {ex.Message}");
        }
    }

    private void Tell(string what)
    {
        // Once: an error in a timer would otherwise stack dialogs.
        if (Interlocked.Exchange(ref _told, 1) != 0)
        {
            return;
        }
        try
        {
            tell($"{what}\n\nTo report it, send {AppLog.FileName} from the settings folder "
                + "(%AppData%\\MapleOverlay).");
        }
        catch (Exception ex)
        {
            Trace.TraceError($"Couldn't show the error: {ex.Message}");
        }
    }

    public static CrashReporter ForApp(Application app) =>
        new(message => AppDialog.Tell("MapleOverlay", message), app.Shutdown);
}
