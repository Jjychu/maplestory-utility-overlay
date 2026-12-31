using System.Diagnostics;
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

    /// <summary>Whether a boss fight is recorded by itself, as its bar shows. Off: only once Battle Analysis runs (<see cref="RecordAnalysis"/>), or by hand.</summary>
    public bool RecordBossFights
    {
        get => Choices.RecordBossFights;
        set => Choose(s => s.RecordBossFights = value);
    }

    /// <summary>Whether a recording begins as Battle Analysis moves on, with a boss or without.</summary>
    public bool RecordAnalysis
    {
        get => Choices.RecordAnalysis;
        set => Choose(s => s.RecordAnalysis = value);
    }

    /// <summary>How many boss fights recorded by themselves are kept; a new one takes the place of the oldest.</summary>
    public int TemporaryToKeep
    {
        get => Math.Clamp(Choices.TemporaryToKeep, 1, DamageGraphSettings.MaxTemporaryToKeep);
        set => Choose(s => s.TemporaryToKeep = Math.Clamp(value, 1, DamageGraphSettings.MaxTemporaryToKeep));
    }

    /// <summary>After how many seconds with nothing going on a banner says that it is still recording; 0 for never.</summary>
    public int RemindAfterSeconds
    {
        get => Math.Clamp(Choices.RemindAfterSeconds, 0, DamageGraphSettings.MaxRemindAfterSeconds);
        set => Choose(s => s.RemindAfterSeconds = Math.Clamp(value, 0, DamageGraphSettings.MaxRemindAfterSeconds));
    }

    /// <summary>Whether a banner says to start Battle Analysis again after a transition.</summary>
    public bool RemindAfterTransition
    {
        get => Choices.RemindAfterTransition;
        set => Choose(s => s.RemindAfterTransition = value);
    }

    /// <summary>A quickslot bar gone for at least this many seconds was a transition.</summary>
    public int TransitionSeconds
    {
        get => Math.Clamp(Choices.TransitionSeconds, DamageGraphSettings.MinTransitionSeconds, DamageGraphSettings.MaxTransitionSeconds);
        set => Choose(s => s.TransitionSeconds = Math.Clamp(value, DamageGraphSettings.MinTransitionSeconds, DamageGraphSettings.MaxTransitionSeconds));
    }

    /// <summary>How many seconds Battle Analysis must be missing or standing still, with no boss HP, before a recorded boss fight whose boss is gone ends.</summary>
    public int LogEndSeconds
    {
        get => Math.Clamp(Choices.LogEndSeconds, DamageGraphSettings.MinLogEndSeconds, DamageGraphSettings.MaxLogEndSeconds);
        set => Choose(s => s.LogEndSeconds = Math.Clamp(value, DamageGraphSettings.MinLogEndSeconds, DamageGraphSettings.MaxLogEndSeconds));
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
        RefreshLabel();
        if (kind == FightKind.Boss && !RecordBossFights)
        {
            // Begun by Battle Analysis, maybe long after the bar showed.
            _picture = PictureAtStart ? TakePictureAsync() : null;
        }
        if (BannerAtStart)
        {
            _context?.Alerts?.FightBanner.Show(kind == FightKind.Boss ? "Logging this fight" : "Logging this run", icon: null, ModuleId);
        }
    }

    private void TellTooShort() =>
        _context?.Alerts?.FightBanner.Show($"Logging not saved: shorter than {ShortestSeconds} s", icon: null, ModuleId);

    private void AnnounceSaved(SavedFight fight, bool saved)
    {
        var what = fight.Temporary ? "Temporary fight" : fight.Kind == FightKind.Boss ? "Fight" : "Run";
        var damage = fight.Damage.Count > 0 ? $", {GraphText.Damage(fight.Damage[^1].Damage)}" : "";
        _context?.Alerts?.FightBanner.Show(saved ? $"{what} saved: {GraphText.Time(fight.Seconds)}{damage}" : $"{what} couldn't be saved", icon: null, ModuleId);
    }

    private void OnFightStarted(bool already)
    {
        // Begun by Battle Analysis before the bar showed: that fight wants its picture too.
        if (!RecordBossFights && !IsRecordingByHand && !(IsRecording && _picture is null))
        {
            return;
        }
        if (!already && !IsRecordingByHand) // the first boss of a recording by hand gives its picture
        {
            _picture = null; // of a fight that wasn't saved
        }
        if (_picture is null && PictureAtStart)
        {
            _picture = TakePictureAsync();
        }
    }

    private void OnFightEnded()
    {
        RefreshLabel();
        if (!IsRecordingByHand && _recording?.IsInBossFight != true) // one that goes on is saved later
        {
            _picture = null; // of a fight that wasn't worth saving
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
