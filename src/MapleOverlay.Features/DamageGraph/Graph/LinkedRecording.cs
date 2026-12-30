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
    public static string Filter { get; } = $"Videos|{string.Join(";", RecordingWindow.Types.Select(t => "*" + t))}|All files|*.*";
}

/// <summary>
/// The videos the player links to fights, for a graph and for the list of saved fights: links one, plays it in a window of
/// its own, takes the link away.
/// </summary>
/// <param name="owner">What it belongs to; the player shows only while this is on screen.</param>
/// <param name="keep">Changes a saved fight and shows what changed: its name, what is done to it, how. False if it failed.</param>
internal sealed class LinkedRecording(FrameworkElement owner, IFightStore store, Func<string, string, Action, bool> keep)
{
    private string? _name;

    /// <summary>The moment of the fight that is playing; null when none is.</summary>
    public event Action<double?>? At;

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
            Menus.Item("Watch the recording", () => Watch(name, fight, 0)),
            Menus.Item("Link another recording", () => Link(name, fight)),
            Menus.Item("Remove the recording's link", () =>
            {
                Close();
                keep(name, "remove the recording's link", () => store.SetRecording(name, null, null));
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
        if (keep(name, "link the recording", () => store.SetRecording(name, path, start)))
        {
            Watch(name, fight with { Recording = path, RecordingStart = start }, 0);
        }
    }

    /// <summary>Shows a moment of the fight in its recording, if one is linked.</summary>
    public void Watch(string name, SavedFight fight, double seconds)
    {
        if (fight.Recording is not { } path)
        {
            return;
        }
        if (_name != name)
        {
            Close();
        }
        if (Shown is not { } window)
        {
            (window, _name) = (new RecordingWindow(), name);
            Shown = window;
            window.At += at => At?.Invoke(at);
            window.StartSet += start => keep(name, "keep where the fight starts", () => store.SetRecording(name, path, start));
            window.Closed += (_, _) =>
            {
                (Shown, _name) = (null, null);
                At?.Invoke(null);
            };
            window.Open(path, fight.RecordingStart, fight.Seconds, fight.Describe());
            if (owner.IsVisible)
            {
                window.Show();
            }
        }
        else if (owner.IsVisible)
        {
            window.Activate();
        }
        window.GoTo(seconds);
    }

    /// <summary>To a moment of the fight in the recording if it is open; its window stays where it is.</summary>
    public void GoTo(double seconds) => Shown?.GoTo(seconds);

    public void Close() => Shown?.Close();
}
