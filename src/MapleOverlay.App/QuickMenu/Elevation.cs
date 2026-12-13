using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using MapleOverlay.App.Diagnostics;

namespace MapleOverlay.App.QuickMenu;

/// <summary>
/// Administrator rights. The app never needs them to watch the screen; they only let a single-key hotkey reach it
/// while the game is in front.
/// </summary>
internal interface IElevation
{
    bool IsElevated { get; }

    /// <summary>Starts another copy of the app as administrator. False if the player declined or it failed.</summary>
    bool TryStartElevated();
}

internal sealed class Win32Elevation : IElevation
{
    public bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public bool TryStartElevated()
    {
        try
        {
            // "runas" makes Windows ask the player; nothing is elevated without that.
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                Arguments = SingleInstance.WaitArgument,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
            };
            using var process = Process.Start(start);
            return true;
        }
        catch (Win32Exception ex)
        {
            Trace.TraceWarning($"Didn't restart as administrator: {ex.Message}");
            return false;
        }
    }
}

internal enum ElevationAtStart
{
    /// <summary>Carry on in this process.</summary>
    Continue,

    /// <summary>An elevated copy is starting; this one should quit.</summary>
    Restarted,

    /// <summary>The player wants administrator rights but didn't grant them: carry on without.</summary>
    Declined,
}

internal static class Elevation
{
    /// <param name="ask">Asks the player whether to start as administrator this time.</param>
    public static ElevationAtStart AtStart(QuickMenuSettings settings, IElevation elevation, Func<bool> ask)
    {
        var wanted = !elevation.IsElevated
            && (settings.AlwaysRunAsAdmin || (settings.AskToRunAsAdmin && ask()));
        return !wanted ? ElevationAtStart.Continue
            : elevation.TryStartElevated() ? ElevationAtStart.Restarted
            : ElevationAtStart.Declined;
    }
}
