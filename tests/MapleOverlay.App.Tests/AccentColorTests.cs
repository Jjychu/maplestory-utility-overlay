using System.IO;
using System.Windows.Media;
using MapleOverlay.App.Theme;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

[Collection(AppThemeCollection.Name)]
public sealed class AccentColorTests
{
    [Fact]
    public void The_default_keeps_the_themes_own_orange_shades()
    {
        var shades = AccentColor.Shades(AccentColor.Default);

        Assert.Equal(Color.FromRgb(0x33, 0x29, 0x1F), shades["Theme.AccentSoft"]);
        Assert.Equal(Color.FromRgb(0x8A, 0x5A, 0x2A), shades["Theme.AccentLine"]);
        Assert.Equal(Color.FromRgb(0xFF, 0xB3, 0x66), shades["Theme.AccentBright"]);
        Assert.Equal(AccentColor.Shades("not a colour"), shades);
    }

    [Theory]
    [InlineData("#F28C28", false)]
    [InlineData("#4DA3FF", false)]
    [InlineData("#1B2A8A", true)]
    public void Text_on_the_accent_stays_readable(string color, bool white) =>
        Assert.Equal(white, AccentColor.Shades(color)["Theme.AccentText"] == Colors.White);

    [Fact]
    public void A_picked_colour_is_saved_and_the_last_three_from_the_picker_are_kept() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection("appearance");
        var view = new AppearanceSettingsView(section);
        try
        {
            view.Choice.GlowColor = "#4DA3FF";
            foreach (var color in new[] { "#111111", "#222222", "#333333", "#444444" })
            {
                view.Choice.RememberColor(color);
            }

            var saved = section.Get<AppearanceSettings>();
            Assert.Equal("#4DA3FF", saved.AccentColor);
            Assert.Equal(["#444444", "#333333", "#222222"], saved.RecentColors);
        }
        finally
        {
            AccentColor.Apply(AccentColor.Default);
        }
    });

    [Fact]
    public void Theme_styles_follow_the_accent_brushes_at_run_time()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "MapleOverlay.sln")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }
        var xaml = File.ReadAllText(Path.Combine(folder, "src", "MapleOverlay.App", "Theme", "Theme.xaml"));

        Assert.DoesNotContain("{StaticResource Theme.Accent", xaml);
    }
}
