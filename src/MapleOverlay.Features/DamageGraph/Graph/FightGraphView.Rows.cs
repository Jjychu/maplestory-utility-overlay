using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The rows of the graph: where they lie, how they look, and dragging them.</summary>
internal sealed partial class FightGraphView
{
    /// <summary>How far the mouse moves before a press is a drag.</summary>
    private const double DragFrom = 5;

    private const double Edge = 3, GripWidth = 16, LabelGap = 8;

    private GraphRows _rows = new(null, [], []);
    private Dragged? _drag;
    private bool _selectedByRight; // the right button that is down, or was last, dragged a section: it opens no menu

    /// <summary>The room for the "…" after pictures.</summary>
    private const double More = 10;

    private double LabelWidth => Right - LabelGap - 4;

    private enum DragKind
    {
        /// <summary>Pressed, and not moved far enough to tell.</summary>
        Undecided,
        Pan,
        Move,
        Resize,
        ChartWidth,
        ChartHeight,
        Select,
    }

    /// <summary>The player dragged an edge of the chart; true once it is let go.</summary>
    public event Action<bool>? ChartResized;

    /// <summary>The player moved or changed a row.</summary>
    public event Action? RowsChanged;

    /// <summary>A row in this fight, with what of it the fight has and shows.</summary>
    internal sealed record LaidRow(GraphRow Row, Rect Area, IReadOnlyList<string> Items);

    /// <summary>Where all of it lies.</summary>
    /// <param name="Plot">The damage and HP graphs together.</param>
    /// <param name="TimeTop">Where the times are written, right under the skills that follow the chart.</param>
    private sealed record Frame(Rect Plot, IReadOnlyList<LaidRow> Rows, double TimeTop, double Bottom);

    /// <param name="Item">The one thing taken out of the row; null for the whole row.</param>
    private sealed record Dragged(DragKind Kind, Point Start, double From, GraphRow? Row = null, string? Item = null, double Height = 0, bool ByTop = false, bool Selects = false, bool ByRight = false);

    internal IReadOnlyList<LaidRow> LaidRows => _frame.Rows;

    internal Rect ChartArea => _frame.Plot;

    private bool ByRight => _drag is { ByRight: true };

    private bool Dragging => _drag is { Kind: DragKind.Move or DragKind.Resize or DragKind.ChartWidth or DragKind.ChartHeight or DragKind.Select };

    /// <summary>The rows as they are now.</summary>
    internal GraphRows Rows => _rows;

    /// <summary>What is at a point: the row, what of it, and the moment; each null where there is none.</summary>
    internal (LaidRow? Row, string? Key, double? Seconds) Find(Point at)
    {
        var row = RowAt(at);
        double? seconds = at.X >= Left && at.X <= Left + PlotWidth ? SecondsAt(at.X) : null;
        return (row, row is null ? null : row.Items.Count == 1 ? row.Items[0] : seconds is null ? IconAt(row, at) : ItemAt(row, at), seconds);
    }

    /// <summary>What a row is called in this fight; null if nothing of it shows.</summary>
    internal string? NameOf(GraphRow row) => _frame.Rows.FirstOrDefault(r => r.Row == row) is { } laid ? NameOf(laid, _graph!) : null;

    /// <summary>Changes the rows other than with the mouse.</summary>
    internal void Change(Action<GraphRows> change)
    {
        change(_rows);
        Changed();
    }

    /// <summary>Ends a drag and leaves everything where it was. False if there was none.</summary>
    public bool CancelDrag()
    {
        if (!Dragging)
        {
            return false;
        }
        if (_drag is { Kind: DragKind.Resize, Row: { } row } drag)
        {
            row.Height = drag.Height;
        }
        else if (_drag is { Kind: DragKind.ChartWidth or DragKind.ChartHeight } edge)
        {
            SetSize(edge.Kind, edge.Height);
            ChartResized?.Invoke(true);
        }
        EndDrag();
        ReleaseMouseCapture();
        LayAgain();
        return true;
    }

