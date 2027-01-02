using System.Numerics;
using MapleOverlay.App.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>The key frames that a part's way is turned into for Windows to play.</summary>
public class CompositionPathTests
{
    private static Vector3 Place(Pose p) => new((float)p.X, (float)p.Y, 0);

    [Fact]
    public void A_steady_part_needs_only_its_ends()
    {
        var keys = CompositionParts.Sample(4, 0, 4, t => new Pose(t * 100, t * 50), 0.1, null);
        var bends = CompositionParts.Bends(keys, Place, 0.25f);
        Assert.Equal(41, keys.Count);
        Assert.Equal([0f, 1f], bends.Select(k => k.At));
    }

    [Fact]
    public void Left_out_moments_are_never_further_off_than_allowed()
    {
        static Pose Way(double t) => new(Math.Sin(t) * 200, t * t * 20);
        var keys = CompositionParts.Sample(5, 0, 5, Way, 0.04, null);
        var bends = CompositionParts.Bends(keys, Place, 0.25f);
        Assert.InRange(bends.Count, 10, keys.Count - 10);
        foreach (var key in keys)
        {
            var after = bends.First(b => b.At >= key.At);
            var before = bends.Last(b => b.At <= key.At);
            var share = after.At > before.At ? (key.At - before.At) / (after.At - before.At) : 0;
            Assert.InRange(Vector3.Distance(Vector3.Lerp(Place(before.Pose), Place(after.Pose), share), Place(key.Pose)), 0, 0.26);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37.5)]
    [InlineData(99.9999)]
    public void What_leaves_the_screen_jumps_back_instead_of_crossing_it(double start)
    {
        const double track = 100, seconds = 8; // twice round
        double Gone(double t) => start + t * 2 * track / seconds;
        var keys = CompositionParts.Sample(seconds, 0, seconds, t => new Pose(Gone(t) % track, 0), 0.25, t => (int)Math.Floor(Gone(t) / track));
        Assert.InRange(keys.Count(k => k.Jump), 1, 2);
        foreach (var (from, to) in CompositionParts.Bends(keys, Place, 0.25f).Zip(CompositionParts.Bends(keys, Place, 0.25f).Skip(1)))
        {
            Assert.True(from.At < to.At);
            if (to.Jump) Assert.InRange(from.Pose.X - to.Pose.X, 99, 100);
            else Assert.InRange(to.Pose.X, from.Pose.X - 0.01, from.Pose.X + 100);
        }
    }
}
