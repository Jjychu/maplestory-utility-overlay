using System.Windows.Controls;
using MapleOverlay.App.Characters;
using MapleOverlay.Core.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public sealed class DetectedNamesViewTests
{
    [Fact]
    public void Names_are_tags_in_a_closed_expander_that_counts_them() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(CharacterDetectSettings.SectionKey);
        var settings = new CharacterDetectSettings();
        settings.Remember("Pebbleton", "c1");
        settings.Remember("Spooky", CharacterDetectSettings.Ignored);
        section.Set(settings);

        var view = new CharacterDetectSettingsView(section, () => [("c1", "Khali")], () => { });

        Assert.False(view.NamesCard.IsExpanded);
        Assert.Equal("Detected Names (2)", view.NamesCard.Header);
        Assert.Equal(2, view.Tags.Children.Count);
        var texts = view.Tags.Children.Cast<StackPanel>()
            .Select(p => (string)((Button)((Border)p.Children[0]).Child).Content).ToList();
        Assert.Equal(["Pebbleton \u2192 Khali", "Spooky \u2192 Ignore"], texts);

        var remove = (Button)((StackPanel)view.Tags.Children[0]).Children[1];
        remove.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Detected Names (1)", view.NamesCard.Header);
        Assert.DoesNotContain("kasmos", section.Get<CharacterDetectSettings>().Answers.Keys);
    });

    [Fact]
    public void Switching_automatic_detection_saves_it_and_tells_the_app() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(CharacterDetectSettings.SectionKey);
        var told = new List<bool>();
        var view = new CharacterDetectSettingsView(
            section, null, () => told.Add(section.Get<CharacterDetectSettings>().Automatic));

        view.Automatic.IsChecked = true;
        view.Automatic.IsChecked = false;

        Assert.Equal([true, false], told);
    });
}
