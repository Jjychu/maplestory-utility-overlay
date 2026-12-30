using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Shape = System.Windows.Shapes.Path;

namespace MapleOverlay.Features.DamageGraph.Video;

/// <summary>The controls of a <see cref="RecordingPlayer"/> that are the same wherever it is shown.</summary>
internal sealed class PlayerControls
{
    private const string PlayIcon = "M1,0 L11,6 L1,12 Z", PauseIcon = "M1,0 H4 V12 H1 Z M8,0 H11 V12 H8 Z";
    private static readonly double[] Speeds = [0.25, 0.5, 1, 2];

    private readonly RecordingPlayer _player;
    private readonly Button _play = new() { Width = 40, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Shape _playIcon = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ComboBox _speed = new() { Width = 72, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _volume = new() { Width = 90, Maximum = 1, IsMoveToPointEnabled = true, SmallChange = 0.05, LargeChange = 0.1, VerticalAlignment = VerticalAlignment.Center };
    private bool? _showsPlaying;

    public PlayerControls(RecordingPlayer player)
    {
        _player = player;
        _playIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Theme.Text");
        _play.Content = _playIcon;
        _play.Click += (_, _) => player.Toggle();
        foreach (var speed in Speeds)
        {
            _speed.Items.Add(new ComboBoxItem { Content = FormattableString.Invariant($"{speed}×") });
        }
        Label(_speed, "Speed");
        Label(_volume, "Volume");
        Show();
        _speed.SelectionChanged += (_, _) => player.Speed = Speeds[_speed.SelectedIndex];
        _volume.ValueChanged += (_, _) => player.Volume = _volume.Value;

        var word = new TextBlock { Text = "Volume", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) };
        word.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        Sound = new StackPanel { Orientation = Orientation.Horizontal, Children = { _speed, word, _volume } };
        Transport = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
            Children = { _play, Jump("−5 s", "Back 5 seconds (Left arrow)", -RecordingPlayer.Step), Jump("+5 s", "On 5 seconds (Right arrow)", RecordingPlayer.Step) },
        };
    }

    /// <summary>Play, back and on.</summary>
    public StackPanel Transport { get; }

    /// <summary>Speed and volume.</summary>
    public StackPanel Sound { get; }

    /// <summary>Shows the player as it is now.</summary>
    public void Show()
    {
        (_speed.SelectedIndex, _volume.Value) = (Array.IndexOf(Speeds, _player.Speed), _player.Volume);
        if (_showsPlaying == _player.IsPlaying)
        {
            return;
        }
        _showsPlaying = _player.IsPlaying;
        _playIcon.Data = Geometry.Parse(_player.IsPlaying ? PauseIcon : PlayIcon);
        AutomationProperties.SetName(_play, _player.IsPlaying ? "Pause" : "Play");
        _play.ToolTip = _player.IsPlaying ? "Pause (Space)" : "Play (Space)";
    }

    private Button Jump(string text, string tip, double seconds)
    {
        var button = new Button { Content = text, ToolTip = tip, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) => _player.Jump(seconds);
        return button;
    }

    private static void Label(FrameworkElement element, string name)
    {
        AutomationProperties.SetName(element, name);
        element.ToolTip = name;
    }
}
