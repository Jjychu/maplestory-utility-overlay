using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MapleOverlay.Features.BossBind;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.Fatal;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The times of a feature page are one timeline with a small tag for each time, not a row of tag buttons.</summary>
[Collection(AppThemeCollection.Name)]
public sealed class TimelineTests
{
    private static IEnumerable<string> TagTexts(DependencyObject root)
    {
        var found = new List<string>();
        void Walk(DependencyObject node)
        {
            if (node is Border { Child: TextBlock { Text: var text }, Tag: int })
            {
                found.Add(text);
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                Walk(VisualTreeHelper.GetChild(node, i));
            }
        }
        Walk(root);
        return found;
    }

    private static TimelineEditor FindTimeline(DependencyObject root)
    {
        if (root is TimelineEditor found)
        {
            return found;
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (FindTimeline(VisualTreeHelper.GetChild(root, i)) is { } inner)
            {
                return inner;
            }
        }
        return null!;
    }

    private static T Shown<T>(T view) where T : FrameworkElement
    {
        view.Measure(new Size(700, 600));
        view.Arrange(new Rect(0, 0, 700, 600));
        view.UpdateLayout();
        return view;
    }

    [Fact]
    public void Boss_Bind_shows_its_warnings_and_the_end_as_tags_on_one_line() => StaThread.Run(() =>
    {
        var settings = new BossBindSettings();
        settings.AddWarning(10);
        var view = Shown(new BossBindSettingsView(null, settings, () => { }) { DataContext = settings });

        Assert.Equal(["10s", "3s", "End"], TagTexts(view));
    });

    [Fact]
    public void Dragging_a_Boss_Bind_tag_changes_the_time_and_the_end_cannot_be_moved() => StaThread.Run(() =>
    {
        var settings = new BossBindSettings();
        var view = Shown(new BossBindSettingsView(null, settings, () => { }) { DataContext = settings });
        var timeline = FindTimeline(view);

        Assert.True(timeline.Move(3, 8));
        Assert.Equal([8], settings.WarnSeconds);
        Assert.False(timeline.Move(8, 0)); // 0 is the end, already taken
        Assert.True(timeline.IsFixed(0));
        Assert.Equal(1, timeline.DragMin);
    });

    [Fact]
    public void The_Fatal_tracker_shows_its_play_times_as_tags() => StaThread.Run(() =>
    {
        var settings = new FatalSettings();
        settings.AddLeadAlert(12);
        var view = Shown(new FatalSettingsView { DataContext = settings });

        Assert.Contains("12s", TagTexts(view));
    });
}
