using System.Diagnostics;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

// The picture taken when a boss fight starts, and the window of the saved fights.
public sealed partial class DamageGraphModule
{
    private Task<byte[]?>? _picture;
    private SavedFightsWindow? _fightsWindow;

    /// <summary>The picture taken for the fight being recorded, if any.</summary>
    internal Task? PictureOfFight => _picture;

    /// <summary>Whether a picture of the game is taken when a boss fight starts. Saved at once.</summary>
    public bool PictureAtStart
    {
        get => _context?.Settings.Get<DamageGraphSettings>().PictureAtStart ?? true;
        set
        {
            if (_context?.Settings is { } section)
            {
                var settings = section.Get<DamageGraphSettings>();
                settings.PictureAtStart = value;
                section.Set(settings);
            }
        }
    }

    private void OnFightStarted(FightRecorder recorder, BossFightStarted evt)
    {
        var already = recorder.IsInBossFight;
        recorder.On(evt);
        if ((!already || _picture is null) && PictureAtStart)
        {
            _picture = TakePictureAsync();
        }
    }

    // It is kept in memory until the fight is saved, so a fight that isn't worth saving leaves nothing on the disk.
    private async Task<byte[]?> TakePictureAsync()
    {
        try
        {
            return await _context!.Actions.PictureOfGameAsync() is { } picture ? await Task.Run(() => FightPicture.Encode(picture)) : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Couldn't take a picture at the start of the fight: {ex.Message}");
            return null;
        }
    }

    // One still being taken isn't waited for: the fight matters more, and the app may be closing.
    private byte[]? TakenFor(SavedFight fight)
    {
        if (fight.Kind != FightKind.Boss)
        {
            return null;
        }
        var picture = _picture is { IsCompletedSuccessfully: true } taken ? taken.Result : null;
        _picture = null;
        return picture;
    }

    /// <summary>Opens the window with all saved fights, or brings it to the front.</summary>
    public void OpenSavedFights()
    {
        if (_fightsWindow is null)
        {
            _fightsWindow = new SavedFightsWindow(_store, OpenGraph, OnFightEdited, (title, question, action) => _context?.Actions.Confirm(title, question, action) == true);
            FightSaved += OnSavedWhileOpen;
            _fightsWindow.Closed += (_, _) =>
            {
                FightSaved -= OnSavedWhileOpen;
                _fightsWindow = null;
            };
            _fightsWindow.Show();
        }
        _fightsWindow.Activate();
    }

    private void OnSavedWhileOpen(object? sender, EventArgs e) =>
        _fightsWindow?.Dispatcher.BeginInvoke(() => _fightsWindow?.Refresh());

    // A fight was renamed or deleted: the page's last fight and an open graph show it too.
    private void OnFightEdited(string name)
    {
        lock (_lastGate)
        {
            _lastKnown = false;
        }
        _window?.Reread(name);
        FightSaved?.Invoke(this, EventArgs.Empty);
    }
}
