using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.App.Theme;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>
/// Switching the theme changes static state (<see cref="AppTheme.Kind"/>, the accent shades), so these run one at a time
/// with the accent tests.
/// </summary>
[CollectionDefinition(Name)]
public sealed class AppThemeCollection
{
    public const string Name = "AppTheme";
}

[Collection(AppThemeCollection.Name)]
public sealed class AppThemeTests
{
    [Theory]
    [InlineData(null, "Dark")]
    [InlineData("", "Dark")]
    [InlineData("Neon", "Dark")]
    [InlineData("7", "Dark")]
    [InlineData("1", "Dark")]
    [InlineData("Dark", "Dark")]
    [InlineData("light", "Light")]
    [InlineData("Warm", "Warm")]
    [InlineData("MapleLight", "Dark")]
    [InlineData("MapleDark", "Dark")]
    public void A_saved_name_reads_as_its_theme_and_anything_else_including_the_old_maple_looks_as_dark(string? name, string expected) =>
        Assert.Equal(expected, AppTheme.Parse(name).ToString());

    [Theory]
    [InlineData(null, "Normal")]
    [InlineData("", "Normal")]
    [InlineData("Wide", "Normal")]
    [InlineData("1", "Normal")]
    [InlineData("Normal", "Normal")]
    [InlineData("compact", "Compact")]
    public void A_saved_style_reads_as_its_name_and_anything_else_as_normal(string? name, string expected) =>
        Assert.Equal(expected, AppTheme.ParseStyle(name).ToString());

    [Fact]
    public void A_new_install_is_dark_and_normal()
    {
        var saved = new AppearanceSettings();
        Assert.Equal(ThemeKind.Dark, AppTheme.Parse(saved.Theme));
        Assert.Equal(StyleKind.Normal, AppTheme.ParseStyle(saved.Style));
    }

    [Fact]
    public void An_old_settings_file_with_a_maple_theme_loads_as_dark_and_keeps_the_other_values()
    {
        var section = new InMemorySettingsSection(AppearanceSettings.SectionKey);
        section.Set(new AppearanceSettings { Theme = "MapleLight", AccentColor = "#4DA3FF" });

        var saved = section.Get<AppearanceSettings>();
        Assert.Equal(ThemeKind.Dark, AppTheme.Parse(saved.Theme));
        Assert.Equal("#4DA3FF", saved.AccentColor);
    }

    [Fact]
    public void Every_theme_sets_the_same_brushes_and_the_dark_one_matches_the_theme_file() => StaThread.Run(() =>
    {
        var theme = Load("Theme.xaml");
        var brushes = theme.Keys.OfType<string>().Where(k => theme[k] is SolidColorBrush).ToHashSet();
        Assert.Equal(3, Enum.GetValues<ThemeKind>().Length);
        foreach (var kind in Enum.GetValues<ThemeKind>())
        {
            Assert.Equal(brushes.Where(k => !k.StartsWith("Theme.Accent", StringComparison.Ordinal)).Order(),
                AppTheme.Palette(kind).Keys.Order());
        }
        foreach (var (key, color) in AppTheme.Palette(ThemeKind.Dark))
        {
            Assert.Equal(((SolidColorBrush)theme[key]).Color, color);
        }
    });

    [Fact]
    public void The_light_and_warm_themes_have_readable_text_on_their_backgrounds()
    {
        foreach (var kind in new[] { ThemeKind.Dark, ThemeKind.Light, ThemeKind.Warm })
        {
            var palette = AppTheme.Palette(kind);
            Assert.True(Math.Abs(Brightness(palette["Theme.Text"]) - Brightness(palette["Theme.Bg"])) > 120, kind.ToString());
            Assert.True(Math.Abs(Brightness(palette["Theme.Text"]) - Brightness(palette["Theme.Card"])) > 100, kind.ToString());
            Assert.True(Math.Abs(Brightness(palette["Theme.Muted"]) - Brightness(palette["Theme.Card"])) > 60, kind.ToString());
        }
        Assert.True(Brightness(AppTheme.Palette(ThemeKind.Light)["Theme.Bg"]) > 200);
        Assert.True(Brightness(AppTheme.Palette(ThemeKind.Warm)["Theme.Bg"]) < 60);
    }

    [Fact]
    public void The_maple_styles_are_gone() => StaThread.Run(() =>
    {
        _ = Application.Current;
        Assert.Throws<IOException>(() => _ = new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/MapleStyles.xaml", UriKind.Relative) });
    });

    [Fact]
    public void On_the_light_theme_text_on_the_soft_accent_is_darker_than_the_accent()
    {
        try
        {
            AppTheme.Apply(ThemeKind.Light, AccentColor.Default);
            var shades = AccentColor.Shades(AccentColor.Default);
            Assert.True(Brightness(shades["Theme.AccentBright"]) < Brightness(shades["Theme.Accent"]));
            Assert.True(Brightness(shades["Theme.AccentSoft"]) > Brightness(shades["Theme.Accent"]));
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    }

    [Fact]
    public void The_highlight_colour_applies_on_every_theme()
    {
        try
        {
            foreach (var kind in Enum.GetValues<ThemeKind>())
            {
                AppTheme.Apply(kind, "#4DA3FF");
                Assert.Equal(Color.FromRgb(0x4D, 0xA3, 0xFF), AccentColor.Color);
            }
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    }

    [Fact]
    public void Picking_a_theme_saves_it_applies_it_and_asks_for_the_window_to_reopen() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(AppearanceSettings.SectionKey);
        var reopened = 0;
        var view = new AppearanceSettingsView(section, () => reopened++);
        try
        {
            view.ThemeBox.SelectedItem = view.ThemeBox.Items.Cast<ComboBoxItem>().Single(i => (ThemeKind)i.Tag == ThemeKind.Warm);

            Assert.Equal(nameof(ThemeKind.Warm), section.Get<AppearanceSettings>().Theme);
            Assert.Equal(ThemeKind.Warm, AppTheme.Kind);
            Assert.Equal(1, reopened);
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Fact]
    public void Picking_a_style_saves_it_applies_it_and_asks_for_the_window_to_reopen() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(AppearanceSettings.SectionKey);
        var reopened = 0;
        var view = new AppearanceSettingsView(section, () => reopened++);
        try
        {
            Assert.Equal(["Normal", "Compact"], view.StyleBox.Items.Cast<ComboBoxItem>().Select(i => (string)i.Content));
            Assert.Equal(nameof(StyleKind.Normal), section.Get<AppearanceSettings>().Style);

            view.StyleBox.SelectedItem = view.StyleBox.Items.Cast<ComboBoxItem>().Single(i => (StyleKind)i.Tag == StyleKind.Compact);

            Assert.Equal(nameof(StyleKind.Compact), section.Get<AppearanceSettings>().Style);
            Assert.Equal(nameof(ThemeKind.Dark), section.Get<AppearanceSettings>().Theme); // the theme is untouched
            Assert.True(AppTheme.IsCompact);
            Assert.Equal(1, reopened);
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    private static ResourceDictionary Load(string file)
    {
        // The address only loads once WPF's Application class has been initialised (see the Gotchas).
        _ = Application.Current;
        return new ResourceDictionary { Source = new Uri($"/MapleOverlay;component/Theme/{file}", UriKind.Relative) };
    }

    private static double Brightness(Color c) => (0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B);
}
