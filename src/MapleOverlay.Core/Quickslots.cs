namespace MapleOverlay.Core;

/// <summary>A quickslot cell by position on the bar, so it means the same at every resolution.</summary>
/// <param name="Row">0 is the upper row.</param>
/// <param name="Column">Counted from the bar's left end, starting at 0.</param>
public readonly record struct QuickslotSlot(int Row, int Column);

/// <summary>One skill a module wants watched for its ready flash.</summary>
/// <param name="SkillId">Published as <c>SkillReady.SkillId</c>.</param>
/// <param name="Slot">Its slot, or null for a skill that was only boxed during calibration.</param>
/// <param name="Icon">The skill's icon captured while ready, if any.</param>
/// <param name="NoFlash">
/// The skill gives no white ready flash (the burst and mini burst buttons): it is ready when its cooldown number and
/// strip are gone, not when it flashes.
/// </param>
/// <param name="ReadsCooldown">
/// The skill's cooldown can reset partway through: its cooldown number is read so that such a reset counts as a skip.
/// </param>
/// <param name="Looks">
/// Only for a slot that holds two skills (a skill and its alternative look): both, the first being <paramref name="SkillId"/>
/// (used when the cell matches neither picture). The detector publishes the id of the one whose picture the cell matches
/// when it becomes ready. Null or one entry: the slot is this skill's alone.
/// </param>
/// <param name="RecordOnly">
/// Nothing alerts for the skill, its uses are only recorded: <c>SkillsUpAtFightStart</c> neither waits for it nor lists
/// it, so watching it changes nothing for the skills that do alert.
/// </param>
public sealed record QuickslotWatch(
    string SkillId, QuickslotSlot? Slot, TemplateImageData? Icon, bool NoFlash = false, bool ReadsCooldown = false,
    IReadOnlyList<QuickslotWatchLook>? Looks = null, bool RecordOnly = false);

/// <summary>One skill of a slot that holds two: the id to publish when it is showing, and its saved picture of the slot.</summary>
public sealed record QuickslotWatchLook(string SkillId, TemplateImageData? Icon);

/// <summary>Implemented by a module that needs quickslot cells watched; the App builds the detector from it.</summary>
public interface IQuickslotWatcher
{
    IReadOnlyList<QuickslotWatch> QuickslotWatches { get; }

    /// <summary>Raised on the UI thread when <see cref="QuickslotWatches"/> may have changed.</summary>
    event EventHandler? QuickslotWatchesChanged;
}

/// <summary>What to ask the player in the quickslot slot picker.</summary>
/// <param name="Title">The picker window's title.</param>
/// <param name="Hint">What to click and why.</param>
/// <param name="Taken">Slots that are already watched: dimmed and not pickable.</param>
/// <param name="Current">The slot now chosen, outlined; or null.</param>
/// <param name="Multiple">True to pick several and confirm; false to pick one with a click.</param>
/// <param name="Room">The most that may be picked.</param>
/// <param name="Looks">
/// Slots that hold one skill and can take a second, an alternative look of it: pickable, marked, with the skill's name
/// as the text. Null: none.
/// </param>
/// <param name="TakenNote">What a taken slot's tooltip says; null for the usual "already watched".</param>
public sealed record SlotPickRequest(
    string Title, string Hint, IReadOnlySet<QuickslotSlot> Taken, QuickslotSlot? Current, bool Multiple, int Room,
    IReadOnlyDictionary<QuickslotSlot, string>? Looks = null, string? TakenNote = null);

/// <summary>One slot the player picked, and its picture if the game could be captured.</summary>
public sealed record PickedSlot(QuickslotSlot Slot, TemplateImageData? Picture);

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

    /// <summary>
    /// Shows the bar as a grid with a picture of each cell and returns what the player picked; empty if nothing was.
    /// </summary>
    Task<IReadOnlyList<PickedSlot>> PickSlotsAsync(SlotPickRequest request) =>
        Task.FromResult<IReadOnlyList<PickedSlot>>([]);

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
