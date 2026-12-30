using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Video;

/// <summary>A window for a <see cref="RecordingPlayer"/>. Whoever closes it decides what becomes of the player.</summary>
internal sealed class RecordingWindow : Window
{
    private const double Thumb = 14;

    private readonly StackPanel _message = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
    private readonly TextBlock _why = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 460 };
    private readonly Button _external = new() { Content = "Open in your video player", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _controls = new() { Margin = new Thickness(12, 8, 12, 12) };
    private readonly Slider _position = new() { IsMoveToPointEnabled = true, SmallChange = RecordingPlayer.Step, LargeChange = RecordingPlayer.Step, Maximum = 1 };
    private readonly Grid _mark = new() { Height = 3, Margin = new Thickness(Thumb / 2, 0, Thumb / 2, 0) };
    private readonly PlayerControls _buttons;
    private readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _hint = new() { Text = "Where the fight starts in this video isn't known: go to the moment the boss's HP bar appears and click \"The fight starts here\".", TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };
    private bool _showing;

    public RecordingWindow(RecordingPlayer player)
    {
        Player = player;
        Width = 960;
        Height = 640;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        _external.Click += (_, _) => OpenExternal();
        _message.Children.Add(_why);
        _message.Children.Add(_external);
        _buttons = new PlayerControls(player);
        AutomationProperties.SetName(_position, "Position in the video");
        _position.ValueChanged += (_, e) =>
        {
            if (!_showing)
            {
                player.Seek(e.NewValue);
            }
        };

        DockPanel.SetDock(_buttons.Sound, Dock.Right);
        var here = new Button
        {
            Content = "The fight starts here", Margin = new Thickness(12, 0, 0, 0),
            ToolTip = "Go to the moment the boss's HP bar appears and click this; the graph and the recording then match.",
        };
        here.Click += (_, _) => player.StartHere();
        DockPanel.SetDock(here, Dock.Right);
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");

        _controls.Children.Add(_position);
        _controls.Children.Add(_mark);
        _controls.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { _buttons.Sound, _buttons.Transport } });
        _controls.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { here, _time } });
        _controls.Children.Add(_hint);

        DockPanel.SetDock(_controls, Dock.Bottom);
        var screen = new Grid { Children = { player.Screen, _message } };
        screen.SetResourceReference(Panel.BackgroundProperty, "Theme.Panel");
        Content = new DockPanel { Children = { _controls, screen } };

        PreviewKeyDown += (_, e) => e.Handled = player.Pressed(e.Key);
        player.Changed += ShowPlayer;
        Closed += (_, _) =>
        {
            player.Changed -= ShowPlayer;
            screen.Children.Remove(player.Screen);
        };
        ShowPlayer();
    }

    public RecordingPlayer Player { get; }

    /// <summary>The video's seconds before, during and after the fight.</summary>
    internal static (double Before, double Fight, double After) Parts(double start, double fightSeconds, double length)
    {
        var from = Math.Clamp(start, 0, length);
        var to = Math.Clamp(start + fightSeconds, from, length);
        return (from, to - from, length - to);
    }

    private void ShowPlayer()
    {
        Title = Player.Caption.Length > 0 ? $"Recording: {Player.Caption}" : "Recording";
        _why.Text = Player.Problem ?? "";
        _message.Visibility = Player.Problem is null ? Visibility.Collapsed : Visibility.Visible;
        _external.Visibility = CanOpenExternal(Player.Path) ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = Player is { Start: null, Problem: null } ? Visibility.Visible : Visibility.Collapsed;
        _controls.IsEnabled = Player.IsOpen;
        _buttons.Show();
        ShowPosition();
    }

    private void ShowPosition()
    {
        var length = Player.Length ?? Math.Max(1, Player.VideoSeconds);
        _showing = true;
        _position.Maximum = length;
        if (!_position.IsMouseCaptureWithin) // not from under the hand that drags it
        {
            _position.Value = Player.VideoSeconds;
        }
        _showing = false;
        _time.Text = Player.IsOpen ? RecordingPlayer.Written(Player.VideoSeconds, Player.Start, Player.FightSeconds) : "";
        _mark.ColumnDefinitions.Clear();
        _mark.Children.Clear();
        if (Player.Start is { } start && Player.Length is not null)
        {
            var (before, fight, after) = Parts(start, Player.FightSeconds, length);
            foreach (var part in new[] { before, fight, after })
            {
                _mark.ColumnDefinitions.Add(new() { Width = new GridLength(part, GridUnitType.Star) });
            }
            var bar = new Border { CornerRadius = new CornerRadius(1.5), ToolTip = "The fight" };
            bar.SetResourceReference(Border.BackgroundProperty, "Theme.Accent");
            Grid.SetColumn(bar, 1);
            _mark.Children.Add(bar);
        }
    }

    /// <summary>A file that is there and is a video by its ending: the path comes from a saved file, so nothing else is run.</summary>
    internal static bool CanOpenExternal(string? path) =>
        path is not null && RecordingPlayer.Types.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) && File.Exists(path);

    private void OpenExternal()
    {
        if (!CanOpenExternal(Player.Path))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(System.IO.Path.GetFullPath(Player.Path!)) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't open a recording: {ex.Message}");
        }
    }
}
