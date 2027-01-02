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
    private readonly GlowStrength _strength;
    private readonly CompositionStage _stage;
    private readonly DesktopWindowTarget? _target;
    private CompositionLook? _look;
    private PixelRect _bounds;
    private float _opacity;

    /// <summary>Opens the window at <paramref name="bounds"/>, still fully see-through: <see cref="Fade"/> brings it up. Throws if Windows can't.</summary>
    /// <param name="build">Makes the look for a window of this size; called again for a new size.</param>
    public CompositionGlowWindow(PixelRect bounds, Func<CompositionStage, PixelRect, CompositionLook> build)
    {
        _build = build;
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
