namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>A piece of a bar in a row where several things share one line: over it, the same others are up all the time.</summary>
/// <param name="Lane">Which of the parts the line is divided into there, from the top.</param>
/// <param name="Of">Into how many: one for each thing that is up.</param>
internal readonly record struct BarPiece(string Key, Span Time, int Lane, int Of)
{
    /// <summary>Cuts the bars of some things so that they fit on one line and none hides another.</summary>
    public static IReadOnlyList<BarPiece> OneLine(IReadOnlyList<(string Key, IReadOnlyList<Span> Bars)> things)
    {
        var cuts = things.SelectMany(t => t.Bars).SelectMany(b => new[] { b.From, b.To }).Distinct().Order().ToList();
        var pieces = new List<BarPiece>();
        var open = new Dictionary<string, int>(StringComparer.Ordinal); // where each thing's last piece is
        foreach (var (from, to) in cuts.Zip(cuts.Skip(1)))
        {
            var up = things.Where(t => t.Bars.Any(b => b.From <= from && b.To >= to)).Select(t => t.Key).ToList();
            for (var lane = 0; lane < up.Count; lane++)
            {
                var piece = new BarPiece(up[lane], new Span(from, to), lane, up.Count);
                if (open.TryGetValue(up[lane], out var last) && pieces[last] is var before && before.Time.To == from && (before.Lane, before.Of) == (lane, up.Count))
                {
                    pieces[last] = piece with { Time = new Span(before.Time.From, to) };
                    continue;
                }
                open[up[lane]] = pieces.Count;
                pieces.Add(piece);
            }
        }
        return pieces;
    }
}
