using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MapleOverlay.Features.DamageGraph.Video;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The video of the fight that the player linked, watched from any moment of the graph: in a window of its own, or here,
/// inside the chart behind its lines or above the graph.
/// </summary>
internal sealed partial class FightGraphPane
{
    private const double LeastHeight = 60;

    // The chart's background lies over the video, as see-through as the player made the chart.
    private readonly Border _veil = new() { Focusable = false };
    private readonly Grid _behind = new() { ClipToBounds = true, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly Grid _above = new() { Visibility = Visibility.Collapsed };
    private readonly GridSplitter _between = new() { Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows, ToolTip = "Drag to give the video or the graph more room", Visibility = Visibility.Collapsed };
    private readonly Grid _body = new();
    private readonly VideoStrip _strip;

    internal LinkedRecording Recording { get; }

    /// <summary>The bar under the chart with the video's controls.</summary>
    internal VideoStrip Strip => _strip;

    private VideoStrip MakeStrip()
    {
        var strip = new VideoStrip(Recording.Player, _options) { Visibility = Visibility.Collapsed };
        strip.LinkAsked += () =>
        {
            if (_browser is { Name: { } name, Current: { } fight })
            {
                Recording.Link(name, fight);
            }
        };
        strip.ApartAsked += () =>
        {
            if (_browser is { Name: { } name, Current: { } fight })
            {
                Recording.WatchApart(name, fight);
            }
        };
        strip.BackAsked += Recording.PutBack;
        strip.Changed += () =>
        {
            _save(_options);
            ShowVideo();
        };
        Recording.Moved += ShowVideo;
        Recording.Player.Changed += ShowStrip;
        View.Drawn += PlaceBehind;
        KeyDown += (_, e) =>
        {
            // What has the focus has the key first; a box to write in needs it even if it doesn't say so.
            if (_options.ShowVideo && Recording.Shown is null && e.OriginalSource is not TextBoxBase && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = Recording.Player.Pressed(e.Key);
            }
        };
        return strip;
    }

    // The chart with the room for a video above it.
    private Grid BuildBody()
    {
        _veil.SetResourceReference(Border.BackgroundProperty, "Theme.Bg");
        _behind.Children.Add(_veil);
        _chart.Children.Insert(0, _behind);
        _between.SetResourceReference(BackgroundProperty, "Theme.Line");
        _between.DragCompleted += (_, _) =>
        {
            var (video, graph) = (_body.RowDefinitions[0].ActualHeight, _body.RowDefinitions[2].ActualHeight);
            if (video + graph > 0)
            {
                _options.VideoShare = video / (video + graph);
                _save(_options);
            }
        };
        _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _body.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(_between, 1);
        Grid.SetRow(_chart, 2);
        foreach (var part in new UIElement[] { _above, _between, _chart })
        {
            _body.Children.Add(part);
        }
        return _body;
    }

    private void SwitchVideo(bool on)
    {
        _options.ShowVideo = Recording.Inside = on;
        if (on)
        {
            Recording.PutBack(); // it is asked for here
        }
    }

    // Shows the open fight's video here, or not, as the options say.
    private void ShowVideo()
    {
        if (_browser is not { Name: { } name, Current: { } fight })
        {
            return;
        }
        Recording.Inside = _options.ShowVideo;
        if (_options.ShowVideo)
        {
            Recording.Load(name, fight);
        }
        else if (Recording.Shown is null)
        {
            Recording.Close();
        }
        var here = _options.ShowVideo && fight.Recording is not null && Recording.Shown is null && Recording.Player.Problem is null;
        var (behind, above) = (here && _options.VideoPlace == VideoPlace.Behind, here && _options.VideoPlace == VideoPlace.Above);
        if (Recording.Shown is null)
        {
            Put(behind ? _behind : above ? _above : null);
        }
        _behind.Visibility = behind ? Visibility.Visible : Visibility.Collapsed;
        _above.Visibility = _between.Visibility = above ? Visibility.Visible : Visibility.Collapsed;
        var (video, graph) = (_body.RowDefinitions[0], _body.RowDefinitions[2]);
        (video.MinHeight, graph.MinHeight) = above ? (LeastHeight, LeastHeight) : (0, 0);
        video.Height = above ? new GridLength(_options.ShareOfVideo, GridUnitType.Star) : new GridLength(0);
        graph.Height = new GridLength(above ? 1 - _options.ShareOfVideo : 1, GridUnitType.Star);
        View.OverVideo = behind ? 1 - _options.Transparency : null;
        _veil.Opacity = 1 - _options.Transparency;
        PlaceBehind();
        ShowStrip();
    }

    // The video's one place; moving it doesn't stop it.
    private void Put(Panel? place)
    {
        var screen = Recording.Player.Screen;
        if (screen.Parent == place)
        {
            return;
        }
        (screen.Parent as Panel)?.Children.Remove(screen);
        place?.Children.Insert(0, screen);
    }

    // Right where the lines are: the numbers and the rows under them keep their background.
    private void PlaceBehind()
    {
        var area = View.ChartArea;
        var margin = new Thickness(area.X, area.Y, 0, 0);
        if (_behind.Margin != margin || _behind.Width != area.Width || _behind.Height != area.Height)
        {
            (_behind.Margin, _behind.Width, _behind.Height) = (margin, area.Width, area.Height);
        }
    }

    private void ShowStrip()
    {
        _strip.Visibility = _options.ShowVideo ? Visibility.Visible : Visibility.Collapsed;
        if (_options.ShowVideo)
        {
            _strip.Show(_browser.Current?.Recording is not null, Recording.Shown is not null);
        }
    }

    private void RecordingClicked()
    {
        if (_browser is not { Name: { } name, Current: { } fight })
        {
            return;
        }
        if (fight.Recording is null)
        {
            Recording.Link(name, fight);
        }
        else
        {
            Menus.Toggle(_recordingButton, Recording.Menu(name, fight));
        }
    }

    private void Watch(double seconds)
    {
        if (_browser is { Name: { } name, Current: { } fight })
        {
            Recording.Watch(name, fight, seconds);
        }
    }
}