    /// <summary>The mouse was pressed; true if a drag may follow.</summary>
    internal bool Press(Point at)
    {
        _pointed = at;
        if (Selecting && MomentAt(at) is not null)
        {
            _drag = new Dragged(DragKind.Undecided, at, _from, Selects: true);
            return true;
        }
        if (ChartEdgeAt(at) is { } side)
        {
            _drag = new Dragged(side, at, _from, Height: side == DragKind.ChartWidth ? Right : _frame.Plot.Height);
            return true;
        }
        var over = _options.Locked ? null : RowAt(at);
        if (over is not null && Eye(over).Contains(at))
        {
            over.Row.Hidden = !over.Row.Hidden;
            Changed();
            return false;
        }
        if (over is not null && Switch(over).Contains(at) && HasSwitch(over))
        {
            if (over.Row.IsSkills)
            {
                over.Row.Dots = !over.Row.Dots;
            }
            else
            {
                GraphRows.Stack(over.Row, !over.Row.Stacked);
            }
            Changed();
            return false;
        }
        _drag = new Dragged(DragKind.Undecided, at, _from);
        if (over is null)
        {
            return true;
        }
        if (!over.Row.Hidden && EdgeAt(over, at) is { } byTop)
        {
            _drag = _drag with { Kind = DragKind.Resize, Row = over.Row, Height = over.Row.Height, ByTop = byTop };
        }
        else if (at.X < Left)
        {
            _drag = _drag with { Row = over.Row };
        }
        else if (over.Items.Count > 1 && (at.X > over.Area.Right ? IconAt(over, at) : ItemAt(over, at)) is { } item)
        {
            _drag = _drag with { Row = over.Row, Item = item };
        }
        else if (at.X > over.Area.Right)
        {
            _drag = _drag with { Row = over.Row };
        }
        return true;
    }

    /// <summary>The right button was pressed: a drag over the chart picks a section, a click is for the menu. True if a drag may follow.</summary>
    internal bool PressRight(Point at)
    {
        _selectedByRight = false;
        if (_drag is not null || MomentAt(at) is null)
        {
            return false;
        }
        _drag = new Dragged(DragKind.Undecided, at, _from, Selects: true, ByRight: true);
        return true;
    }

    internal void PointerMoved(Point at, bool pressed)
    {
        _pointed = at;
        if (_drag is { } drag && pressed)
        {
            var moved = at - drag.Start;
            if (drag.Kind == DragKind.Undecided && moved.Length >= DragFrom)
            {
                // A row's grip moves it any way; one thing is pulled out of its row upwards or downwards, and sideways is along the fight.
                var pull = drag.Row is not null && (drag.Item is null || Math.Abs(moved.Y) > Math.Abs(moved.X));
                _drag = drag = drag with { Kind = drag.Selects ? DragKind.Select : pull ? DragKind.Move : DragKind.Pan };
                _selectedByRight |= drag is { Kind: DragKind.Select, ByRight: true };
            }
            if (drag.Kind == DragKind.Select)
            {
                Select(drag.Start.X, at.X);
            }
            else if (drag.Kind == DragKind.Pan)
            {
                From = drag.From - (moved.X * _shown / PlotWidth);
                Moved?.Invoke();
            }
            else if (drag.Kind == DragKind.Resize)
            {
                GraphRows.Resize(drag.Row!, drag.Height + (drag.ByTop ? -moved.Y : moved.Y));
                LayAgain();
            }
            else if (drag.Kind is DragKind.ChartWidth or DragKind.ChartHeight)
            {
                SetSize(drag.Kind, drag.Height + (drag.Kind == DragKind.ChartWidth ? -moved.X : moved.Y));
                ChartResized?.Invoke(false);
            }
        }
        var over = Dragging ? null : RowAt(at);
        Highlighted = over is not null && at.X > over.Area.Right && Find(at).Key is { } named && GraphKeys.IsSkill(named) ? GraphKeys.IdOf(named) : null;
        Cursor = _drag switch
        {
            { Kind: DragKind.Select } => Cursors.Cross,
            { Kind: DragKind.Move } => Cursors.SizeAll,
            null when Selecting && MomentAt(at) is not null => Cursors.Cross,
            { Kind: DragKind.Resize or DragKind.ChartHeight } => Cursors.SizeNS,
            { Kind: DragKind.ChartWidth } => Cursors.SizeWE,
            _ when ChartEdgeAt(at) is { } side => side == DragKind.ChartWidth ? Cursors.SizeWE : Cursors.SizeNS,
            _ when over is null || _options.Locked => null,
            _ when Eye(over).Contains(at) || (HasSwitch(over) && Switch(over).Contains(at)) => Cursors.Hand,
            _ when !over.Row.Hidden && EdgeAt(over, at) is not null => Cursors.SizeNS,
            _ when at.X < Left || at.X > Left + PlotWidth => Cursors.SizeAll,
            _ => null,
        };
        DrawPointerSoon();
        var part = (at.X - Left) / PlotWidth;
        Pointed?.Invoke(part is >= 0 and <= 1 && _drag is null or { Kind: DragKind.Undecided or DragKind.Pan } ? part : null);
    }

