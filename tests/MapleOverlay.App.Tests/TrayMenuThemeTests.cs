using MapleOverlay.App.Theme;
using MapleOverlay.App.Tray;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The tray menu takes the UI theme (it used to be fixed dark with a brown outline).</summary>
[Collection(AppThemeCollection.Name)]
public sealed class TrayMenuThemeTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Warm")]
    public void The_menu_uses_the_theme_panel_text_and_a_flat_hover(string name)
    {
        StaThread.Run(() =>
        {
            try
            {
                var kind = Enum.Parse<ThemeKind>(name);
                AppTheme.Apply(kind, AccentColor.Default);
                var palette = AppTheme.Palette(kind);
                var colors = new TrayIcon.ThemedMenuRenderer.ThemedColors();

                Assert.Equal(palette["Theme.Panel"], Wpf(colors.ToolStripDropDownBackground));
                Assert.Equal(palette["Theme.Hover"], Wpf(colors.MenuItemSelected));
                Assert.Equal(palette["Theme.Hover"], Wpf(colors.MenuItemBorder)); // no coloured outline
                Assert.Equal(palette["Theme.Text"], Wpf(TrayIcon.ThemedMenuRenderer.Text));
            }
            finally
            {
                AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
            }
        });
    }

    private static System.Windows.Media.Color Wpf(System.Drawing.Color c) => System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);
}
