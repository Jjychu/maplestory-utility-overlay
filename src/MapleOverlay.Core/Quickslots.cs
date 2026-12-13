namespace MapleOverlay.Core;

/// <summary>A quickslot cell by position on the bar, so it means the same at every resolution.</summary>
/// <param name="Row">0 is the upper row.</param>
/// <param name="Column">Counted from the bar's left end, starting at 0.</param>
public readonly record struct QuickslotSlot(int Row, int Column);

/// <summary>One skill a module wants watched for its ready flash.</summary>
/// <param name="SkillId">Published as <c>SkillReady.SkillId</c>.</param>
/// <param name="Slot">Its slot, or null for a skill that was only boxed during calibration.</param>
/// <param name="Icon">The skill's icon captured while ready, if any.</param>
public sealed record QuickslotWatch(string SkillId, QuickslotSlot? Slot, TemplateImageData? Icon);

/// <summary>Implemented by a module that needs quickslot cells watched; the App builds the detector from it.</summary>
public interface IQuickslotWatcher
{
    IReadOnlyList<QuickslotWatch> QuickslotWatches { get; }

    /// <summary>Raised on the UI thread when <see cref="QuickslotWatches"/> may have changed.</summary>
    event EventHandler? QuickslotWatchesChanged;
}

/// <summary>The player's quickslot bar: where its cells are at the game's current size.</summary>
public interface IQuickslots
{
    /// <summary>True once the player has confirmed the bar's alignment and column count.</summary>
    bool IsSetUp { get; }

    /// <summary>Columns of the confirmed bar; 0 while it isn't set up.</summary>
    int Columns { get; }

    /// <summary>
    /// The cell's box in client-area pixels, or null when the bar isn't set up, has no such column, the game's size
    /// isn't known yet or the layout rules don't cover it.
    /// </summary>
    ClientRect? Cell(QuickslotSlot slot);

    /// <summary>The slot whose cell is where <paramref name="box"/> is, or null if none is.</summary>
    QuickslotSlot? SlotAt(ClientRect box);

    /// <summary>Takes one picture of the game and returns every cell's pixels; null if the game can't be captured.</summary>
    Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync();

    /// <summary>Opens the bar setup (detect, preview over the game, accept or correct).</summary>
    void ShowSetup();

    /// <summary>Raised on the UI thread when the cells may have moved.</summary>
    event EventHandler? Changed;

    /// <summary>The confirmed bar in a few words, e.g. "Default ratio, right aligned, 15 columns"; null without one.</summary>
    string? BarSummary => null;

    /// <summary>
    /// The bar setup as a WPF element for a settings page: while it is visible the found cells show over the game, and
    /// nothing is kept until the player saves. Null where there is none.
    /// </summary>
    object? CreateSetupView() => null;
}

/// <summary>An <see cref="IQuickslots"/> that knows no bar.</summary>
public sealed class NoQuickslots : IQuickslots
{
    public static NoQuickslots Instance { get; } = new();

    public bool IsSetUp => false;

    public int Columns => 0;

    public ClientRect? Cell(QuickslotSlot slot) => null;

    public QuickslotSlot? SlotAt(ClientRect box) => null;

    public Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync() =>
        Task.FromResult<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?>(null);

    public void ShowSetup()
    {
    }

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}
