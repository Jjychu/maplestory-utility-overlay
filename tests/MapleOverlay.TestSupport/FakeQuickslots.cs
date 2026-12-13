using MapleOverlay.Core;

namespace MapleOverlay.TestSupport;

/// <summary>A 720p-like bar: 32 px cells on a 35 px pitch from (700, 640). <see cref="SetUp"/> raises <see cref="Changed"/>.</summary>
public sealed class FakeQuickslots : IQuickslots
{
    public bool IsSetUp => Columns > 0;

    public int Columns { get; private set; }

    public event EventHandler? Changed;

    public void SetUp(int columns)
    {
        Columns = columns;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public static ClientRect Box(QuickslotSlot slot) => new(700 + slot.Column * 35, 640 + slot.Row * 35, 32, 32);

    public ClientRect? Cell(QuickslotSlot slot) => slot.Column < Columns ? Box(slot) : null;

    public QuickslotSlot? SlotAt(ClientRect box)
    {
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                if (Box(new QuickslotSlot(row, column)) == box)
                {
                    return new QuickslotSlot(row, column);
                }
            }
        }
        return null;
    }

    public Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync() =>
        Task.FromResult<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?>(null);

    public void ShowSetup()
    {
    }
}
