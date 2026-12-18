using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.App.Theme;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>
/// Switching the look changes static state (<see cref="AppTheme.Kind"/>, the accent shades), so these run one at a time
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
    [InlineData("Dark", "Dark")]
    [InlineData("MapleLight", "MapleLight")]
    [InlineData("mapledark", "MapleDark")]
    [InlineData("BetterDark", "BetterDark")]
    [InlineData("betterdark", "BetterDark")]
    public void A_saved_name_reads_as_its_look_and_anything_else_as_dark(string? name, string expected) =>
        Assert.Equal(expected, AppTheme.Parse(name).ToString());

    [Fact]
    public void A_new_install_is_dark() => Assert.Equal(ThemeKind.Dark, AppTheme.Parse(new AppearanceSettings().Theme));

    [Fact]
    public void Every_look_sets_the_same_brushes_and_the_dark_one_matches_the_theme_file() => StaThread.Run(() =>
    {
        var theme = Load("Theme.xaml");
        var brushes = theme.Keys.OfType<string>().Where(k => theme[k] is SolidColorBrush).ToHashSet();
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
    public void Every_style_the_maple_looks_replace_is_in_the_base_theme_too() => StaThread.Run(() =>
    {
        var theme = Load("Theme.xaml");
        var maple = Load("MapleStyles.xaml");
        var replaced = maple.Keys.Cast<object>().Where(k => k is not string name || !name.StartsWith("Maple.", StringComparison.Ordinal));
        Assert.All(replaced, key => Assert.True(theme.Contains(key), $"{key} is only in MapleStyles.xaml"));
    });

    [Theory]
    [InlineData("MapleStyles.xaml")]
    [InlineData("BetterDarkStyles.xaml")]
    public void Every_style_a_look_replaces_is_in_the_base_theme_too_for(string file) => StaThread.Run(() =>
    {
        var theme = Load("Theme.xaml");
        var replaced = Load(file).Keys.Cast<object>().Where(k => k is not string name || !name.Contains('.', StringComparison.Ordinal));
        Assert.All(replaced, key => Assert.True(theme.Contains(key), $"{key} is only in {file}"));
    });

    [Fact]
    public void Better_dark_is_listed_after_the_maple_looks_and_its_lime_accent_is_the_default() => StaThread.Run(() =>
    {
        Assert.Equal("Better dark", AppTheme.Choices.Single(c => c.Kind == ThemeKind.BetterDark).Name);
        try
        {
            AppTheme.Apply(ThemeKind.BetterDark, AccentColor.Default);
            var shades = AccentColor.Shades(AccentColor.Default);
            Assert.True(shades["Theme.Accent"].G > shades["Theme.Accent"].B + 60, "lime, not orange");
            Assert.True(shades["Theme.AccentBright"].B > shades["Theme.AccentBright"].R, "teal selection");
            // A colour the player picked still wins over the theme's own.
            Assert.Equal(Color.FromRgb(0x4D, 0xA3, 0xFF), AccentColor.Shades("#4DA3FF")["Theme.Accent"]);
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Fact]
    public void The_maple_slider_keeps_the_one_tick_step() => StaThread.Run(() =>
    {
        var style = (Style)Load("MapleStyles.xaml")[typeof(Slider)];
        Assert.Contains(style.Setters.OfType<Setter>(), s => s.Property == RangeBase.SmallChangeProperty && (double)s.Value == 0.001);
    });

    [Fact]
    public void On_the_light_look_text_on_the_soft_accent_is_darker_than_the_accent()
    {
        try
        {
            AppTheme.Apply(ThemeKind.MapleLight, AccentColor.Default);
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
    public void Picking_a_look_saves_it_applies_it_and_asks_for_the_window_to_reopen() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(AppearanceSettings.SectionKey);
        var reopened = 0;
        var view = new AppearanceSettingsView(section, () => reopened++);
        try
        {
            view.ThemeBox.SelectedItem = view.ThemeBox.Items.Cast<ComboBoxItem>().Single(i => (ThemeKind)i.Tag == ThemeKind.MapleDark);

            Assert.Equal(nameof(ThemeKind.MapleDark), section.Get<AppearanceSettings>().Theme);
            Assert.Equal(ThemeKind.MapleDark, AppTheme.Kind);
            Assert.Equal(1, reopened);
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Theory]
    [InlineData("Switch")]
    [InlineData("FillBox")]
    public void The_maple_looks_draw_every_on_off_toggle_as_a_tick_box_not_a_sliding_switch(string key) => StaThread.Run(() =>
    {
        var box = new CheckBox { Style = (Style)Load("MapleStyles.xaml")[key] };
        box.ApplyTemplate();

        Assert.IsType<System.Windows.Shapes.Path>(box.Template.FindName("Tick", box));
        Assert.Null(box.Template.FindName("Knob", box));
    });

    [Fact]
    public void The_maple_looks_keep_the_on_off_word_for_a_whole_feature_on_its_tab() => StaThread.Run(() =>
    {
        var box = new CheckBox { Style = (Style)Load("MapleStyles.xaml")["Maple.TabSwitch"] };
        box.ApplyTemplate();

        Assert.IsType<TextBlock>(box.Template.FindName("Word", box));
        Assert.Null(box.Template.FindName("Tick", box));
    });

    private static ResourceDictionary Load(string file)
    {
        // The address only loads once WPF's Application class has been initialised (see the Gotchas).
        _ = Application.Current;
        return new ResourceDictionary { Source = new Uri($"/MapleOverlay;component/Theme/{file}", UriKind.Relative) };
    }

    private static double Brightness(Color c) => (0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B);
}
