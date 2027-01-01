using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The Burst/Mini setup card shows each burst's calibrated icon under its name.</summary>
public class BurstSetupIconTests
{
    [Fact]
    public void Each_burst_shows_its_calibrated_icon_and_follows_recalibration_and_the_character() => StaThread.Run(() =>
    {
        var icons = new FakeTemplateImages();
        var character = new Character();
        var settings = new SkillNotifierSettings();
        (settings.Burst.Source, settings.Burst.Lasts) = (BurstSource.BuffIcon, BurstLength.WhileShown);
        settings.MiniBurst.Lasts = BurstLength.WhileShown;
        var view = new SkillNotifierSettingsView(settings, _ => { }, character: character, icons: icons);
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        ((Button)LogicalTreeHelper.FindLogicalNode(view, "BurstSetupButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var list = (Panel)LogicalTreeHelper.FindLogicalNode(view, "BurstSetupList");
        foreach (FrameworkElement card in list.Children)
        {
            card.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); // it listens only while shown
        }
        var shown = All<Image>(list).ToList();
        Assert.Equal(2, shown.Count);
        Assert.All(shown, i => Assert.Equal(Visibility.Collapsed, i.Visibility));

        icons.Set(BurstSettings.IconId(character, mini: false), Icon(32, 200, 120, 40));
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (shown[0].Visibility, shown[1].Visibility));
        var first = shown[0].Source;

        icons.Set(BurstSettings.IconId(character, mini: false), Icon(30, 40, 120, 220)); // recalibrated
        Assert.NotSame(first, shown[0].Source);
        Assert.Equal(30, ((BitmapSource)shown[0].Source).PixelWidth);
        icons.Set(BurstSettings.IconId(character, mini: true), Icon(32, 60, 180, 90));
        Assert.Equal(Visibility.Visible, shown[1].Visibility);

        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            Render(host, (FrameworkElement)list.Parent, Path.Combine(folder, "burst-setup-icons.png"));
        }

        character.Switch("b"); // no icons of their own yet
        Assert.All(shown, i => Assert.Equal(Visibility.Collapsed, i.Visibility));
        character.Switch("a");
        Assert.All(shown, i => Assert.Equal(Visibility.Visible, i.Visibility));
    });

    [Fact]
    public void A_burst_shows_only_what_its_start_and_end_need() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        settings.BurstReady.Slot = new QuickslotSlot(0, 5);
        var view = new SkillNotifierSettingsView(settings, _ => { }, character: new Character(), icons: new FakeTemplateImages());
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        ((Button)LogicalTreeHelper.FindLogicalNode(view, "BurstSetupButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var list = (Panel)LogicalTreeHelper.FindLogicalNode(view, "BurstSetupList");
        foreach (FrameworkElement card in list.Children)
        {
            card.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        }
        string[] Rows(int card) => [.. All<SettingRow>(list.Children[card]).Where(r => r.Visibility == Visibility.Visible).Select(r => r.Label)];
        void Picture(string name)
        {
            if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
            {
                Render(host, (FrameworkElement)list.Parent, Path.Combine(folder, name));
            }
        }

        Assert.Equal(["Starts With", "Button", "Ends", "Lasts"], Rows(0));
        Assert.Equal(["Starts With", "Button", "Ends", "Lasts"], Rows(1));
        Assert.Contains(All<TextBlock>(list.Children[0]), t => t.Text == "Row 1 \u2022 Slot 6");
        Assert.Contains(All<TextBlock>(list.Children[1]), t => t.Text == "Not Set");
        Picture("burst-setup-default.png");

        settings.Burst.Lasts = BurstLength.WhileShown;
        settings.MiniBurst.Source = BurstSource.BuffIcon;
        Assert.Equal(["Starts With", "Button", "Ends", "If Not Seen", "Buff Icon"], Rows(0));
        Assert.Equal(["Starts With", "Ends", "Lasts", "Buff Icon"], Rows(1));
        Picture("burst-setup-mixed.png");

        settings.MiniBurst.Lasts = BurstLength.WhileShown;
        // The icon starts it, so there is no icon to miss: the time stays in sight, greyed out with a note.
        Assert.Equal(["Starts With", "Ends", "If Not Seen", "Buff Icon"], Rows(1));
        bool TimeIsOn(int card) => All<SettingRow>(list.Children[card]).Single(r => r.Label == "If Not Seen").IsEnabled;
        bool HasNote(int card) => All<TextBlock>(list.Children[card]).Any(t => t.Text.StartsWith("Not needed", StringComparison.Ordinal) && t.Visibility == Visibility.Visible);
        Assert.Equal((true, false), (TimeIsOn(0), HasNote(0)));
        Assert.Equal((false, true), (TimeIsOn(1), HasNote(1)));
        Picture("burst-setup-icon-icon.png");
    });

    private static TemplateImageData Icon(int side, byte b, byte g, byte r)
    {
        var pixels = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var light = Math.Abs(x - y) < side / 6 || Math.Abs(x + y - side) < side / 6;
                var i = (y * side + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = light ? ((byte)240, (byte)240, (byte)240, (byte)255) : (b, g, r, (byte)255);
            }
        }
        return new TemplateImageData(side, side, pixels);
    }

    private static void Render(Grid host, FrameworkElement card, string path)
    {
        host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        host.Measure(new Size(880, 600));
        host.Arrange(new Rect(0, 0, 880, 600));
        host.UpdateLayout();
        var picture = new RenderTargetBitmap(1760, 1200, 192, 192, PixelFormats.Pbgra32);
        picture.Render(host);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        png.Save(file);
    }

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private sealed class Character : ICharacterData
    {
        private readonly Dictionary<string, InMemorySettingsSection> _sections = [];

        public string Id { get; private set; } = "a";

        public string Name => Id;

        public ISettingsSection Settings =>
            _sections.TryGetValue(Id, out var section) ? section : _sections[Id] = new InMemorySettingsSection(Id);

        public event EventHandler? Changed;

        public void Switch(string id)
        {
            Id = id;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
