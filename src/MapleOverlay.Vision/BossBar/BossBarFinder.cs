using MapleOverlay.Core;

namespace MapleOverlay.Vision.BossBar;

/// <summary>Which part of the boss HP bar was recognised.</summary>
public enum BossBarCue
{
    /// <summary>The bar frame's two white lines with the notched corner at their right end.</summary>
    RightEnd,

    /// <summary>The portrait's white frame, the bar's lines starting beside it, and the HP % text under it.</summary>
    Portrait,
}

/// <summary>Where a boss HP bar was seen, in client-area pixels.</summary>
public readonly record struct BossBarSighting(BossBarCue Cue, ClientRect Box);

/// <summary>
/// Finds the boss HP bar at the top of the game area without calibration. The bar's fill can't be used (red, pink,
/// two-toned or almost all empty grey), but its frame is the same for every boss: two pure white lines 13 1x pixels
/// apart, ending on the right in a notched corner, with the boss portrait in a white square frame at the left end and
/// the HP % in a small box under it. The bar and portrait are centred on the game area. Measured on the maintainer's
/// screenshots at 720p, 1080p Ideal and 1440p Ideal (2026-12-16).
/// </summary>
/// <remarks>
/// A "line" pixel is pure white (every channel at least <see cref="WhiteLevel"/>) with a darker pixel directly above
/// or below it, so a pale sky doesn't count. Either cue is enough: the map window can cover the portrait and the %
/// at lower resolutions, and another window could cover the right end. Not thread-safe: one per detector.
/// </remarks>
internal sealed class BossBarFinder
{
    /// <summary>Every channel at least this counts as white.</summary>
    public const int WhiteLevel = 235;

    /// <summary>A neighbour this dark or darker (mean of the channels) makes a white pixel part of a line.</summary>
    public const int DarkNeighbourLevel = 200;

    /// <summary>In a video a pixel this bright is white: its colour is mixed with its neighbours', its brightness isn't.</summary>
    public const int VideoWhiteLevel = 215;

    // 1x measurements.
    private const double LineGap = 13;          // top frame line to bottom frame line
    private const double BarLength = 760;       // the frame lines' length
    private const double MinRightShare = 0.3;   // the lines must show together over this share of the bar
    private const double TopLineLowest = 22;    // the top line is in the rows above this
    private const double PortraitSize = 29;     // top to bottom line of the portrait's frame
    private const double PortraitMinWidth = 24; // its top line, between the rounded corners
    private const double PortraitMaxWidth = 32;
    private const double PortraitLowest = 10;
    private const double BarStartReach = 10;    // the bar's lines start this close right of the portrait
    private const double BarStartLength = 12;   // and run at least this far
    private const double PercentTop = 36;       // the HP % box, from the portrait's top line
    private const double PercentBottom = 47;
    private const double HalfWidth = 410;       // the search area, from the centre
    private const double StripHeight = 58;

    private readonly int _width;
    private readonly int _height;
    private readonly double _scale;
    private readonly ClientRect _area;
    private readonly bool[] _white;
    private readonly bool[] _line;
    private readonly byte[] _level;
    private readonly int[] _longestRun;
    private int _linesReady; // rows whose line pixels are worked out for this frame

    public BossBarFinder(int clientWidth, int clientHeight, double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        if (!(scale >= 1) || scale > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The UI scale must be between 1 and 8.");
        }
        _width = clientWidth;
        _height = clientHeight;
        _scale = scale;
        _area = SearchArea(clientWidth, clientHeight, scale);
        var cells = _area.Width * _area.Height;
        _white = new bool[cells];
        _line = new bool[cells];
        _level = new byte[cells];
        _longestRun = new int[_area.Height];
    }

    /// <summary>The strip at the top of the game area that is searched, in client-area pixels.</summary>
    public ClientRect Area => _area;

    /// <summary>The strip searched for a game area of this size at this UI scale.</summary>
    public static ClientRect SearchArea(int clientWidth, int clientHeight, double scale)
    {
        var half = (int)Math.Ceiling(HalfWidth * scale);
        var left = Math.Max(0, clientWidth / 2 - half);
        var right = Math.Min(clientWidth, clientWidth / 2 + half);
        var height = Math.Min(clientHeight, (int)Math.Ceiling(StripHeight * scale) + 3);
        return new ClientRect(left, 0, right - left, height);
    }

