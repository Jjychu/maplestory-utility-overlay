using System.Windows.Controls;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class ModuleOrderTests
{
    private static ModuleOrder Order() => new(new InMemorySettingsSection());

    private static IReadOnlyList<string> Sorted(ModuleOrder order, params string[] ids) => order.Sort(ids, i => i);

    [Fact]
    public void With_nothing_saved_the_features_keep_their_registration_order() =>
        Assert.Equal(["a", "b", "c"], Sorted(Order(), "a", "b", "c"));

    [Fact]
    public void A_saved_order_is_used_and_a_new_feature_comes_last()
    {
        var order = Order();
        order.Save(["c", "a", "b"]);

        Assert.Equal(["c", "a", "b", "new", "newer"], Sorted(order, "new", "a", "b", "c", "newer"));
    }

    [Fact]
    public void A_feature_this_version_lacks_keeps_its_place()
    {
        var order = Order();
        order.Save(["x", "a", "y", "b"]);

        order.Save(["b", "a"]); // listed by a version without x and y

        Assert.Equal(["x", "b", "a", "y"], Sorted(order, "a", "b", "x", "y"));
    }

    [Fact]
    public void Moving_a_feature_moves_the_heading_keeps_the_page_open_and_reports_the_order() => StaThread.Run(() =>
    {
        var home = new SettingsPage("Home", new TextBlock());
        var one = new SettingsPage("One", new TextBlock()) { ModuleId = "one", Group = "Features" };
        var two = new SettingsPage("Two", new TextBlock()) { ModuleId = "two" };
        var app = new SettingsPage("General", new TextBlock()) { Group = "App" };
        var window = new SettingsWindow([home, one, two, app], new AppSettingsPages());
        IReadOnlyList<string>? saved = null;
        window.FeaturesReordered = ids => saved = ids;
        var list = (ListBox)window.FindName("PageList");
        list.SelectedItem = two;

        window.Reorder.Step(two, -1);

        Assert.Equal([home, two, one, app], list.Items.Cast<SettingsPage>());
        Assert.Same(two, list.SelectedItem);
        Assert.Equal("Features", two.Group);
        Assert.Null(one.Group);
        Assert.Equal("App", app.Group);
        Assert.Equal(["two", "one"], saved);
        window.Close();
    });

    [Fact]
    public void A_feature_cannot_be_moved_past_the_other_pages() => StaThread.Run(() =>
    {
        var home = new SettingsPage("Home", new TextBlock());
        var one = new SettingsPage("One", new TextBlock()) { ModuleId = "one", Group = "Features" };
        var two = new SettingsPage("Two", new TextBlock()) { ModuleId = "two" };
        var window = new SettingsWindow([home, one, two], new AppSettingsPages());
        var moves = 0;
        window.FeaturesReordered = _ => moves++;

        window.Reorder.Step(one, -1);
        window.Reorder.Step(two, 1);
        window.Reorder.Step(home, 1);

        Assert.Equal([home, one, two], ((ListBox)window.FindName("PageList")).Items.Cast<SettingsPage>());
        Assert.Equal(0, moves);
        window.Close();
    });

    [Fact]
    public void Dragging_drops_a_feature_where_the_line_shows_and_a_click_moves_nothing() => StaThread.Run(() =>
    {
        SettingsPage Feature(string id) => new(id, new TextBlock()) { ModuleId = id };
        var home = new SettingsPage("Home", new TextBlock());
        var one = Feature("one");
        var two = Feature("two");
        var three = Feature("three");
        var window = new SettingsWindow([home, one, two, three], new AppSettingsPages()) { ShowInTaskbar = false, Left = -4000 };
        window.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
        window.Show();
        window.UpdateLayout();
        var list = (ListBox)window.FindName("PageList");
        ListBoxItem Row(SettingsPage page) => (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(page);
        double Y(SettingsPage page, double part) => Row(page).TranslatePoint(new System.Windows.Point(0, Row(page).ActualHeight * part), list).Y;
        var reorder = window.Reorder;
        reorder.Capture = _ => { };

        // A press and release with next to no movement is a click.
        reorder.Press(Row(one), Y(one, 0.5));
        Assert.False(reorder.MoveTo(Y(one, 0.5) + 2));
        Assert.False(reorder.Release());

        // Below the last feature, with the line under it.
        reorder.Press(Row(one), Y(one, 0.5));
        Assert.True(reorder.MoveTo(Y(three, 0.9)));
        Assert.Equal("DropBelow", Row(three).Tag);
        Assert.True(reorder.Release());
        window.UpdateLayout();
        Assert.Equal([home, two, three, one], list.Items.Cast<SettingsPage>());

        // Above Home still lands at the top of the features, not above it.
        reorder.Press(Row(one), Y(one, 0.5));
        Assert.True(reorder.MoveTo(Y(home, 0.1)));
        Assert.Equal("DropAbove", Row(two).Tag);
        Assert.True(reorder.Release());
        Assert.Equal([home, one, two, three], list.Items.Cast<SettingsPage>());

        // Home isn't a feature and can't be dragged.
        window.UpdateLayout();
        reorder.Press(Row(home), Y(home, 0.5));
        Assert.False(reorder.MoveTo(Y(three, 0.9)));
        window.Close();
    });
}
