using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.Charges;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// One buff icon to look for, converted to grayscale once when created. The App builds these from the
/// calibration profile's icon templates (Vision can't reference Calibration).
/// </summary>
public sealed class BuffIconTemplate
{
    private readonly float[] _gray;

    private BuffIconTemplate(
        string id, IReadOnlyList<string> searchRegionIds, int width, int height, float[] gray, bool hasCountdown, CountdownLayout layout)
    {
        CountdownLayout = layout;
        HasCountdown = hasCountdown;
        Id = id;
        SearchRegionIds = searchRegionIds;
        Width = width;
        Height = height;
        _gray = gray;
    }

    /// <summary>Icon template id, also the buff id in events, e.g. <c>fatal</c>.</summary>
    public string Id { get; }

    /// <summary>
    /// Region ids the icon is searched in. The buff bar detector uses <c>buff-bar</c> and
    /// <c>buff-favorites</c> and ignores any other id (a template for another detector is never searched).
    /// </summary>
    public IReadOnlyList<string> SearchRegionIds { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>
    /// The icon carries a large countdown number (summons, many buffs): the number's area is left out of
    /// matching and the detector reads it, publishing <c>BuffTimerRead</c>.
    /// </summary>
    public bool HasCountdown { get; }

    /// <summary>
    /// The icon carries a count in a bottom corner: the corner is left out of matching and the detector reads
    /// it, publishing <c>ChargeCountRead</c>. Not together with <see cref="HasCountdown"/>.
    /// </summary>
    public bool HasCount { get; private init; }

    /// <summary>The picture shows its count in the bottom-left corner, so that corner is the one left out.</summary>
    internal bool CountAtLeft { get; private init; }

    /// <summary>Where the number is on the icon (only used with <see cref="HasCountdown"/>).</summary>
    public CountdownLayout CountdownLayout { get; }

    /// <summary>Grayscale pixels row by row, 0-255.</summary>
    internal ReadOnlySpan<float> Gray => _gray;

    /// <summary>Creates a template from 32-bit BGRA pixels (the layout of <c>CapturedFrame</c> and calibration template images).</summary>
    /// <param name="stride">Bytes per row; defaults to <c>width * 4</c>.</param>
    public static BuffIconTemplate FromBgra(
        string id,
        IEnumerable<string> searchRegionIds,
        int width,
        int height,
        ReadOnlySpan<byte> bgra,
        int? stride = null,
        bool hasCountdown = false,
        CountdownLayout? countdownLayout = null,
        bool hasCount = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Template id must not be empty.", nameof(id));
        }
        ArgumentNullException.ThrowIfNull(searchRegionIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var rowStride = stride ?? width * 4;
        if (rowStride < width * 4)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), rowStride, "Stride must be at least width * 4 bytes.");
        }
        if (bgra.Length < (long)rowStride * (height - 1) + width * 4)
        {
            throw new ArgumentException("Pixel buffer is too small for the given size and stride.", nameof(bgra));
        }

        var regions = searchRegionIds.Distinct(StringComparer.Ordinal).ToArray();
        var gray = new float[width * height];
        GrayImage.ToGray(bgra, rowStride, 0, 0, width, height, gray);
        return new BuffIconTemplate(id, regions, width, height, gray, hasCountdown, countdownLayout ?? CountdownLayout.Centered)
        {
            HasCount = hasCount,
            CountAtLeft = hasCount && width == height
                && ChargeCountReader.Look(new CapturedFrame(width, height, rowStride, bgra[..(rowStride * (height - 1) + width * 4)].ToArray(), default), 0, 0, width).AtLeft,
        };
    }
}