    internal void Release()
    {
        var drag = _drag;
        _drag = null; // before anything that ends a drag
        if (drag is { Kind: DragKind.Move, Row: { } row } && _pointed is { } at && DropAt(at, drag) is { } drop)
        {
            _rows.Move(row, drag.Item, drop);
            Changed();
        }
        else if (drag?.Kind == DragKind.Select)
        {
            PickSelected();
        }
        else if (drag?.Kind == DragKind.Resize)
        {
            Changed();
        }
        else if (drag?.Kind is DragKind.ChartWidth or DragKind.ChartHeight)
        {
            ChartResized?.Invoke(true);
        }
        else
        {
            DrawPointer();
            if (drag is { Kind: DragKind.Undecided, Selects: false, Row: null } && MomentAt(drag.Start) is { } moment)
            {
                Clicked?.Invoke(moment);
            }
        }
    }

    /// <summary>The chart's right or lower edge, just outside it, where it is dragged to make the chart wider or higher.</summary>
    private DragKind? ChartEdgeAt(Point at)
    {
        const double Reach = 6;
        var plot = _frame.Plot;
        if (_options.Locked || _graph is null)
        {
            return null;
        }
        return at.X >= plot.Right && at.X < plot.Right + Reach && at.Y >= plot.Top && at.Y < plot.Bottom ? DragKind.ChartWidth
            : at.Y >= plot.Bottom && at.Y < plot.Bottom + Reach && at.X >= plot.Left && at.X < plot.Right ? DragKind.ChartHeight : null;
    }

    private void SetSize(DragKind edge, double size)
    {
        if (edge == DragKind.ChartWidth)
        {
            _options.NamesWidth = size;
            _options.NamesWidth = Right; // within its limits
        }
        else
        {
            // As high as there is room for stays so in a larger window.
            _options.ChartHeight = size >= RoomForChart() ? 0 : Math.Max(MinPlot, size);
        }
        LayAgain();
    }

    /// <summary>Puts one edge of the chart back where it was at first, or both.</summary>
    internal void ResetSize() => (_options.NamesWidth, _options.ChartHeight) = (RightAtFirst, 0);

    private void ResetSize(DragKind edge)
    {
        SetSize(edge, edge == DragKind.ChartWidth ? RightAtFirst : double.MaxValue);
        ChartResized?.Invoke(true);
    }

    private double RoomForChart()
    {
        var kept = _options.ChartHeight;
        _options.ChartHeight = 0;
        var room = Lay().Plot.Height;
        _options.ChartHeight = kept;
        return room;
    }

    private void EndDrag()
    {
        if (_drag is not null)
        {
            _drag = null;
            if (_selecting is not null)
            {
                _selecting = null;
                DrawMarks();
            }
            DrawPointer();
        }
    }

    private void Changed()
    {
        _options.FindSharedLines(_rows.All);
        LayAgain();
        RowsChanged?.Invoke();
    }

    /// <summary>Works out the places again and draws.</summary>
    private void LayAgain()
    {
        _frame = Lay();
        InvalidateVisual();
    }

    private Frame Lay()
    {
        if (_graph is not { } graph)
        {
            return _frame;
        }
        var there = graph.SkillIds.Select(GraphKeys.Skill).Concat(graph.Bars.Select(b => GraphKeys.Buff(b.Id))).Where(k => graph.Shows(_options, GraphKeys.InRow(k))).ToHashSet(StringComparer.Ordinal);
        var rows = _rows.All.Select(r => (Row: r, Items: r.Items.Where(there.Contains).ToList())).Where(r => r.Items.Count > 0).ToList();
        var above = rows.Where(r => r.Row.Place == RowPlace.Above).ToList();
        var below = rows.Where(r => r.Row.Place == RowPlace.Below).ToList();

        // The chart keeps a height of its own: in a low window the rows get lower instead.
        static double Height(GraphRow r) => r.Hidden ? GraphRows.MinHeight : r.Height;
        var wanted = above.Concat(below).Sum(r => Height(r.Row));
        var room = ActualHeight - Top - (2 * RowSpace) - TimeHeight - MinPlot;
        var part = wanted > room ? Math.Max(0.3, room / wanted) : 1;

        var laid = new List<LaidRow>();
        var y = Top;
        void Put(GraphRow row, List<string> items)
        {
            laid.Add(new LaidRow(row, new Rect(Left, y, PlotWidth, Height(row) * part), items));
            y += Height(row) * part;
        }
        above.ForEach(r => Put(r.Row, r.Items));
        y += above.Count > 0 ? RowSpace : 0;
        var height = Math.Max(MinPlot, ActualHeight - y - RowSpace - TimeHeight - (below.Sum(r => Height(r.Row)) * part) - RowSpace);
        if (_options.ChartHeight > 0)
        {
            height = Math.Clamp(_options.ChartHeight, MinPlot, height);
        }
        var plot = new Rect(Left, y, PlotWidth, height);
        foreach (var (row, items) in rows.Where(r => r.Row.Place == RowPlace.Over))
        {
            var top = Math.Min(plot.Top + (row.At * plot.Height), plot.Bottom - Height(row));
            laid.Add(new LaidRow(row, new Rect(Left, top, PlotWidth, Height(row)), items));
        }
        // The times belong to the chart: what is under them is in the player's order.
        y = plot.Bottom + TimeHeight + RowSpace;
        below.ForEach(r => Put(r.Row, r.Items));
        return new Frame(plot, laid, plot.Bottom, y);
    }

