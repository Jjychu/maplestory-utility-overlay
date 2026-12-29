using System.Diagnostics;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

// The choices on the page, and what happens when a fight starts: its picture and banner.
public sealed partial class DamageGraphModule
{
    private Task<byte[]?>? _picture;

    /// <summary>The picture taken for the fight being recorded, if any.</summary>
    internal Task? PictureOfFight => _picture;

    /// <summary>Whether a picture of the game is taken when a boss fight starts. Saved at once, as the other choices here.</summary>
    public bool PictureAtStart
    {
        get => Choices.PictureAtStart;
        set => Choose(s => s.PictureAtStart = value);
    }

    /// <summary>Whether a banner says that a fight is being recorded, as it starts.</summary>
    public bool BannerAtStart
    {
        get => Choices.BannerAtStart;
        set => Choose(s => s.BannerAtStart = value);
    }

    /// <summary>Whether a banner says that a fight was saved.</summary>
    public bool BannerWhenSaved
    {
        get => Choices.BannerWhenSaved;
        set => Choose(s => s.BannerWhenSaved = value);
    }

    /// <summary>A fight or run shorter than this many seconds isn't saved.</summary>
    public int ShortestSeconds
    {
        get => Math.Clamp(Choices.ShortestSeconds, 0, DamageGraphSettings.MaxShortestSeconds);
        set => Choose(s => s.ShortestSeconds = Math.Clamp(value, 0, DamageGraphSettings.MaxShortestSeconds));
    }

    internal bool IsListOpen(string list) => Choices.OpenLists.Contains(list);

    internal void SetListOpen(string list, bool open) => Choose(s => _ = open ? s.OpenLists.Add(list) : s.OpenLists.Remove(list));

    private DamageGraphSettings Choices => _context?.Settings.Get<DamageGraphSettings>() ?? new();

    private void Choose(Action<DamageGraphSettings> change)
    {
        if (_context?.Settings is { } section)
        {
            var settings = section.Get<DamageGraphSettings>();
            change(settings);
            section.Set(settings);
        }
    }

    // Whether it will be long enough to be saved isn't known yet.
    private void Announce(FightKind kind)
    {
        if (BannerAtStart)
        {
            _context?.Alerts?.FightBanner.Show(kind == FightKind.Boss ? "Recording this fight" : "Recording this run", icon: null, ModuleId);
        }
    }

    private void AnnounceSaved(SavedFight fight, bool saved)
    {
        var what = fight.Kind == FightKind.Boss ? "Fight" : "Run";
        var damage = fight.Damage.Count > 0 ? $", {GraphText.Damage(fight.Damage[^1].Damage)}" : "";
        _context?.Alerts?.FightBanner.Show(saved ? $"{what} saved: {GraphText.Time(fight.Seconds)}{damage}" : $"{what} couldn't be saved", icon: null, ModuleId);
    }

    private void OnFightStarted(FightRecorder recorder, BossFightStarted evt)
    {
        var already = recorder.IsInBossFight;
        recorder.On(evt);
        if (!already)
        {
            _picture = null; // of a fight that wasn't saved
        }
        if (_picture is null && PictureAtStart)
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
