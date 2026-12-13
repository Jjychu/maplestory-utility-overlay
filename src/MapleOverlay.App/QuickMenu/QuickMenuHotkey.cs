using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.QuickMenu;

/// <summary>The system-wide hotkey registration. It only listens: nothing is ever sent to the game.</summary>
internal interface IHotkeyApi : IDisposable
{
    /// <summary>False if the combination can't be taken (another program has it).</summary>
    bool Register(ModifierKeys modifiers, int virtualKey);

    void Unregister();

    event EventHandler? Pressed;
}

/// <summary><c>RegisterHotKey</c> on a message-only window of this app.</summary>
internal sealed class Win32HotkeyApi : IHotkeyApi
{
    private const int Id = 1;
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _source;

    public Win32HotkeyApi()
    {
        var parameters = new HwndSourceParameters("MapleOverlay hotkey") { ParentWindow = new IntPtr(-3) }; // HWND_MESSAGE
        _source = new HwndSource(parameters);
        _source.AddHook(OnMessage);
    }

    public event EventHandler? Pressed;

    // ModifierKeys has the same bit values as the MOD_ constants.
    public bool Register(ModifierKeys modifiers, int virtualKey) =>
        RegisterHotKey(_source.Handle, Id, (uint)modifiers | MOD_NOREPEAT, (uint)virtualKey);

    public void Unregister() => UnregisterHotKey(_source.Handle, Id);

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && wParam.ToInt32() == Id)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

/// <summary>
/// Holds the hotkey only while the game is the foreground window, so the key works normally everywhere else,
/// including this app's own text boxes.
/// </summary>
internal sealed class QuickMenuHotkey : IDisposable
{
    private readonly IHotkeyApi _api;
    private readonly IForegroundWindowReader _foreground;
    private readonly IGameWindowTracker _game;
    private readonly Func<QuickMenuSettings> _settings;
    private readonly DispatcherTimer? _timer;
    private (ModifierKeys Modifiers, int Key)? _held;
    private (ModifierKeys Modifiers, int Key)? _refused;

    /// <param name="startTimer">True in the app; tests pass false and call <see cref="Refresh"/> themselves.</param>
    public QuickMenuHotkey(
        IHotkeyApi api, IForegroundWindowReader foreground, IGameWindowTracker game, Func<QuickMenuSettings> settings,
        bool startTimer = true)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _game = game ?? throw new ArgumentNullException(nameof(game));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _api.Pressed += OnPressed;
        if (startTimer)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => Refresh();
            _timer.Start();
        }
    }

    public event EventHandler? Pressed;

    /// <summary>Takes or releases the hotkey for the current foreground window and setting.</summary>
    public void Refresh()
    {
        var settings = _settings();
        var game = _game.State;
        (ModifierKeys, int)? wanted =
            settings.VirtualKey != 0 && game.ProcessId != 0 && _foreground.GetForegroundProcessId() == game.ProcessId
                ? (settings.Modifiers, settings.VirtualKey)
                : null;
        if (wanted == _held)
        {
            return;
        }
        if (_held is not null)
        {
            _api.Unregister();
            _held = null;
        }
        if (wanted is { } key)
        {
            if (_api.Register(key.Item1, key.Item2))
            {
                _held = key;
            }
            else if (_refused != key)
            {
                _refused = key;
                Trace.TraceWarning($"The quick menu hotkey {settings.Describe()} is taken by another program.");
            }
        }
    }

    public void Dispose()
    {
        _timer?.Stop();
        _api.Pressed -= OnPressed;
        _api.Dispose();
    }

    private void OnPressed(object? sender, EventArgs e) => Pressed?.Invoke(this, EventArgs.Empty);
}