    // Those over the chart come first: they lie on top.
    private LaidRow? RowAt(Point at) => _frame.Rows.OrderBy(r => r.Row.Place != RowPlace.Over).FirstOrDefault(r => at.Y >= r.Area.Top && at.Y < r.Area.Bottom);

    /// <summary>The edge that is dragged to make a row higher: true for the top one, which only rows under the chart have.</summary>
    private static bool? EdgeAt(LaidRow row, Point at) =>
        row.Area.Bottom - at.Y <= Edge ? false : row.Row.Place == RowPlace.Below && at.Y - row.Area.Top < Edge ? true : null;

    /// <summary>Skills change between lines and dots, buffs that share a row between one line and one under the other.</summary>
    private static bool HasSwitch(LaidRow row) => !row.Row.Hidden && (row.Row.IsSkills || row.Items.Count > 1);

    /// <summary>The eye right of the grip, which hides the row and shows it again.</summary>
    private static Rect Eye(LaidRow row) => new(GripWidth, row.Area.Top + ((row.Area.Height - 12) / 2), 18, 12);

    private static void DrawEye(DrawingContext dc, LaidRow row, Brush brush)
    {
        var box = Eye(row);
        var (middle, pen) = (new Point(box.X + (box.Width / 2), box.Y + (box.Height / 2)), new Pen(brush, 1.3));
        dc.DrawEllipse(null, pen, middle, 7, 4.2);
        dc.DrawEllipse(brush, null, middle, 2, 2);
        if (row.Row.Hidden)
        {
            dc.DrawLine(pen, new Point(middle.X - 6, middle.Y + 5.5), new Point(middle.X + 6, middle.Y - 5.5));
        }
    }

    /// <summary>The button that does it.</summary>
    private static Rect Switch(LaidRow row) => new(GripWidth + 20, row.Area.Top + ((row.Area.Height - 16) / 2), 44, 16);

    /// <summary>What of a row is under the mouse.</summary>
    private string? ItemAt(LaidRow row, Point at)
    {
        if (row.Row.Hidden)
        {
            return null;
        }
        if (row.Row.IsSkills)
        {
            var uses = _graph!.Uses.Where(u => _graph.IsShown(u.Seconds) && row.Items.Contains(GraphKeys.Skill(u.Id))).Select(u => (u.Id, Away: Math.Abs(XOf(u.Seconds) - at.X))).ToList();
            var reach = row.Row.Dots ? 8 : 4;
            return uses.Count > 0 && uses.MinBy(u => u.Away) is var near && near.Away <= reach ? GraphKeys.Skill(near.Id) : null;
        }
        if (OnOneLine(row))
        {
            return Pieces(row).Where(p => at.X >= p.Place.Left - 3 && at.X <= p.Place.Right + 3)
                .OrderBy(p => Math.Abs(at.Y - p.Place.Top - (p.Place.Height / 2))).Select(p => p.Piece.Key).FirstOrDefault();
        }
        var item = row.Items[Math.Clamp((int)((at.Y - row.Area.Top) / row.Area.Height * row.Items.Count), 0, row.Items.Count - 1)];
        return _graph!.Bars.First(b => GraphKeys.Buff(b.Id) == item).Bars.Any(b => Visible(b) is { } x && x.From - 3 <= at.X && x.To + 3 >= at.X) ? item : null;
    }

    private static bool OnOneLine(LaidRow row) => !row.Row.IsSkills && row.Items.Count > 1 && !row.Row.Stacked;

