using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// Stands in for the calibration window while it records (Stop) or while the player adjusts something in the game (Back to
/// wizard): a small window over the game with the status and one button. Closing it presses the button.
/// </summary>
internal sealed class RecordingBar : Window
{
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private bool _done;

    public RecordingBar(Action stop, string title = "Recording", string buttonText = "Stop")
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        ShowActivated = false; // the game keeps the keyboard
        DarkTheme.Apply(this);

        var button = AppDialog.Button(buttonText, "Primary");
        button.Click += (_, _) => Close();
        DockPanel.SetDock(button, Dock.Right);
        Content = new DockPanel { Margin = new Thickness(12), Children = { button, _status } };
        Closed += (_, _) =>
        {
            if (!_done)
            {
                _done = true;
                stop();
            }
        };
    }

    public string Status
    {
        set => _status.Text = value;
    }

    /// <summary>Shows it in the middle of an area given in screen pixels (the game's client area).</summary>
    public void ShowCenteredOver(int x, int y, int width, int height)
    {
        Show();
        // Twice: moving to a monitor with another scaling changes the window's size in pixels.
        for (var i = 0; i < 2; i++)
        {
            UpdateLayout();
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero,
                x + (int)((width - (ActualWidth * scale)) / 2), y + (int)((height - (ActualHeight * scale)) / 2), 0, 0,
                NoSize | NoZOrder | NoActivate);
        }
    }

    private const uint NoSize = 0x0001;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    /// <summary>Closes it without stopping: the recording has already ended.</summary>
    public void Dismiss()
    {
        _done = true;
        Close();
    }
}
