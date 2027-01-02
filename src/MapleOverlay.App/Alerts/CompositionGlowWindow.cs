using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using MapleOverlay.App.Overlay;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// A glow with moving parts that Windows moves: it is handed the parts' pictures and animations once, and plays them in
/// its own process (the desktop compositor), so they cost this app nothing while they run. Only the whole glow's strength is still
/// set from here, when it changes. Use it on the UI thread.
/// </summary>
internal sealed class CompositionGlowWindow : NativeWindow, IGlowWindow
{
    private readonly HwndSource _keepsAnimationsRunning = GlowStrength.KeepAnimationsRunning();
    private readonly Func<CompositionStage, PixelRect, CompositionLook> _build;
    private readonly bool _choppy;
    private readonly GlowStrength _strength;
    private readonly CompositionStage _stage;
    private readonly DesktopWindowTarget? _target;
    private CompositionLook? _look;
    private PixelRect _bounds;
    private float _opacity;

    /// <summary>Opens the window at <paramref name="bounds"/>, still fully see-through: <see cref="Fade"/> brings it up. Throws if Windows can't.</summary>
    /// <param name="build">Makes the look for a window of this size; called again for a new size.</param>
    /// <param name="choppy">Its parts hold still between 20 steps a second (<see cref="CompositionLook.HoldBetweenSteps"/>).</param>
    public CompositionGlowWindow(PixelRect bounds, Func<CompositionStage, PixelRect, CompositionLook> build, bool choppy = false)
    {
        (_build, _choppy) = (build, choppy);
        _strength = new GlowStrength(SetStrength);
        try
        {
            _stage = CompositionStage.Current;
            CreateHandle(new CreateParams
            {
                X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height,
                Style = WS_POPUP, ExStyle = AlertWindow.AlertStyle(NativeMethods.WS_EX_TOPMOST) | WS_EX_NOREDIRECTIONBITMAP,
            });
            if (!SetLayeredWindowAttributes(Handle, 0, 255, LWA_ALPHA)) // a layered window shows nothing before this
            {
                throw new Win32Exception();
            }
            _target = _stage.TargetFor(Handle);
            Draw(bounds);
            NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        }
        catch
        {
            Release();
            throw;
        }
    }

    public int? StopFadeMilliseconds { get; init; }

    /// <summary>How strong the glow is now, 0-1 (for tests).</summary>
    internal float Opacity => _opacity;

    /// <summary>Whether it still holds pictures and animations (for tests).</summary>
    internal bool HoldsLook => _look is not null;

    /// <summary>Whether its parts hold still between steps (for tests).</summary>
    internal bool IsChoppy => _choppy;

    /// <summary>Whether something in it goes on for as long as it is up (for tests).</summary>
    internal bool GoesOn => _look?.GoesOn == true;

    public bool IsVisible => Handle != IntPtr.Zero;

    public event EventHandler? Closed;

    public void PlaceInPixels(PixelRect rect)
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }
        if ((rect.Width, rect.Height) != (_bounds.Width, _bounds.Height))
        {
            Draw(rect);
        }
        _bounds = rect;
        NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, rect.X, rect.Y, rect.Width, rect.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    public void Fade(DoubleAnimationBase strength) => _strength.BeginAnimation(GlowStrength.ValueProperty, strength);

    public void Close()
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }
        _strength.BeginAnimation(GlowStrength.ValueProperty, null); // its clock would otherwise keep running
        Release();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            m.Result = NativeMethods.MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    private void SetStrength(double value)
    {
        _opacity = (float)Math.Clamp(value, 0, 1);
        _look?.Fade(_opacity);
    }

    private void Draw(PixelRect bounds)
    {
        var look = _build(_stage, bounds);
        if (_choppy)
        {
            try
            {
                look.HoldBetweenSteps();
            }
            catch
            {
                look.Dispose();
                throw;
            }
        }
        look.Fade(_opacity);
        _target!.Root = look.Root;
        DropLook();
        (_look, _bounds) = (look, bounds);
    }

    private void DropLook()
    {
        _look?.Dispose();
        _look = null;
    }

    private void Release()
    {
        if (_target is not null)
        {
            _target.Root = null; // closing the target would close the look's visuals under it
        }
        DropLook();
        _target?.Dispose();
        DestroyHandle();
        _keepsAnimationsRunning.Dispose();
    }

    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000; // no picture of its own for the window: composition draws it
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint LWA_ALPHA = 2;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
}

/// <summary>
/// The visuals of one glow, and what has to go with them. They are in groups (<see cref="Group"/>) that don't overlap: to fade
/// overlapping visuals as one, Windows first draws them together on a picture as big as their group, for every frame of the
/// screen. So small groups far apart cost much less than one group over the whole screen.
/// </summary>
internal sealed class CompositionLook(ContainerVisual root) : IDisposable
{
    private readonly List<IDisposable> _held = [];