    /// <summary>The bars of a row on one line. Where several are up at once, each has its part of the line's height.</summary>
    private IEnumerable<(BarPiece Piece, Rect Place)> Pieces(LaidRow row)
    {
        var thick = Math.Max(6, Math.Round(row.Area.Height * 0.78));
        var top = Math.Round(row.Area.Top + ((row.Area.Height - thick) / 2));
        foreach (var piece in BarPiece.OneLine([.. row.Items.Select(i => (i, _graph!.Bars.First(b => GraphKeys.Buff(b.Id) == i).Bars))]))
        {
            if (Visible(piece.Time) is { } x)
            {
                var part = thick / piece.Of;
                var (left, right) = (Math.Round(x.From), Math.Round(x.To)); // whole pixels: no seams between pieces
                yield return (piece, new Rect(left, top + (piece.Lane * part), Math.Max(1, right - left), Math.Max(1, part - (piece.Lane < piece.Of - 1 ? 1 : 0))));
            }
        }
    }

    /// <summary>
    /// The bars of a row on one line: whole where one thing is up, divided where several are. Each bar starts with its
    /// picture and name, as much of them as there is room for.
    /// </summary>
    private void OneLine(DrawingContext dc, FightGraph graph, LaidRow row, GraphColors colors)
    {
        var pieces = Pieces(row).ToList();
        foreach (var (piece, place) in pieces)
        {
            dc.DrawRectangle(colors.Drawn(piece.Key, GraphKeys.Bar(piece.Key)), null, place);
        }
        foreach (var bars in pieces.GroupBy(p => p.Piece.Key))
        {
            double? end = null; // of the bar that has its name already
            var last = double.NaN;
            foreach (var (piece, place) in bars)
            {
                if (piece.Time.From != last)
                {
                    end = null;
                    dc.DrawRectangle(Ink, null, new Rect(place.Left, place.Top, 1, place.Height)); // where it starts
                }
                last = piece.Time.To;
                var size = Math.Min(14, place.Height);
                if (end is not null || size < 9 || place.Width < size + 3)
                {
                    continue;
                }
                end = place.Right;
                var x = place.Left + 2;
                if (_looks.Picture(GraphKeys.IdOf(piece.Key), graph.Fight) is { } picture)
                {
                    SkillPicture.Draw(dc, new Rect(x, place.Top + ((place.Height - size) / 2), size, size), picture);
                    x += size + 3;
                }
                if (place.Right - x >= MinText && place.Height >= 12)
                {
                    var name = Text(_looks.Name(GraphKeys.IdOf(piece.Key), graph.Fight), 10, Brushes.Black);
                    Trim(name, place.Right - x - 2);
                    dc.DrawText(name, new Point(x, place.Top + ((place.Height - name.Height) / 2)));
                }
            }
        }
    }

    /// <summary>Where what is dragged would go if let go now; null if it stays.</summary>
    private RowDrop? DropAt(Point at, Dragged drag)
    {
        if (at.Y < 0 || at.Y > ActualHeight || drag.Row is not { } row)
        {
            return null;
        }
        const double Rim = 20, Free = 8; // the chart's own edges are for right above and right under it, also where a row lies there
        var plot = _frame.Plot;
        var whole = drag.Item is null || row.Items.Count == 1;
        foreach (var other in _frame.Rows.Where(r => !(r.Row.Place == RowPlace.Over && (at.Y > plot.Bottom - Free || at.Y < plot.Top + Free)) && at.Y >= r.Area.Top && at.Y < r.Area.Bottom).OrderBy(r => r.Row.Place != RowPlace.Over))
        {
            var (over, quarter) = (other.Row.Place == RowPlace.Over, other.Area.Height / 4);
            var middle = over || (at.Y >= other.Area.Top + quarter && at.Y < other.Area.Bottom - quarter);
            if (other.Row == row && middle && !(whole && over))
            {
                return null;
            }
            if (other.Row != row && middle && other.Row.IsSkills == row.IsSkills)
            {
                return new RowDrop(other.Row.Place, Into: other.Row);
            }
        }
        if (at.Y > plot.Top + Rim && at.Y < plot.Bottom - Free)
        {
            var height = whole ? row.Height : GraphRows.DefaultHeight;
            return new RowDrop(RowPlace.Over, At: Math.Clamp((at.Y - (height / 2) - plot.Top) / plot.Height, 0, 1 - (height / plot.Height)));
        }
        var place = at.Y <= plot.Top + Rim ? RowPlace.Above : RowPlace.Below;
        return new RowDrop(place, _frame.Rows.FirstOrDefault(r => r.Row.Place == place && r.Area.Top + (r.Area.Height / 2) > at.Y)?.Row);
    }

    /// <summary>A veil under each row that lies over the chart, so that it can be read there.</summary>
    private void BacksOfRowsOver(DrawingContext dc)
    {
        dc.PushOpacity(_options.Opacity(GraphKeys.RowVeil));
        foreach (var row in _frame.Rows.Where(r => r.Row.Place == RowPlace.Over && !r.Row.Hidden))
        {
            dc.DrawRectangle(Resource("Theme.Card", Brushes.Black), null, row.Area);
        }
        dc.Pop();
    }

