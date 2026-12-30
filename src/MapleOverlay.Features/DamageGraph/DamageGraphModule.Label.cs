namespace MapleOverlay.Features.DamageGraph;

// The "REC" label over the game while something is recorded.
public sealed partial class DamageGraphModule
{
    private RecordingLabel? _label;
    private bool _layoutPreview;

    /// <summary>Something is being recorded now, however it began.</summary>
    public bool IsRecording => _context is { } context && _recording?.Progress(context.Clock.Now) is not null;

    /// <summary>Whether a "REC" label shows over the game while recording.</summary>
    public bool ShowsLabel
    {
        get => Choices.RecordingLabel;
        set
        {
            Choose(s => s.RecordingLabel = value);
            RefreshLabel();
        }
    }

    public object? CreateWidget()
    {
        _label = new RecordingLabel();
        RefreshLabel();
        return _label;
    }

    public void SetLayoutPreview(bool on)
    {
        _layoutPreview = on;
        RefreshLabel();
    }

    private void RefreshLabel() => _label?.Show(_layoutPreview || (ShowsLabel && IsRecording));
}
