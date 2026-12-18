using System.IO;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Tests.Pipeline;

public class QuickslotLogTests
{
    [Fact]
    public void Writes_a_row_per_cell_with_the_gap_between_frames()
    {
        var text = new StringWriter();
        using var log = new QuickslotLog(text);
        var cell = new QuickslotCellReading("skill-notifier-1", new QuickslotBox(810, 640, 32, 32), 231.5, 150, false)
        {
            Threshold = 180,
            Level = 240,
            Armed = true,
        };

        log.Record(TimeSpan.FromSeconds(10), [cell], covered: false);
        log.Record(TimeSpan.FromSeconds(10.066), [cell with { Brightness = 120, Armed = false, Ready = true, Cooldown = 8, CooldownRead = 7 }], covered: true);

        var lines = text.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            [
                QuickslotLog.Header,
                "10.000,0,skill-notifier-1,810,640,231.5,180,240.0,150.0,1,0,1,0,,,",
                "10.066,66,skill-notifier-1,810,640,120.0,180,240.0,150.0,0,1,0,1,8,7,",
            ],
            lines);
    }
}