    /// <summary>
    /// Where the pictures of what is in a row are, right of the chart; the first ones if there isn't room for all.
    /// </summary>
    private List<(string Key, Rect Place, ImageSource Picture)> Icons(LaidRow row)
    {
        const double Gap = 2;
        var pictures = row.Items.Select(i => (Key: i, Picture: _looks.Picture(GraphKeys.IdOf(i), _graph!.Fight))).Where(p => p.Picture is not null).ToList();
        if (pictures.Count == 0)
        {
            return [];
        }
        var size = Math.Min(Math.Min(16, row.Area.Height), ((LabelWidth + Gap) / pictures.Count) - Gap);
        if (size < 9)
        {
            // The first of them; "…" stands for the rest.
            size = Math.Min(12, row.Area.Height);
            pictures = [.. pictures.Take(Math.Max(1, (int)((LabelWidth - More) / (size + Gap))))];
        }
        var y = row.Area.Top + ((row.Area.Height - size) / 2);
        return [.. pictures.Select((p, i) => (p.Key, new Rect(row.Area.Right + LabelGap + (i * (size + Gap)), y, size, size), p.Picture!))];
    }

    private string? IconAt(LaidRow row, Point at) => Icons(row).Where(i => at.X >= i.Place.Left - 1 && at.X <= i.Place.Right + 1).Select(i => i.Key).FirstOrDefault();

    /// <summary>The pictures and the name of a row, right of the chart wherever the row lies. A name that is too long ends in "…".</summary>
    private void Label(DrawingContext dc, LaidRow row, FightGraph graph, Brush ink)
    {
        const double MinName = 34;
        var icons = Icons(row);
        foreach (var (_, place, picture) in icons)
        {
            SkillPicture.Draw(dc, place, picture);
        }
        var x = icons.Count > 0 ? icons[^1].Place.Right + 5 : row.Area.Right + LabelGap;
        var room = row.Area.Right + LabelGap + LabelWidth - x;
        var more = icons.Count > 0 && icons.Count < row.Items.Count(i => _looks.Picture(GraphKeys.IdOf(i), graph.Fight) is not null);
        if (room >= (more ? 6 : icons.Count > 0 ? MinName : 1))
        {
            var name = Text(more ? "…" : NameOf(row, graph), Math.Clamp(row.Area.Height, 7, 11), ink);
            Trim(name, room);
            dc.DrawText(name, new Point(x, row.Area.Top + ((row.Area.Height - name.Height) / 2)));
        }
    }

    private void Row(DrawingContext dc, FightGraph graph, LaidRow row, GraphColors colors, Pen grid, Brush ink)
    {
        var area = row.Area;
        if (row.Row.Hidden)
        {
            dc.PushOpacity(0.5);
            Label(dc, row, graph, ink);
            dc.Pop();
            DrawEye(dc, row, ink);
            return;
        }
        Label(dc, row, graph, ink);

        dc.PushClip(new RectangleGeometry(area));
        if (row.Row.IsSkills)
        {
            var line = Math.Round(row.Row.Dots ? area.Top + (area.Height / 2) : area.Bottom - 1) + 0.5;
            if (_options.RowLines)
            {
                dc.DrawLine(grid, new Point(area.Left, line), new Point(area.Right, line));
            }
            foreach (var key in row.Items)
            {
                Uses(dc, graph, GraphKeys.IdOf(key)!, row, colors);
            }
        }
        else if (OnOneLine(row))
        {
            if (_options.RowLines)
            {
                var middle = Math.Round(area.Top + (area.Height / 2)) + 0.5;
                dc.DrawLine(grid, new Point(area.Left, middle), new Point(area.Right, middle));
            }
            OneLine(dc, graph, row, colors);
        }
        else
        {
            var lane = area.Height / row.Items.Count;
            for (var i = 0; i < row.Items.Count; i++)
            {
                var middle = Math.Round(area.Top + ((i + 0.5) * lane));
                var thick = Math.Clamp(Math.Round(lane * 0.4), 3, 30);
                if (_options.RowLines)
                {
                    dc.DrawLine(grid, new Point(area.Left, middle + 0.5), new Point(area.Right, middle + 0.5));
                }
                foreach (var bar in graph.Bars.First(b => GraphKeys.Buff(b.Id) == row.Items[i]).Bars)
                {
                    if (Visible(bar) is { } shown)
                    {
                        dc.DrawRoundedRectangle(colors.Drawn(row.Items[i], GraphKeys.Bar(row.Items[i])), null, new Rect(shown.From, middle + 0.5 - (thick / 2), Math.Max(2, shown.Seconds), thick), 2, 2);
                    }
                }
            }
        }
        dc.Pop();
    }

