using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Video;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The bar under the graph while the fight's video shows with it: its controls, where it lies and how see-through the chart
/// is over it. Where there is no video to show it says why.
/// </summary>
internal sealed class VideoStrip : StackPanel
{
    private static readonly Thickness Gap = new(0, 6, 18, 0);

    private readonly RecordingPlayer _player;
    private readonly GraphOptions _options;
    private readonly PlayerControls _controls;
    private readonly WrapPanel _all = new(), _playing;
    private readonly TextBlock _time = new() { FontSize = 12, MinWidth = 96, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock _says = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _does = new() { Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly DockPanel _message;
    private readonly RadioButton _behind = new() { Content = "Behind the graph" }, _above = new() { Content = "Above the graph" };
    private readonly NumberBox _transparency = new() { Label = "Graph transparency", Minimum = 0, Maximum = 100, SmallChange = 5, Unit = "%" };
    private readonly StackPanel _seeThrough;
    private Action? _answer;
    private bool _showing;

    public VideoStrip(RecordingPlayer player, GraphOptions options)
    {
        (_player, _options, _controls) = (player, options, new PlayerControls(player));
        Margin = new Thickness(0, 2, 0, 0);
        _playing = new WrapPanel { Children = { Of(_controls.Transport, _time), Of(_controls.Sound) } };
        foreach (var (choice, place) in new[] { (_behind, VideoPlace.Behind), (_above, VideoPlace.Above) })
        {
            choice.SetResourceReference(StyleProperty, "SmallSegment");
            choice.GroupName = "Video";
            choice.Click += (_, _) =>
            {
                options.VideoPlace = place;
                Changed?.Invoke();
            };
        }
        var word = new TextBlock { Text = "Graph transparency", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        word.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _transparency.ValueChanged += (_, _) =>
        {
            if (!_showing)
            {
                options.VideoTransparency = _transparency.Value / 100;
                Changed?.Invoke();
            }
        };
        _seeThrough = Of(word, new SliderBox(_transparency) { Width = 220 });
        var apart = new Button { Content = "Video in own window", ToolTip = "Watch the recording in a window of its own", Height = 28 };
        apart.Click += (_, _) => ApartAsked?.Invoke();
        foreach (var part in new UIElement[] { _playing, Of(_behind, _above), _seeThrough, Of(apart) })
        {
            _all.Children.Add(part);
        }
        _does.Click += (_, _) => _answer?.Invoke();
        DockPanel.SetDock(_does, Dock.Left);
        _message = new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { _does, _says } };
        Children.Add(_all);
        Children.Add(_message);
    }

    /// <summary>The place or the transparency was changed; the options have it.</summary>
    public event Action? Changed;

    /// <summary>A video is to be linked to the fight.</summary>
    public event Action? LinkAsked;

    /// <summary>The video is to go to a window of its own.</summary>
    public event Action? ApartAsked;

    /// <summary>The video is to come back from its window.</summary>
    public event Action? BackAsked;

    /// <param name="linked">The fight has a recording.</param>
    /// <param name="apart">It is in a window of its own now.</param>
    public void Show(bool linked, bool apart)
    {
        _showing = true;
        _controls.Show();
        _playing.IsEnabled = _player.IsOpen;
        _time.Text = _player.IsOpen ? RecordingPlayer.Written(_player.VideoSeconds, _player.Start, _player.FightSeconds, withVideo: false) : "";
        (_behind.IsChecked, _above.IsChecked) = (_options.VideoPlace == VideoPlace.Behind, _options.VideoPlace == VideoPlace.Above);
        _transparency.Value = Math.Round(_options.Transparency * 100);
        _seeThrough.Visibility = _options.VideoPlace == VideoPlace.Behind ? Visibility.Visible : Visibility.Collapsed;
        _showing = false;

        var (says, does, answer) = (linked, apart, _player) switch
        {
            (false, _, _) => ("No recording is linked to this fight.", "Link a recording", LinkAsked),
            (_, true, _) => ("The recording is in its own window.", "Show it here", BackAsked),
            (_, _, { Problem: { } problem }) => (problem, "Link another recording", LinkAsked),
            (_, _, { Start: null }) => ("Where the fight starts in this video isn't known, so the graph can't follow it.", "Set the start", ApartAsked),
            _ => ("", "", (Action?)null),
        };
        (_says.Text, _does.Content, _answer) = (says, does, answer);
        _message.Visibility = says.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _all.Visibility = linked && !apart && _player.Problem is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static StackPanel Of(params UIElement[] parts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = Gap };
        foreach (var part in parts)
        {
            row.Children.Add(part);
        }
        return row;
    }
}
