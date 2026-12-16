namespace MapleOverlay.Core;

/// <summary>Arrow keys of the game-area step.</summary>
public enum GameAreaKey
{
    Left,
    Right,
    Up,
    Down,
}

/// <summary>
/// The logic of the wizard's game-area step (expanded UI): the player draws a box over the scene and it snaps to one of the
/// game's resolutions. Left and Right move the left edge (Shift = 5 px), Ctrl plus an arrow steps the size (Right or Up bigger, Left or
/// Down smaller), and plain Up and Down do nothing because the top edge is fixed at 0. UI-free so it can be tested.
/// </summary>
public sealed class GameAreaEditor
{
    public const int ShiftStep = 5;

    /// <summary>Shown beside the box so the keys can be found without reading docs.</summary>
    public const string KeyHint =
        "Draw a box over the game. It snaps to the nearest game size. Left / Right move it (Shift = 5 px); "
        + "Ctrl + an arrow changes the size. The top edge stays at the top of the window.";

    public GameAreaEditor(int windowWidth, int windowHeight, GameArea? initial = null)
    {
        WindowWidth = windowWidth;
        WindowHeight = windowHeight;
        Area = initial is { } saved && saved.FitsIn(windowWidth, windowHeight) ? saved : null;
    }

    public int WindowWidth { get; }

    public int WindowHeight { get; }

    /// <summary>The snapped box, or null until one is drawn.</summary>
    public GameArea? Area { get; private set; }

    /// <summary>The snapped size as text, e.g. <c>1280x720</c>, or empty with no box.</summary>
    public string Label => Area is { } a ? $"{a.Width}x{a.Height}" : "";

    /// <summary>
    /// True when the window has extra space around a game size, so the step is worth showing. A window that is already exactly
    /// one of the game sizes needs no box (the whole window is the game); nor does one too small to hold any.
    /// </summary>
    public static bool IsNeeded(int windowWidth, int windowHeight) =>
        !GameArea.IsGameSize(windowWidth, windowHeight)
        && GameArea.Resolutions.Any(r => r.Width <= windowWidth && r.Height <= windowHeight);

    /// <summary>The box was drawn from one corner to the other (any direction); snaps it. Returns false when no size fits.</summary>
    public bool Draw(int x0, int y0, int x1, int y1)
    {
        var snapped = GameArea.Snap(Math.Min(x0, x1), Math.Abs(x1 - x0), Math.Abs(y1 - y0), WindowWidth, WindowHeight);
        if (snapped is null)
        {
            return false;
        }
        Area = snapped;
        return true;
    }

    /// <summary>Handles an arrow key. Returns true when it did something (so the window can mark the key handled).</summary>
    public bool Press(GameAreaKey key, bool ctrl, bool shift)
    {
        if (Area is not { } area)
        {
            return false;
        }
        GameArea next;
        if (ctrl)
        {
            next = area.SteppedBy(key is GameAreaKey.Right or GameAreaKey.Up ? 1 : -1, WindowWidth, WindowHeight);
        }
        else if (key is GameAreaKey.Left or GameAreaKey.Right)
        {
            var distance = shift ? ShiftStep : 1;
            next = area.MovedBy(key == GameAreaKey.Left ? -distance : distance, WindowWidth);
        }
        else
        {
            return false; // the top edge is fixed
        }
        var changed = next != area;
        Area = next;
        return changed;
    }

    /// <summary>
    /// The pixels the two magnifiers centre on: the box's bottom-left and bottom-right corner pixels (inside the box). Between them they
    /// show the left, right and bottom edges against the window's dark extra space; the top edge is always the window's. Null with no box.
    /// </summary>
    public ((int X, int Y) BottomLeft, (int X, int Y) BottomRight)? Corners =>
        Area is { } a ? ((a.Left, a.Height - 1), (a.Left + a.Width - 1, a.Height - 1)) : null;

    /// <summary>Drops the box: the whole window is the game again.</summary>
    public void Clear() => Area = null;
}
