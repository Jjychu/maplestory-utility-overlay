using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// Stands in for the calibration window while it records: a small window over the game with the status and Stop, so
/// the player can see the game, trigger the icon and stop. Closing it stops too.
/// </summary>
internal sealed class RecordingBar : Window
{
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private bool _done;

    public RecordingBar(Action stop)
    {
        Title = "Recording";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        ShowActivated = false; // the game keeps the keyboard
        DarkTheme.Apply(this);

        var button = AppDialog.Button("Stop", "Primary");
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

    /// <summary>Closes it without stopping: the recording has already ended.</summary>
    public void Dismiss()
    {
        _done = true;
        Close();
    }
}
