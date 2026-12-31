using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.BossBind;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The times of a feature page are dots on one timeline.</summary>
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

    private static AlertTimeline FindTimeline(DependencyObject root)
    {
        if (root is AlertTimeline found)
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
    public void Boss_Bind_shows_its_warnings_and_the_end_as_dots_on_one_line() => StaThread.Run(() =>
    {
        var settings = new BossBindSettings();
        settings.AddWarning(10);
        var view = Shown(new BossBindSettingsView(null, settings, () => { }) { DataContext = settings });

        Assert.Equal(["10", "3", "\uE73E"], TagTexts(view)); // the end is a check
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
        Assert.Equal(0, timeline.Fixed);
        Assert.Equal(1, timeline.DragMin);
    });

    [Fact]
    public void An_icon_switches_one_time_off_and_the_time_stays() => StaThread.Run(() =>
    {
        var settings = new BossBindSettings();
        var view = Shown(new BossBindSettingsView(null, settings, () => { }) { DataContext = settings });

        Press(view, "Turn off the banner at 3 s");
        Press(view, "Turn off the sound at the end");

        Assert.Equal([3], settings.BannerOffTimes);
        Assert.Equal([0], settings.SoundOffTimes);
        Assert.Equal([3, 0], FindTimeline(view).Times);
    });

    [Fact]
    public void A_skill_time_with_both_switched_off_is_kept() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var burst = settings.ReadyChecks.First();
        burst.BannerLeads = [5];
        burst.SoundLeads = [5];
        var view = Shown(new SkillNotifierSettingsView(settings, _ => { }));
        view.Select(burst);
        view.UpdateLayout();

        Press(view, "Turn off the banner at 5 s");
        view.UpdateLayout();
        Press(view, "Turn off the sound at 5 s");

        Assert.Empty(burst.BannerLeads);
        Assert.Empty(burst.SoundLeads);
        Assert.Equal([5], burst.SilentLeads);
        Assert.Equal([5, 0], FindTimeline(view).Times);
    });

    [Fact]
    public void The_last_ten_seconds_take_most_of_the_line_and_close_dots_never_overlap() => StaThread.Run(() =>
    {
        var timeline = Shown(new AlertTimeline(0, 30, "30 s before", "ready") { Fixed = 0 });
        timeline.SetTimes([30, 3, 2, 1, 0]);
        timeline.UpdateLayout();

        var share = (timeline.XOf(0) - timeline.XOf(10)) / (timeline.XOf(0) - timeline.XOf(30));
        Assert.Equal(0.6, share, 3);
        var places = timeline.Places().Values.ToList();
        Assert.All(places.Zip(places.Skip(1)), pair => Assert.True(pair.Second - pair.First >= AlertTimeline.DotSize));
        Assert.Equal(timeline.XOf(0), places[^1], 3); // ready stays at the right end
        Assert.Equal(7, timeline.TimeAt(timeline.XOf(7)));
    });

    [Fact]
    public void Times_after_the_end_have_room_right_of_zero() => StaThread.Run(() =>
    {
        var timeline = Shown(new AlertTimeline(-30, 30, "before", "after"));

        Assert.True(timeline.XOf(-30) - timeline.XOf(0) > 100);
        Assert.Equal(-12, timeline.TimeAt(timeline.XOf(-12)));
    });

    [Fact]
    public void Adding_typing_and_removing_keep_the_limits() => StaThread.Run(() =>
    {
        var timeline = Shown(new AlertTimeline(0, 30, "before", "ready") { Fixed = 0, DragMin = 1, CanRemove = t => t != 0 });
        List<int> added = [], removed = [];
        timeline.AddRequested += added.Add;
        timeline.RemoveRequested += removed.Add;
        timeline.SetTimes([5, 0]);

        timeline.Add(12);
        timeline.Add(5); // taken
        timeline.CanAdd = false;
        timeline.Add(20);
        timeline.Remove(0);
        timeline.Remove(5);
        timeline.Select(5);
        timeline.Nudge(-5); // onto ready: stays

        Assert.Equal([12], added);
        Assert.Equal([5], removed);
        Assert.Equal([5, 0], timeline.Times);
    });

    [Theory]
    [InlineData("nudge")]
    [InlineData("type")]
    [InlineData("drag")]
    public void Boss_Binds_time_can_be_moved_to_the_end_once_that_alert_was_removed(string way) => StaThread.Run(() =>
    {
        var settings = new BossBindSettings { BannerOffTimes = [3] };
        var view = Shown(new BossBindSettingsView(null, settings, () => { }));
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); // the page now follows its settings
        var timeline = FindTimeline(view);
        timeline.Remove(0);
        Assert.Equal([3], timeline.Times);

        switch (way)
        {
            case "nudge":
                timeline.Select(3);
                timeline.Nudge(-1);
                timeline.Nudge(-1);
                timeline.Nudge(-1);
                break;
            case "type":
                timeline.StartTyping(3);
                timeline.Editor!.Text = "0";
                timeline.Editor.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, timeline.Editor, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                break;
            default:
                timeline.Grab(3);
                timeline.DragTo(0);
                timeline.DragTo(2); // back off the end before letting go
                Assert.False(settings.AlertAtEnd);
                Assert.Equal([2], settings.WarnSeconds);
                timeline.DragTo(0);
                break;
        }

        Assert.True(settings.AlertAtEnd);
        Assert.Empty(settings.WarnSeconds);
        Assert.Equal([0], settings.BannerOffTimes); // its banner stays off
        Assert.Equal([0], timeline.Times);
        Assert.Equal(0, timeline.Selected);
    });

    private static void Press(DependencyObject root, string name)
    {
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var next = pending.Pop();
            if (next is System.Windows.Controls.Button button && System.Windows.Automation.AutomationProperties.GetName(button) == name)
            {
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                return;
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(next); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(next, i));
            }
        }
        throw new InvalidOperationException($"No button \"{name}\".");
    }

    [Fact]
    public void The_Fatal_tracker_shows_its_play_times_as_dots_without_icons() => StaThread.Run(() =>
    {
        var settings = new FatalSettings();
        settings.AddLeadAlert(12);
        var view = Shown(new FatalSettingsView { DataContext = settings });

        Assert.Contains("12", TagTexts(view));
    });
}
