using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision;

/// <summary>
/// A video in which the recorder enlarged the game: played at 1366x768, recorded at 2560x1440. It looks like the game's own
/// enlargement at the Default UI size (<see cref="EnlargedUi"/>), but light is blended instead of levels, and the picture is
/// placed freely: part of a pixel off and up to a pixel smaller than the video. That smears thin letters enough that
/// nothing can be read as if the game had drawn them. This finds out how it was placed and gives back the game's own picture.
/// </summary>
/// <remarks>
/// Measured on the one real recording of this kind: 1.8733 across from 0.55 and 1.8741 down from 0, plain bilinear, about half
/// a level off, where the game's way is off by 2 to 3. In 57 other recordings this way was at best 0.8 times as far off as the
/// game's. Not thread-safe, and the frame it returns is overwritten by the next one.
/// </remarks>
public sealed class RecorderEnlargement
{
    /// <summary>The one game size whose UI also looks, enlarged, like the Default UI size of a bigger one.</summary>
    public const int GameWidth = 1366, GameHeight = 768;

    // Where the picture may start and end, in the game's pixels from the video's edges, further in or past them. A picture one
    // whole pixel of the game further on fits as well as the right one, so the start is looked for within less than one.
    private const double StartsPast = 0.35, StartsIn = 0.6, EndsPast = 0.55, EndsIn = 1.35;
    private const double CoarseStep = 0.5, FinestStep = 0.03;

    private const int LinesCompared = 40; // of each picture, both ways
    private const int EdgeLeftOut = 3;    // drawn pixels: the picture's edge is blended with black
    private const double LeastDetail = 1; // a picture that fits the game's way this well is too plain to tell
    private const double ClearlyBetter = 0.5;

    private readonly EnlargedUi _ui;

    private RecorderEnlargement(int width, int height, EnlargedUi.Placement columns, EnlargedUi.Placement rows)
    {
        (Columns, Rows) = (columns, rows);
        _ui = new EnlargedUi(width, height, GameWidth, GameHeight, columns, rows);
    }

    internal EnlargedUi.Placement Columns { get; }

    internal EnlargedUi.Placement Rows { get; }

    /// <summary>Whether a video of this size can be the enlarged game.</summary>
    public static bool IsPossible(int width, int height) =>
        height > GameHeight && Math.Abs((width / (double)height) - (GameWidth / (double)GameHeight)) < 0.005;

    /// <summary>How the recorder enlarged the game; null if it didn't, or the pictures don't tell.</summary>
    /// <param name="pictures">The brightness of a few whole pictures of the video.</param>
    public static RecorderEnlargement? Find(IReadOnlyList<byte[]> pictures, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        if (!IsPossible(width, height)
            || Place(pictures, width, height, columns: true) is not { } columns
            || Place(pictures, width, height, columns: false) is not { } rows)
        {
            return null;
        }
        return new RecorderEnlargement(width, height, columns, rows);
    }

    /// <summary>The part of the video's frame that is read to give back a part of the game's picture.</summary>
    public ClientRect Needed(ClientRect part) => _ui.Needed(part);

    /// <summary>The game's own picture, of which only <paramref name="parts"/> are filled in; null for all of it.</summary>
    public CapturedFrame Restore(CapturedFrame frame, IReadOnlyList<ClientRect>? parts)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var restored = _ui.Restore(frame, parts switch
        {
            null => new ClientRect(0, 0, GameWidth, GameHeight),
            { Count: 0 } => new ClientRect(0, 0, 1, 1), // nothing is looked at
            _ => parts[0],
        });
        foreach (var part in parts?.Skip(1) ?? [])
        {
            restored = _ui.Restore(frame, part); // into the same picture
        }
        return new CapturedFrame(restored.Width, restored.Height, restored.Stride, restored.Pixels, frame.Timestamp, parts, restored.Luma);
    }

    // Along one side: the place that fits best, if it fits clearly better than either way of the game's.
    private static EnlargedUi.Placement? Place(IReadOnlyList<byte[]> pictures, int width, int height, bool columns)
    {
        var (frame, drawn) = columns ? (width, GameWidth) : (height, GameHeight);
        var scale = height / (double)GameHeight;
        var plain = EnlargedUi.Axis.OfGame(frame, drawn, scale, filtered: false);
        var filtered = EnlargedUi.Axis.OfGame(frame, drawn, scale, filtered: true);
        var telling = new List<byte[]>();
        var game = 0.0;
        foreach (var picture in pictures)
        {
            var misfit = Math.Min(Misfit(plain, picture, light: false), Misfit(filtered, picture, light: false));
            if (misfit >= LeastDetail)
            {
                telling.Add(picture);
                game += misfit;
            }
        }
        if (telling.Count == 0)
        {
            return null;
        }

        var best = (Misfit: double.MaxValue, Start: 0.0, End: 0.0);
        for (var start = -StartsPast * scale; start <= StartsIn * scale; start += CoarseStep)
        {
            for (var end = frame - (EndsIn * scale); end <= frame + (EndsPast * scale); end += CoarseStep)
            {
                Try(start, end);
            }
        }
        for (var step = CoarseStep / 2; step >= FinestStep; step /= 2)
        {
            double before;
            do
            {
                before = best.Misfit;
                var (_, start, end) = best;
                for (var i = -1; i <= 1; i++)
                {
                    for (var j = -1; j <= 1; j++)
                    {
                        if (i != 0 || j != 0)
                        {
                            Try(start + (i * step), end + (j * step));
                        }
                    }
                }
            }
            while (best.Misfit < before);
        }
        return best.Misfit <= game * ClearlyBetter ? PlacedAt(best.Start, best.End) : null;

        EnlargedUi.Placement PlacedAt(double start, double end) => new((end - start) / drawn, start);

        void Try(double start, double end)
        {
            if (start < -StartsPast * scale || start > StartsIn * scale)
            {
                return;
            }
            var axis = new EnlargedUi.Axis(frame, drawn, PlacedAt(start, end), filtered: false);
            var misfit = telling.Sum(picture => Misfit(axis, picture, light: true));
            if (misfit < best.Misfit)
            {
                best = (misfit, start, end);
            }
        }

        // The mean over the pixels of some lines across the picture.
        double Misfit(EnlargedUi.Axis axis, byte[] picture, bool light)
        {
            var (lines, step) = columns ? (height, 1) : (width, width);
            var sum = 0.0;
            for (var i = 0; i < LinesCompared; i++)
            {
                var line = ((2 * i) + 1) * lines / (2 * LinesCompared);
                sum += axis.Misfit(picture.AsSpan(columns ? line * width : line), step, EdgeLeftOut, drawn - EdgeLeftOut, light);
            }
            return sum / (LinesCompared * frame);
        }
    }
}
