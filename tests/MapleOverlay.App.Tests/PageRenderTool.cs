using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Theme;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>
/// Opt-in developer tool, not a test of behaviour: set MAPLEOVERLAY_RENDER_PAGES to a folder and the settings window with the
/// Skill notifier and Summon pages is drawn there as PNGs, in the look in MAPLEOVERLAY_RENDER_THEME (default BetterDark), at the
/// small and the large window size. Nothing touches the running app or its settings.
/// </summary>
[Collection(AppThemeCollection.Name)]
public sealed class PageRenderTool
{
    [Fact]
    public void Render_pages_to_png_when_asked()
    {
        var folder = Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_PAGES");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }
        Directory.CreateDirectory(folder);
        var kind = Enum.TryParse<ThemeKind>(Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_THEME"), true, out var k) ? k : ThemeKind.BetterDark;
        StaThread.Run(() =>
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
            AppTheme.Apply(kind, AccentColor.Default);

            var skills = new SkillNotifierSettings();
            var ten = skills.AddSkill("Skill 10")!;
            ten.Slot = new QuickslotSlot(0, 2);
            ten.Glow = true;
            foreach (var (name, row, col) in new[] { ("Skill 11", 0, 3), ("Skill 12", 1, 0), ("Skill 13", 1, 2), ("Skill 14", 1, 3) })
            {
                skills.AddSkill(name)!.Slot = new QuickslotSlot(row, col);
            }
            var quickslots = new FakeQuickslots();
            quickslots.SetUp(15);
            var summons = new SummonSettings();
            foreach (var name in new[] { "Janus", "Erda Shower", "Death Blossom" })
            {
                summons.AddClassSummon(name);
            }

            summons.Summons[0].Enabled = true;
            summons.Summons[0].AddWarning();
            foreach (var (label, width, height) in new[] { ("small", 830, 530), ("large", 1108, 759) })
            {
                var skillView = new SkillNotifierSettingsView(skills, _ => { }, quickslots);
                var summonView = new SummonSettingsView(summons, _ => { });
                var window = new SettingsWindow([new SettingsPage("Skill Notifier", skillView), new SettingsPage("Summon Notifier", summonView)])
                {
                    Left = -10000,
                    Top = 0,
                    Width = width,
                    Height = height,
                    WindowStyle = WindowStyle.None,
                    ShowInTaskbar = false,
                };
                window.Show();
                var list = (System.Windows.Controls.ListBox)window.FindName("PageList");
                for (var page = 0; page < 2; page++)
                {
                    list.SelectedIndex = page;
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    if (page == 0)
                    {
                        skillView.Select(ten);
                        foreach (var tab in new[] { "Banner", "Glow" })
                        {
                            ((System.Windows.Controls.RadioButton)System.Windows.LogicalTreeHelper.FindLogicalNode((DependencyObject)((System.Windows.Controls.ContentControl)System.Windows.LogicalTreeHelper.FindLogicalNode(skillView, "DetailHost")).Content, tab + "Tab")).IsChecked = true;
                            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                            Save(window, Path.Combine(folder, $"{kind}-skill-{tab.ToLowerInvariant()}-{label}.png"));
                        }
                    }
                    else
                    {
                        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                        Save(window, Path.Combine(folder, $"{kind}-summon-{label}.png"));
                    }
                }
                window.Close();
            }
        });
    }

    private static void Save(Window window, string path)
    {
        window.UpdateLayout();
        var visual = (Visual)window.Content;
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
