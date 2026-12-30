using System.Text.Json;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.Tests.DamageGraph.Graph;

public class GraphRowsTests
{
    private static readonly string[] Skills = ["skill:a", "skill:b"], Bars = ["bind", "buff:x"];

    private static GraphRows New(IEnumerable<GraphRow>? saved = null) => new(saved, Skills, Bars);

    private static string[] Text(GraphRows rows) => [.. rows.All.Select(r => $"{r.Place} {string.Join("+", r.Items)}")];

    [Fact]
    public void At_first_all_skills_share_a_row_and_each_bar_has_its_own() =>
        Assert.Equal(["Below skill:a+skill:b", "Below bind", "Below buff:x"], Text(New()));

    [Fact]
    public void What_has_no_place_yet_joins_the_first_skill_row_or_gets_a_row_at_the_end()
    {
        var saved = new GraphRow[] { new() { Items = ["buff:x"], Place = RowPlace.Above }, new() { Items = ["skill:gone"], Place = RowPlace.Over, At = 0.5 }, new() { Items = ["skill:b"] } };

        Assert.Equal(["Above buff:x", "Over skill:gone+skill:a", "Below skill:b", "Below bind"], Text(New(saved)));
        Assert.Equal(["skill:gone"], saved[1].Items); // the saved ones are left alone
    }

    [Fact]
    public void A_file_edited_by_hand_gives_rows_that_can_be_shown()
    {
        var rows = New([null!, new() { Items = null! }, new() { Items = ["skill:a", "bind", "skill:a"], Height = double.NaN, At = 7 }, new() { Items = ["skill:a"], Height = 1e9 }]);

        Assert.Equal(["Below skill:a+skill:b", "Below bind", "Below buff:x"], Text(rows));
        Assert.Equal((GraphRows.MinHeight, 1), (rows.All[0].Height, rows.All[0].At));
    }

    [Fact]
    public void A_row_moves_above_over_or_in_front_of_another()
    {
        var rows = New();
        var (skills, bind, buff) = (rows.All[0], rows.All[1], rows.All[2]);

        rows.Move(buff, null, new RowDrop(RowPlace.Below, Before: skills));
        Assert.Equal(["Below buff:x", "Below skill:a+skill:b", "Below bind"], Text(rows));
        rows.Move(skills, null, new RowDrop(RowPlace.Over, At: 0.4));
        rows.Move(bind, null, new RowDrop(RowPlace.Above, Before: bind));
        Assert.Equal(["Below buff:x", "Above bind", "Over skill:a+skill:b"], Text(rows));
        Assert.Equal(0.4, skills.At);
    }

    [Fact]
    public void One_skill_gets_a_row_of_its_own_and_goes_back()
    {
        var rows = New();
        var skills = rows.All[0];
        skills.Dots = true;

        rows.Move(skills, "skill:a", new RowDrop(RowPlace.Above));
        Assert.Equal(["Below skill:b", "Below bind", "Below buff:x", "Above skill:a"], Text(rows));
        Assert.True(rows.All[3].Dots);

        rows.Move(rows.All[3], "skill:a", new RowDrop(RowPlace.Below, Into: skills));
        Assert.Equal(["Below skill:b+skill:a", "Below bind", "Below buff:x"], Text(rows));
    }

    [Fact]
    public void Bars_combine_with_each_other_but_not_with_skills()
    {
        var rows = New();
        var (skills, bind, buff) = (rows.All[0], rows.All[1], rows.All[2]);

        rows.Move(bind, null, new RowDrop(RowPlace.Below, Into: skills));
        rows.Move(bind, null, new RowDrop(RowPlace.Below, Into: bind));
        Assert.Equal(3, rows.All.Count);
        rows.Move(bind, null, new RowDrop(RowPlace.Below, Into: buff));
        Assert.Equal(["Below skill:a+skill:b", "Below buff:x+bind"], Text(rows));
    }

    [Fact]
    public void On_one_line_bars_are_whole_alone_and_divided_where_they_overlap()
    {
        var pieces = BarPiece.OneLine(
        [
            ("a", [new Span(0, 10), new Span(30, 40)]),
            ("b", [new Span(5, 20)]),
            ("c", [new Span(20, 25), new Span(30, 40)]),
        ]);

        Assert.Equal(
            [
                new("a", new Span(0, 5), 0, 1), new("a", new Span(5, 10), 0, 2), new("b", new Span(5, 10), 1, 2), new("b", new Span(10, 20), 0, 1),
                new("c", new Span(20, 25), 0, 1), new("a", new Span(30, 40), 0, 2), new("c", new Span(30, 40), 1, 2),
            ],
            pieces);
        Assert.Empty(BarPiece.OneLine([]));
    }

    [Fact]
    public void Stacked_bars_get_the_height_they_need_and_stay_stacked()
    {
        var rows = New();
        var (bind, buff) = (rows.All[1], rows.All[2]);
        buff.Height = GraphRows.MinHeight;
        rows.Move(bind, null, new RowDrop(RowPlace.Below, Into: buff));
        Assert.Equal((false, GraphRows.MinHeight), (buff.Stacked, buff.Height));

        GraphRows.Stack(buff, true);

        Assert.Equal((true, 18), (buff.Stacked, buff.Height));
        Assert.True(New(rows.All).All[1].Stacked);
    }

    [Fact]
    public void A_shared_row_splits_into_rows_where_it_was()
    {
        var rows = New();
        rows.All[0].Dots = true;

        rows.Split(rows.All[0]);
        rows.Split(rows.All[0]); // one thing: nothing to split

        Assert.Equal(["Below skill:a", "Below skill:b", "Below bind", "Below buff:x"], Text(rows));
        Assert.True(rows.All[1].Dots);

        rows = New([new() { Items = ["skill:a", "skill:b"], Place = RowPlace.Over, At = 0.5 }]);
        rows.Split(rows.All[0]);
        Assert.Equal([0.5, 0.55], rows.All.Take(2).Select(r => r.At));
    }

    [Fact]
    public void Rows_are_kept_in_the_settings_file()
    {
        var options = new GraphOptions { Rows = { ["character-2"] = [new() { Items = ["skill:a"], Place = RowPlace.Over, At = 0.25, Height = 40, Dots = true }] } };

        var json = JsonSerializer.Serialize(options);
        var row = Assert.Single(JsonSerializer.Deserialize<GraphOptions>(json)!.Rows["character-2"]);

        Assert.Contains("\"Over\"", json);
        Assert.Equal((RowPlace.Over, 0.25, 40, true), (row.Place, row.At, row.Height, row.Dots));
        Assert.Equal(["skill:a"], row.Items);
    }

    [Fact]
    public void Uses_close_together_are_one_dot_that_grows_to_twice_the_size()
    {
        Assert.Equal([new UseGroup(1.5, 3), new UseGroup(4, 1)], UseGroup.Find([1, 1.5, 2, 4], 1.5));
        Assert.Equal(2 * new UseGroup(0, 1).Radius(40), new UseGroup(0, 9).Radius(40), 6);
        Assert.All(new double[] { 5, 12, 18, 80 }, h => Assert.True(new UseGroup(0, 9).Radius(h) <= Math.Max(3, h / 2)));
    }
}