    private void Uses(DrawingContext dc, FightGraph graph, string id, LaidRow row, GraphColors colors)
    {
        var (area, stands) = (row.Area, _highlighted == id);
        var brush = _highlighted is null ? colors.Drawn(GraphKeys.Skill(id)) : colors.Brush(GraphKeys.Skill(id), stands ? 1 : 0.2);
        var times = graph.Uses.Where(u => u.Id == id && graph.IsShown(u.Seconds)).Select(u => u.Seconds);
        if (!row.Row.Dots)
        {
            var width = stands ? 3 : 2;
            foreach (var x in times.Select(XOf))
            {
                dc.DrawRectangle(brush, null, new Rect(x - (width / 2d), area.Top, width, Math.Max(1, area.Height - 1)));
            }
            return;
        }
        // Dots that would touch or nearly touch become one; zooming in takes them apart again.
        var within = 3 * UseGroup.Single(area.Height) / PlotWidth * _shown;
        foreach (var group in UseGroup.Find(times, within))
        {
            var center = new Point(XOf(group.Seconds), area.Top + (area.Height / 2));
            var radius = group.Radius(area.Height);
            dc.DrawEllipse(brush, null, center, radius, radius);
            if (group.Count > 1 && radius >= 5)
            {
                var count = Text(group.Count.ToString(CultureInfo.InvariantCulture), Math.Min(13, radius * 1.45), Brushes.Black, FontWeights.Bold);
                dc.DrawText(count, new Point(center.X - (count.Width / 2), center.Y - (count.Height / 2)));
            }
        }
    }

    private string NameOf(LaidRow row, FightGraph graph) =>
        row.Row.IsSkills && row.Items.Count > 1 && row.Items.Count == graph.SkillIds.Count(id => graph.Shows(_options, GraphKeys.Skill(id)))
            ? "Skills" : string.Join(", ", row.Items.Select(i => _looks.Name(GraphKeys.IdOf(i), graph.Fight)));

    /// <summary>What can be done with the row pointed at, or where what is dragged would go. True while dragging: nothing is read then.</summary>
    private bool DrawHandles(DrawingContext dc, FightGraph graph, Point at)
    {
        var accent = Resource("Theme.Accent", Brushes.Orange);
        if (_drag is { Kind: DragKind.Move, Row: { } row } drag)
        {
            var drop = DropAt(at, drag);
            var pen = new Pen(accent, 2);
            var what = drag.Item is { } item ? _looks.Name(GraphKeys.IdOf(item), graph.Fight)
                : _frame.Rows.FirstOrDefault(r => r.Row == row) is { } moved ? NameOf(moved, graph) : "";
            if (drop?.Into is { } into && _frame.Rows.FirstOrDefault(r => r.Row == into) is { } target)
            {
                dc.DrawRectangle(null, pen, Rect.Inflate(target.Area, 1, 1));
                what += ": combine with " + NameOf(target, graph);
            }
            else if (drop is { Place: RowPlace.Over })
            {
                var height = drag.Item is null || row.Items.Count == 1 ? row.Height : GraphRows.DefaultHeight;
                dc.DrawRectangle(null, pen, new Rect(Left, _frame.Plot.Top + (drop.At * _frame.Plot.Height), PlotWidth, height));
                what += ": over the chart";
            }
            else if (drop is not null)
            {
                var y = _frame.Rows.FirstOrDefault(r => r.Row == drop.Before)?.Area.Top
                    ?? _frame.Rows.Where(r => r.Row.Place == drop.Place).Select(r => r.Area.Bottom).DefaultIfEmpty(drop.Place == RowPlace.Above ? _frame.Plot.Top : _frame.Plot.Bottom).Max();
                dc.DrawLine(pen, new Point(Left - GripWidth, y), new Point(ActualWidth, y));
                what += ": a row here";
            }
            var text = Text(what, 12, Ink, FontWeights.SemiBold);
            var x = Math.Clamp(at.X + 14, 2, Math.Max(2, ActualWidth - text.Width - 16));
            var box = new Rect(x, Math.Clamp(at.Y + 12, 0, Math.Max(0, ActualHeight - text.Height - 8)), text.Width + 14, text.Height + 8);
            dc.DrawRoundedRectangle(Resource("Theme.Panel", Brushes.Black), new Pen(accent, 1), box, 5, 5);
            dc.DrawText(text, new Point(box.X + 7, box.Y + 4));
            return true;
        }
        if (EdgeHandles(dc, at, accent))
        {
            return true;
        }
        var over = _drag is { Kind: DragKind.Resize, Row: { } sized } ? _frame.Rows.FirstOrDefault(r => r.Row == sized) : RowAt(at);
        if (over is null)
        {
            return Dragging;
        }
        if (at.X > over.Area.Right && !Dragging)
        {
            FullName(dc, graph, over, at);
        }
        if (_options.Locked)
        {
            return false;
        }
        var muted = Resource("Theme.Muted", Brushes.Gray);
        dc.DrawRectangle(null, new Pen(Resource("Theme.Control", Brushes.Gray), 1), over.Area);
        dc.DrawRectangle(Resource("Theme.Bg", Brushes.Black), null, new Rect(0, over.Area.Top + ((over.Area.Height - 16) / 2), Left - 2, 16)); // over the scales
        for (var i = 0; i < 6; i++)
        {
            dc.DrawEllipse(muted, null, new Point(6 + ((i % 2) * 5), over.Area.Top + (over.Area.Height / 2) + (((i / 2) - 1) * 4)), 1.4, 1.4);
        }
        DrawEye(dc, over, muted);
        if (!over.Row.Hidden)
        {
            dc.DrawRectangle(accent, null, new Rect(Left + (PlotWidth / 2) - 14, over.Area.Bottom - 1, 28, 2));
        }
        if (HasSwitch(over) && !Dragging)
        {
            var button = Switch(over);
            var text = Text(over.Row.IsSkills ? over.Row.Dots ? "Lines" : "Dots" : over.Row.Stacked ? "1 line" : "Stack", 11, Ink);
            dc.DrawRoundedRectangle(Resource("Theme.Control", Brushes.DimGray), null, button, 4, 4);
            dc.DrawText(text, new Point(button.X + ((button.Width - text.Width) / 2), button.Y + ((button.Height - text.Height) / 2)));
        }
        return Dragging;
    }

