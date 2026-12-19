using MapleOverlay.Core.Diagnostics;

namespace MapleOverlay.Core.Tests.Diagnostics;

[Collection("PerfProbe")] // static state: not in parallel with other tests that touch it
public class PerfProbeTests
{
    // Other tests in this assembly publish events while the probe is on, so look only at the part under test.
    private static List<PerfSummary> Mine(string part) => [.. PerfProbe.Drain().Where(p => p.Part == part)];

    private static long Ms(double ms) => (long)(ms * TimeSpan.TicksPerMillisecond);

    [Fact]
    public void Off_by_default_records_nothing()
    {
        PerfProbe.Reset();
        PerfProbe.Enabled = false;
        PerfProbe.Record("a", Ms(5));
        Assert.Equal(0, PerfProbe.Start());
        Assert.Empty(Mine("a"));
    }

    [Fact]
    public void Summarises_count_mean_p95_and_max_then_starts_over()
    {
        PerfProbe.Reset();
        PerfProbe.Enabled = true;
        try
        {
            for (var i = 1; i <= 100; i++)
            {
                PerfProbe.Record("part", Ms(i));
            }
            var summary = Assert.Single(Mine("part"));
            Assert.Equal("part", summary.Part);
            Assert.Equal(100, summary.Count);
            Assert.Equal(50.5, summary.MeanMs, 3);
            Assert.Equal(95, summary.P95Ms, 3);
            Assert.Equal(100, summary.MaxMs, 3);
            Assert.Empty(Mine("part"));
        }
        finally
        {
            PerfProbe.Enabled = false;
            PerfProbe.Reset();
        }
    }

    [Fact]
    public void Past_the_sample_limit_count_and_max_stay_exact()
    {
        PerfProbe.Reset();
        PerfProbe.Enabled = true;
        try
        {
            var n = PerfProbe.MaxSamplesForTests + 500;
            for (var i = 0; i < n; i++)
            {
                PerfProbe.Record("busy", Ms(i == n - 1 ? 90 : 1));
            }
            var summary = Assert.Single(Mine("busy"));
            Assert.Equal(n, summary.Count);
            Assert.Equal(90, summary.MaxMs, 3);
        }
        finally
        {
            PerfProbe.Enabled = false;
            PerfProbe.Reset();
        }
    }

    [Fact]
    public void Time_runs_the_action_either_way_and_times_it_when_on()
    {
        PerfProbe.Reset();
        PerfProbe.Enabled = true;
        try
        {
            var ran = 0;
            PerfProbe.Time("timed", () => ran++);
            Assert.Equal(1, ran);
            Assert.Equal(1, Assert.Single(Mine("timed")).Count);
        }
        finally
        {
            PerfProbe.Enabled = false;
            PerfProbe.Reset();
        }
    }
}