    /// <summary>The bar if it is on this frame, else null. The frame must be the size this finder was made for.</summary>
    /// <param name="luma">The brightness of a video's frame (<see cref="Core.Detection.CapturedFrame.Luma"/>), else empty.</param>
    public BossBarSighting? Find(ReadOnlySpan<byte> bgra, int stride, int width, int height, ReadOnlySpan<byte> luma = default)
    {
        if (width != _width || height != _height)
        {
            return null;
        }
        // Both cues start with a white line in the top rows: read those first, and the rest only if one is there.
        var topRows = Math.Min(H, (int)(TopLineLowest * _scale) + 2);
        Fill(bgra, luma, stride, 0, topRows);
        var widest = 0;
        for (var y = 0; y < topRows - 1; y++)
        {
            widest = Math.Max(widest, _longestRun[y]);
        }
        if (widest < (int)(PortraitMinWidth * _scale))
        {
            return null;
        }
        // The right end's lines end above the portrait's bottom and the % box: read those rows only if it isn't found.
        var lineRows = Math.Min(H, (int)((TopLineLowest + LineGap) * _scale) + 3);
        Fill(bgra, luma, stride, topRows - 1, lineRows);
        if (FindRightEnd() is { } right)
        {
            return right;
        }
        Fill(bgra, luma, stride, lineRows - 1, H);
        return FindPortrait();
    }

    private int W => _area.Width;

    private int H => _area.Height;

    // Reads rows [from, to) and works out the line pixels of rows [from, to - 1) (a row's line pixels need the row under
    // it), plus row to - 1 when it is the strip's last. Call with from = the previous call's to - 1.
    private void Fill(ReadOnlySpan<byte> bgra, ReadOnlySpan<byte> luma, int stride, int from, int to)
    {
        for (var y = from; y < to; y++)
        {
            var o = y * W;
            if (!luma.IsEmpty)
            {
                var bright = luma.Slice(y * _width + _area.X, W);
                for (var x = 0; x < W; x++)
                {
                    _white[o + x] = bright[x] >= VideoWhiteLevel;
                    _level[o + x] = bright[x];
                }
                continue;
            }
            var row = bgra.Slice(y * stride + _area.X * 4, W * 4);
            for (var x = 0; x < W; x++)
            {
                var i = x * 4;
                int b = row[i], g = row[i + 1], r = row[i + 2];
                _white[o + x] = Math.Min(b, Math.Min(g, r)) >= WhiteLevel;
                _level[o + x] = (byte)((b + g + r) / 3);
            }
        }
        var last = to == H ? H : to - 1;
        _linesReady = last;
        for (var y = from; y < last; y++)
        {
            var o = y * W;
            var run = 0;
            var longest = 0;
            for (var x = 0; x < W; x++)
            {
                var line = _white[o + x]
                    && ((y > 0 && _level[o - W + x] <= DarkNeighbourLevel) || (y + 1 < H && _level[o + W + x] <= DarkNeighbourLevel));
                _line[o + x] = line;
                run = line ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }
            _longestRun[y] = longest;
        }
    }

    private BossBarSighting? FindRightEnd()
    {
        var gap = (int)Math.Round(LineGap * _scale);
        var thick = Math.Max(1, (int)Math.Round(_scale));
        var minLength = (int)(MinRightShare * BarLength * _scale);
        var lowest = Math.Min(H, (int)(TopLineLowest * _scale));
        for (var top = 0; top < lowest; top++)
        {
            if (_longestRun[top] < minLength)
            {
                continue;
            }
            for (var bottom = top + gap - 1; bottom <= top + gap + 1 && bottom < _linesReady; bottom++)
            {
                if (_longestRun[bottom] < minLength)
                {
                    continue;
                }
                var start = -1;
                for (var x = 0; x <= W; x++)
                {
                    var both = x < W && _line[top * W + x] && _line[bottom * W + x];
                    if (both)
                    {
                        if (start < 0)
                        {
                            start = x;
                        }
                        continue;
                    }
                    if (start >= 0 && x - start >= minLength && HasNotch(top, bottom, x - 1, thick))
                    {
                        return new BossBarSighting(
                            BossBarCue.RightEnd, new ClientRect(_area.X + start, top, x - start + thick, bottom - top + 1));
                    }
                    start = -1;
                }
            }
        }
        return null;
    }