    /// <summary>A handle in the middle of the chart's right and lower edge. True if one is pointed at or dragged.</summary>
    private bool EdgeHandles(DrawingContext dc, Point at, Brush accent)
    {
        var plot = _frame.Plot;
        var edge = _drag is { Kind: DragKind.ChartWidth or DragKind.ChartHeight } drag ? drag.Kind : Dragging ? null : ChartEdgeAt(at);
        if (_options.Locked || (edge is null && (_drag is not null || !plot.Contains(at))))
        {
            return false;
        }
        var muted = Resource("Theme.Muted", Brushes.Gray);
        dc.DrawRoundedRectangle(edge == DragKind.ChartWidth ? accent : muted, null, new Rect(plot.Right + 1, plot.Top + (plot.Height / 2) - 16, 4, 32), 2, 2);
        dc.DrawRoundedRectangle(edge == DragKind.ChartHeight ? accent : muted, null, new Rect(plot.Left + (plot.Width / 2) - 16, plot.Bottom + 1, 32, 4), 2, 2);
        if (edge is { } one)
        {
            var pen = new Pen(accent, 1);
            var (from, to) = one == DragKind.ChartWidth ? (plot.TopRight, plot.BottomRight) : (plot.BottomLeft, plot.BottomRight);
            dc.DrawLine(pen, from, to);
        }
        return edge is not null;
    }

    /// <summary>The whole name of what is pointed at beside the chart, where there may be no room for it.</summary>
    private void FullName(DrawingContext dc, FightGraph graph, LaidRow row, Point at)
    {
        var name = Find(at).Key is not { } key ? string.Join(", ", row.Items.Select(i => _looks.Name(GraphKeys.IdOf(i), graph.Fight)))
            : _looks.Name(GraphKeys.IdOf(key), graph.Fight) + (GraphKeys.IsSkill(key) ? $"  ×{graph.Uses.Count(u => u.Id == GraphKeys.IdOf(key))}" : "");
        var text = Text(name, 12, Ink);
        text.MaxTextWidth = 320;
        var size = new Size(text.Width + 14, text.Height + 8);
        var above = row.Area.Top - size.Height - 4;
        var box = new Rect(new Point(Math.Max(2, ActualWidth - size.Width - 2), above >= 0 ? above : row.Area.Bottom + 4), size);
        dc.DrawRoundedRectangle(Resource("Theme.Panel", Brushes.Black), new Pen(Resource("Theme.Control", Brushes.Gray), 1), box, 5, 5);
        dc.DrawText(text, new Point(box.X + 7, box.Y + 4));
    }
}
