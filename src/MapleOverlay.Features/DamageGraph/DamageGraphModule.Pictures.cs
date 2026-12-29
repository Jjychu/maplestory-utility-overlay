using System.Diagnostics;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

// The picture taken when a boss fight starts.
public sealed partial class DamageGraphModule
{
    private Task<byte[]?>? _picture;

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

    internal bool IsListOpen(string list) => (_context?.Settings.Get<DamageGraphSettings>() ?? new()).OpenLists.Contains(list);

    internal void SetListOpen(string list, bool open)
    {
        if (_context?.Settings is { } section)
        {
            var settings = section.Get<DamageGraphSettings>();
            _ = open ? settings.OpenLists.Add(list) : settings.OpenLists.Remove(list);
            section.Set(settings);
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
}
