using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>Runs an action (a redraw, a save) once its requests have stopped for a moment (a slider was let go), or after a second of steady requests.</summary>
public sealed class DelayedRedraw
{
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(1);
    private readonly Action _redraw;
    private readonly DispatcherTimer _rest;
    private readonly DispatcherTimer _longest;

    public DelayedRedraw(Action redraw)
    {
        _redraw = redraw;
        _rest = new DispatcherTimer { Interval = Rest };
        _longest = new DispatcherTimer { Interval = Longest };
        _rest.Tick += (_, _) => Fire();
        _longest.Tick += (_, _) => Fire();
    }

    public void Request()
    {
        _rest.Stop();
        _rest.Start();
        if (!_longest.IsEnabled)
        {
            _longest.Start();
        }
    }

    public void Cancel()
    {
        _rest.Stop();
        _longest.Stop();
    }

    private void Fire()
    {
        Cancel();
        _redraw();
    }
}

public static class SliderRest
{
    /// <summary>
    /// Runs <paramref name="apply"/> once the slider has rested (see <see cref="DelayedRedraw"/>), not on every step: each step
    /// would rewrite the settings file and redraw previews. <paramref name="immediate"/> runs on every step (a value readout).
    /// </summary>
    public static void Rested(this RangeBase slider, Action apply, Func<bool>? skip = null, Action? immediate = null)
    {
        var delayed = new DelayedRedraw(apply);
        slider.ValueChanged += (_, _) =>
        {
            if (skip?.Invoke() == true)
            {
                return;
            }
            immediate?.Invoke();
            delayed.Request();
        };
    }
}
