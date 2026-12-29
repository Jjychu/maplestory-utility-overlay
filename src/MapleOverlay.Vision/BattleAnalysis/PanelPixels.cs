using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>
/// The panel's pixels at UI scale 1, counted from the top left pixel of its label's T. At scale n each is an n by n block
/// of the frame, of which one pixel is read. Anything outside the frame is neither white nor solid.
/// </summary>
internal readonly ref struct PanelPixels
{
    /// <summary>Every channel at least this counts as white.</summary>
    public const int WhiteLevel = 235;

    private readonly ReadOnlySpan<byte> _bgra;
    private readonly int _stride;
    private readonly int _width;
    private readonly int _height;
    private readonly int _x;
    private readonly int _y;
    private readonly int _scale;

    /// <param name="x">The frame pixel read for (0, 0): any pixel of its block.</param>
    /// <param name="y">Its row.</param>
    public PanelPixels(CapturedFrame frame, int x, int y, int scale)
    {
        _bgra = frame.Pixels.Span;
        _stride = frame.Stride;
        _width = frame.Width;
        _height = frame.Height;
        _x = x;
        _y = y;
        _scale = scale;
    }

    public bool IsWhite(int x, int y)
    {
        var i = Index(x, y);
        return i >= 0 && IsWhite(_bgra.Slice(i, 3));
    }

    public static bool IsWhite(ReadOnlySpan<byte> bgr) => bgr[1] >= WhiteLevel && bgr[0] >= WhiteLevel && bgr[2] >= WhiteLevel;

    /// <summary>The numbers' own colour, (228, 255, 0); their edges are blended with what is behind and don't count.</summary>
    public bool IsSolid(int x, int y)
    {
        var i = Index(x, y);
        return i >= 0 && _bgra[i] <= 30 && _bgra[i + 1] >= 243 && _bgra[i + 2] is >= 216 and <= 240;
    }

    private int Index(int x, int y)
    {
        var px = _x + x * _scale;
        var py = _y + y * _scale;
        return px < 0 || py < 0 || px >= _width || py >= _height ? -1 : py * _stride + px * CapturedFrame.BytesPerPixel;
    }
}
