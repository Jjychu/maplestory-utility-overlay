using System.IO;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.DamageGraph.Video;
using Microsoft.Win32;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The video files that can be picked.</summary>
public static class VideoTypes
{
    /// <summary>For a dialog that asks for a file.</summary>
    public static string Filter { get; } = $"Videos|{string.Join(";", RecordingPlayer.Types.Select(t => "*" + t))}|All files|*.*";
}

/// <summary>
/// The videos the player links to fights, for a graph and for the list of saved fights: links one, plays it in a window of
/// its own or where its owner puts it, takes the link away. There is one player, so a video is only ever in one of the two.
/// </summary>
/// <param name="owner">What it belongs to; the player shows only while this is on screen.</param>
/// <param name="keep">Changes a saved fight and shows what changed: its name, what is done to it, how. False if it failed.</param>
internal sealed class LinkedRecording
{
    private readonly FrameworkElement _owner;
    private readonly IFightStore _store;
    private readonly Func<string, string, Action, bool> _keep;
    private string? _name;
    private bool _closing;

    public LinkedRecording(FrameworkElement owner, IFightStore store, Func<string, string, Action, bool> keep)
    {
        (_owner, _store, _keep) = (owner, store, keep);
        Player.At += at => At?.Invoke(at);
        Player.StartSet += start =>
        {
            if (_name is { } name && Player.Path is { } path)
            {
                _keep(name, "keep where the fight starts", () => _store.SetRecording(name, path, start));
            }
        };
    }

    /// <summary>The moment of the fight that is playing; null when none is.</summary>
    public event Action<double?>? At;

    /// <summary>The video went to a window of its own or came back from it: the owner shows it, or no longer.</summary>
    public event Action? Moved;

    public RecordingPlayer Player { get; } = new();

    /// <summary>The owner has a place for the video, so that it needs no window unless one is asked for.</summary>
    public bool Inside { get; set; }

    /// <summary>Asks for a video file; null for none.</summary>
    internal Func<string?> PickVideo { get; set; } = () =>
    {
        var dialog = new OpenFileDialog
        {
            Title = "Pick the recording of this fight", Filter = VideoTypes.Filter,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    };

    internal RecordingWindow? Shown { get; private set; }

    /// <summary>What can be done with a fight's recording.</summary>
    public IReadOnlyList<Control> Menu(string name, SavedFight fight) => fight.Recording is null
        ? [Menus.Item("Link a recording", () => Link(name, fight))]
        :
        [
            Inside ? Menus.Item("Watch in its own window", () => WatchApart(name, fight)) : Menus.Item("Watch the recording", () => Watch(name, fight, 0)),
            Menus.Item("Link another recording", () => Link(name, fight)),
            Menus.Item("Remove the recording's link", () =>
            {
                Close();
                _keep(name, "remove the recording's link", () => _store.SetRecording(name, null, null));
            }),
        ];

    /// <summary>Asks for the video of a fight, links it and shows it.</summary>
    public void Link(string name, SavedFight fight)
    {
        if (PickVideo() is not { } path)
        {
            return;
        }
        var start = RecordingStart.Guess(path, fight.StartedUtc, File.GetCreationTime(path), null);
        Close();
        if (_keep(name, "link the recording", () => _store.SetRecording(name, path, start)))
        {
            Watch(name, fight with { Recording = path, RecordingStart = start }, 0);
        }
    }

    /// <summary>Shows a moment of the fight in its recording, if one is linked.</summary>
    public void Watch(string name, SavedFight fight, double seconds)
    {
        if (!Load(name, fight))
        {
            return;
        }
        if (!Inside || Shown is not null)
        {
            Show();
        }
        Player.GoTo(seconds);
    }

    /// <summary>Opens the fight's recording, without a window for it. It stays as it is if it is open. False if none is linked.</summary>
    public bool Load(string name, SavedFight fight)
    {
        if (fight.Recording is not { } path)
        {
            return false;
        }
        if (_name != name || Player.Path != path)
        {
            Close();
            _name = name;
            Player.Open(path, fight.RecordingStart, fight.Seconds, fight.Describe());
        }
        return true;
    }

    /// <summary>Shows the fight's recording in a window of its own, at the moment it is at.</summary>
    public void WatchApart(string name, SavedFight fight)
    {
        if (Load(name, fight))
        {
            Show();
        }
    }

    /// <summary>Takes the video out of its window; the owner shows it, at the moment it is at.</summary>
    public void PutBack() => Shown?.Close();

    /// <summary>To a moment of the fight in the recording if it is open; its window stays where it is.</summary>
    public void GoTo(double seconds) => Player.GoTo(seconds);

    public void Close()
    {
        _closing = true;
        Shown?.Close();
        _closing = false;
        if (_name is not null)
        {
            _name = null;
            Player.Close();
        }
    }

    private void Show()
    {
        if (Shown is { } open)
        {
            if (_owner.IsVisible)
            {
                open.Activate();
            }
            return;
        }
        (Player.Screen.Parent as Panel)?.Children.Remove(Player.Screen);
        var window = Shown = new RecordingWindow(Player);
        window.Closed += (_, _) =>
        {
            Shown = null;
            if (_closing)
            {
                return;
            }
            if (Inside)
            {
                Moved?.Invoke();
            }
            else
            {
                Close();
            }
        };
        if (_owner.IsVisible)
        {
            window.Show();
        }
        Moved?.Invoke();
    }
}