    private readonly List<ContainerVisual> _groups = [];

    public ContainerVisual Root { get; } = root;

    /// <summary>A new group of visuals that is faded as one, over those before it.</summary>
    public ContainerVisual Group()
    {
        var group = Hold(Root.Compositor.CreateContainerVisual());
        _groups.Add(group);
        Root.Children.InsertAtTop(group);
        return group;
    }

    /// <summary>Sets the strength of the whole glow, 0-1.</summary>
    public void Fade(float strength)
    {
        foreach (var group in _groups)
        {
            group.Opacity = strength;
        }
    }

    private readonly List<(CompositionObject Part, string Property, PlayTime Time)> _played = [];

    /// <summary>Whether a part plays over and over (for tests).</summary>
    internal bool GoesOn => _played.Any(p => p.Time.Forever);

    /// <summary>Starts <paramref name="animation"/> of a part. Every animation of a look has to start here, else a choppy glow has a part that isn't.</summary>
    public void Start(CompositionObject part, string property, KeyFrameAnimation animation)
    {
        part.StartAnimation(property, animation); // the part has its own copy
        _played.Add((part, property, new PlayTime(animation.Duration.TotalSeconds, animation.DelayTime.TotalSeconds, animation.IterationBehavior == AnimationIterationBehavior.Forever)));
    }

    /// <summary>
    /// Makes all parts hold still between <see cref="PlayTime.StepsPerSecond"/> steps a second, for the look only. The animations stay as they are, but no
    /// longer run by themselves: one clock counts the steps since the glow opened, and how far each animation is follows from it. So
    /// whatever the length of their rounds, all parts step in the same picture of the screen and never drift off that. Throws if Windows can't.
    /// </summary>
    public void HoldBetweenSteps()
    {
        const int hour = 3600 * PlayTime.StepsPerSecond; // longer than any glow is up
        var compositor = Root.Compositor;
        var clock = Hold(compositor.CreatePropertySet());
        clock.InsertScalar("Steps", 0);
        using var linear = compositor.CreateLinearEasingFunction();
        using var count = compositor.CreateScalarKeyFrameAnimation();
        count.InsertKeyFrame(0, 0);
        count.InsertKeyFrame(1, hour, linear);
        count.Duration = TimeSpan.FromHours(1);
        count.IterationBehavior = AnimationIterationBehavior.Forever;
        using var round = compositor.CreateExpressionAnimation(PlayTime.RoundExpression);
        using var once = compositor.CreateExpressionAnimation(PlayTime.OnceExpression);
        foreach (var (part, property, time) in _played)
        {
            // Not to be disposed, also not with the look: closing a controller ends the whole process a moment later, inside Windows
            // (0xC0000409, within some tens of glows). Left alone it goes with its part.
            var controller = part.TryGetAnimationController(property) ?? throw new InvalidOperationException($"{property} can't be held still");
            controller.Pause();
            var progress = time.Forever ? round : once;
            progress.SetReferenceParameter("clock", clock);
            progress.SetScalarParameter("wait", (float)time.WaitSteps);
            progress.SetScalarParameter("share", (float)time.ShareOfStep);
            controller.StartAnimation("Progress", progress);
        }
        clock.StartAnimation("Steps", count);
    }

    /// <summary>Lets go of <paramref name="item"/> when the look goes.</summary>
    public T Hold<T>(T item) where T : IDisposable
    {
        _held.Add(item);
        return item;
    }

    public void Dispose()
    {
        Root.Children.RemoveAll();
        foreach (var item in _held)
        {
            item.Dispose();
        }
        Root.Dispose();
    }
}

/// <summary>How long an animation takes, what it waits before it, in real seconds, and whether it plays over and over; and where a choppy glow has it.</summary>
internal readonly record struct PlayTime(double Seconds, double Wait, bool Forever)
{
    /// <summary>As often as WPF draws the moving glows (<see cref="ScreenBorder.FrameRate"/>).</summary>
    public const int StepsPerSecond = ScreenBorder.FrameRate;

    // A step comes a tenth of a step early: on a screen of 60 or 120 pictures a second it would otherwise fall just on a picture, now and then on the next.
    private const string Step = "Floor(clock.Steps + 0.1)";

    /// <summary>How far an animation is (0 to 1) as Windows works it out: one that goes round, and one that plays once.</summary>
    public const string RoundExpression = $"Mod({Step} * share, 1)", OnceExpression = $"Clamp(({Step} - wait) * share, 0, 1)";

    /// <summary>The share of the animation that one step is.</summary>
    public double ShareOfStep => 1 / (Seconds * StepsPerSecond);

    public double WaitSteps => Wait * StepsPerSecond;
}
