namespace MapleOverlay.Calibration.Wizard;

/// <summary>Which side of a box an arrow-key nudge moves.</summary>
public enum BoxEdge
{
    Left,
    Top,
    Right,
    Bottom,
}

/// <summary>
/// The pixel arithmetic behind the wizard's precise box editing, free of any UI: placing a fixed-size box, moving and
/// nudging it, resizing one edge at a time with an optional square lock, and typing a size. Every method returns a box that
/// lies inside <c>bounds</c> (the image) and is at least <see cref="MinSide"/> wide and high, or the input box unchanged if
/// the requested change can't be made. Boxes are in client-area (screenshot) pixels.
/// </summary>
public static class BoxPlacement
{
    /// <summary>Smallest side a box can be nudged or typed down to.</summary>
    public const int MinSide = CalibrationSession.MinBoxSide;

    /// <summary>Arrow-key step with Shift held.</summary>
    public const int BigStep = 5;

    /// <summary>
    /// A box of exactly <paramref name="size"/> centered on pixel (<paramref name="x"/>, <paramref name="y"/>) (the clicked pixel),
    /// pushed back inside <paramref name="bounds"/> when it would stick out. For an even side the clicked pixel is the one right of center.
    /// A size that does not fit in the bounds at all is clipped to them.
    /// </summary>
    public static PixelRect PlaceCentered(PixelSize size, int x, int y, PixelSize bounds)
    {
        var w = Math.Min(Math.Max(size.Width, 1), bounds.Width);
        var h = Math.Min(Math.Max(size.Height, 1), bounds.Height);
        return Move(new PixelRect(x - w / 2, y - h / 2, w, h), 0, 0, bounds);
    }

    /// <summary>The box shifted by (dx, dy), stopping at the image edge (the size never changes).</summary>
    public static PixelRect Move(PixelRect box, int dx, int dy, PixelSize bounds) => box with
    {
        X = Math.Clamp(box.X + dx, 0, Math.Max(0, bounds.Width - box.Width)),
        Y = Math.Clamp(box.Y + dy, 0, Math.Max(0, bounds.Height - box.Height)),
    };

    /// <summary>
    /// Moves one edge by <paramref name="delta"/> pixels (positive is right/down: the left edge growing shrinks the box).
    /// With <paramref name="keepSquare"/> the other axis follows so the box stays square: the right edge moves with a
    /// left/right nudge's width change, and the bottom edge with a top/bottom one's. Returns the box unchanged if the result
    /// would leave the image or get smaller than <see cref="MinSide"/>.
    /// </summary>
    public static PixelRect NudgeEdge(PixelRect box, BoxEdge edge, int delta, PixelSize bounds, bool keepSquare)
    {
        int left = box.X, top = box.Y, right = box.Right, bottom = box.Bottom;
        switch (edge)
        {
            case BoxEdge.Left: left += delta; break;
            case BoxEdge.Top: top += delta; break;
            case BoxEdge.Right: right += delta; break;
            case BoxEdge.Bottom: bottom += delta; break;
        }
        var result = new PixelRect(left, top, right - left, bottom - top);
        if (keepSquare)
        {
            var side = edge is BoxEdge.Left or BoxEdge.Right ? result.Width : result.Height;
            result = edge switch
            {
                // Width changed: height follows, anchored at the top (a left nudge keeps the right edge, a right nudge the left edge).
                BoxEdge.Left or BoxEdge.Right => result with { Height = side },
                // Height changed: width follows, anchored at the left.
                _ => result with { Width = side },
            };
        }
        return IsValid(result, bounds) ? result : box;
    }

    /// <summary>
    /// The box with a typed size, keeping its top-left corner; if that would stick out it is pushed back inside.
    /// With <paramref name="keepSquare"/> the height is set to the width. Returns the box unchanged for a size below
    /// <see cref="MinSide"/> or bigger than the image.
    /// </summary>
    public static PixelRect Resize(PixelRect box, int width, int height, PixelSize bounds, bool keepSquare)
    {
        if (keepSquare)
        {
            height = width;
        }
        if (width < MinSide || height < MinSide || width > bounds.Width || height > bounds.Height)
        {
            return box;
        }
        return Move(box with { Width = width, Height = height }, 0, 0, bounds);
    }

    /// <summary>The box made square by growing or shrinking its shorter-than-longer side to the larger one, if it fits; else unchanged.</summary>
    public static PixelRect MakeSquare(PixelRect box, PixelSize bounds)
    {
        var side = Math.Max(box.Width, box.Height);
        return Resize(box, side, side, bounds, keepSquare: false);
    }

    /// <summary>
    /// A square box for a drag from pixel (<paramref name="startX"/>, <paramref name="startY"/>) toward (<paramref name="endX"/>, <paramref name="endY"/>):
    /// the side is the longer of the two dragged extents (both end pixels included), grown from the start in the drag's direction
    /// and limited to the room left in the image.
    /// </summary>
    public static PixelRect SquareFromDrag(int startX, int startY, int endX, int endY, PixelSize bounds)
    {
        startX = Math.Clamp(startX, 0, bounds.Width - 1);
        startY = Math.Clamp(startY, 0, bounds.Height - 1);
        var right = endX >= startX;
        var down = endY >= startY;
        var side = Math.Max(Math.Abs(endX - startX), Math.Abs(endY - startY)) + 1;
        var roomX = right ? bounds.Width - startX : startX + 1;
        var roomY = down ? bounds.Height - startY : startY + 1;
        side = Math.Max(1, Math.Min(side, Math.Min(roomX, roomY)));
        return new PixelRect(right ? startX : startX - side + 1, down ? startY : startY - side + 1, side, side);
    }

    /// <summary>The nudge distance for an arrow key: 1 pixel, or <see cref="BigStep"/> with Shift.</summary>
    public static int Step(bool shift) => shift ? BigStep : 1;

    private static bool IsValid(PixelRect box, PixelSize bounds) =>
        box.Width >= MinSide && box.Height >= MinSide && box.FitsInside(bounds);
}