    // The frame's right end: just past the lines' last pixel the top line has stopped, and white turns down from it
    // into the rows under the top line and above the bottom one (the notched corner and the end of the frame).
    private bool HasNotch(int top, int bottom, int end, int thick)
    {
        for (var x = end + 1; x <= end + 2 * thick && x < W; x++)
        {
            if (_white[top * W + x])
            {
                continue;
            }
            if (AnyWhite(x, top + 1, Math.Min(bottom, top + 2 * thick + 1))
                && AnyWhite(x, Math.Max(top + 1, bottom - 2 * thick), bottom))
            {
                return true;
            }
        }
        return false;
    }

    private bool AnyWhite(int x, int fromY, int toY)
    {
        for (var y = fromY; y < toY; y++)
        {
            if (_white[y * W + x])
            {
                return true;
            }
        }
        return false;
    }

    private BossBarSighting? FindPortrait()
    {
        var size = PortraitSize * _scale;
        var gap = (int)Math.Round(LineGap * _scale);
        var minWidth = (int)(PortraitMinWidth * _scale);
        var maxWidth = PortraitMaxWidth * _scale;
        var side = (int)(4 * _scale);
        var lowest = Math.Min(H, (int)(PortraitLowest * _scale));
        for (var top = 0; top < lowest; top++)
        {
            if (_longestRun[top] < minWidth)
            {
                continue;
            }
            for (var bottom = (int)(top + size - 1.5); bottom <= (int)(top + size + 1.5) && bottom < H; bottom++)
            {
                if (_longestRun[bottom] < minWidth)
                {
                    continue;
                }
                var start = -1;
                for (var x = 0; x <= W; x++)
                {
                    var both = x < W && _line[top * W + x] && _line[bottom * W + x];
                    if (both)
                    {
                        if (start < 0)
                        {
                            start = x;
                        }
                        continue;
                    }
                    if (start >= 0)
                    {
                        var end = x - 1;
                        var length = x - start;
                        if (length >= minWidth && length <= maxWidth
                            && HasSide(start, top, bottom, side) && HasSide(end, top, bottom, side)
                            && top + gap < H && BarStartsAfter(end, top, top + gap)
                            && HasPercentText(start, end, top))
                        {
                            var right = Math.Min(W, end + (int)(BarStartReach * _scale));
                            return new BossBarSighting(
                                BossBarCue.Portrait, new ClientRect(_area.X + start, top, right - start, bottom - top + 1));
                        }
                    }
                    start = -1;
                }
            }
        }
        return null;
    }

    // A white column, near x, down most of the frame's height (the portrait's rounded corners make the top line
    // shorter than the frame, so its side may be a few pixels further out).
    private bool HasSide(int x, int top, int bottom, int reach)
    {
        var rows = bottom - top - 1;
        for (var c = Math.Max(0, x - reach); c <= Math.Min(W - 1, x + reach); c++)
        {
            var count = 0;
            for (var y = top + 1; y < bottom; y++)
            {
                if (_white[y * W + c])
                {
                    count++;
                }
            }
            if (count >= 0.7 * rows)
            {
                return true;
            }
        }
        return false;
    }

    private bool BarStartsAfter(int portraitEnd, int top, int bottom)
    {
        var length = (int)(BarStartLength * _scale);
        var reach = (int)(BarStartReach * _scale);
        for (var x = portraitEnd + 2; x <= portraitEnd + reach && x + length <= W; x++)
        {
            var all = true;
            for (var k = 0; k < length && all; k++)
            {
                all = _line[top * W + x + k] && _line[bottom * W + x + k];
            }
            if (all)
            {
                return true;
            }
        }
        return false;
    }

    // The HP % under the portrait: some white text in the box, but not a white block.
    private bool HasPercentText(int start, int end, int top)
    {
        var from = top + (int)(PercentTop * _scale);
        var to = Math.Min(H, top + (int)(PercentBottom * _scale));
        if (to <= from)
        {
            return false;
        }
        var count = 0;
        for (var y = from; y < to; y++)
        {
            for (var x = start; x <= end; x++)
            {
                if (_white[y * W + x])
                {
                    count++;
                }
            }
        }
        var area = (to - from) * (end - start + 1);
        return count >= 6 * _scale * _scale && count <= 0.4 * area;
    }
}
