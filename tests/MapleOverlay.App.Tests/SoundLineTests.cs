using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MapleOverlay.App.Tests;

/// <summary>The one-line sound control every settings page uses.</summary>
public class SoundLineTests
{
    [Fact]
    public void The_dropdown_offers_built_in_the_chosen_file_and_choosing_one()
    {
        var skill = Skill();
        Shown(skill, "Ready", () => null, line =>
        {
            var file = Descendants(line).OfType<ComboBox>().Single();
            Assert.Equal(3, file.Items.Count);
            var custom = (ComboBoxItem)file.Items[1];
            Assert.Equal(Visibility.Collapsed, custom.Visibility);
            Assert.Same(file.Items[0], file.SelectedItem);

            skill.SoundPath = @"C:\sounds\chime.wav";
            Assert.Same(custom, file.SelectedItem);
            Assert.Equal("chime.wav", ((TextBlock)custom.Content).Text);
            Assert.Equal(skill.SoundPath, file.ToolTip);

            file.SelectedItem = file.Items[0];
            Assert.Null(skill.SoundPath);
        });
    }

    [Theory]
    [InlineData(@"C:\sounds\new.wav", @"C:\sounds\new.wav")]
    [InlineData(null, @"C:\sounds\old.wav")]
    public void Choosing_a_file_asks_once_and_keeps_the_old_one_if_backed_out(string? picked, string expected)
    {
        var skill = Skill();
        skill.SoundPath = @"C:\sounds\old.wav";
        var asked = 0;
        Shown(skill, "Ready", () =>
        {
            asked++;
            return picked;
        }, line =>
        {
            var file = Descendants(line).OfType<ComboBox>().Single();
            file.IsDropDownOpen = true;
            file.SelectedItem = file.Items[2];
            file.IsDropDownOpen = false;
            Settle();

            Assert.Equal(1, asked);
            Assert.Equal(expected, skill.SoundPath);
            Assert.Same(file.Items[1], file.SelectedItem); // never left on "Choose file…"
        });
    }

    [Fact]
    public void Volume_opens_a_slider_and_play_plays_at_it()
    {
        var skill = Skill();
        var sound = new FakeAlertServices();
        StaThread.Run(() =>
        {
            var line = new SoundOptionsView(skill, sound.Sound, "Ready");
            var window = Show(line);
            var button = Descendants(line).OfType<ToggleButton>().First(b => Equals(b.ToolTip, "Volume"));
            button.IsChecked = true;
            var popup = Descendants(line).OfType<Popup>().Single(p => p.Child is Border { Child: Slider });
            Assert.True(popup.IsOpen);
            ((Slider)((Border)popup.Child).Child).Value = 0.8;
            Assert.Equal(0.8, skill.SoundVolume, 3);
            popup.IsOpen = false;
            Assert.False(button.IsChecked);

            Descendants(line).OfType<Button>().Single(b => Equals(b.Content, "▶")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Single(sound.PlayedSounds);
            window.Close();
        });
    }

    [Fact]
    public void The_tick_line_has_a_box_that_greys_it_out()
    {
        var skill = Skill();
        Shown(skill.TickSoundOptions, "Tick", () => null, line =>
        {
            var box = Descendants(line).OfType<System.Windows.Controls.CheckBox>().Single();
            var file = Descendants(line).OfType<ComboBox>().Single();
            Assert.False(file.IsEnabled);

            box.IsChecked = true;
            Assert.True(skill.TickSound);
            Assert.True(file.IsEnabled);

            skill.TickSound = false;
            Assert.False(box.IsChecked);
        });
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(210, true)]
    public void The_name_goes_above_only_where_the_line_is_too_narrow(double width, bool above)
    {
        var skill = Skill();
        StaThread.Run(() =>
        {
            var line = new SoundOptionsView(skill, new FakeAlertServices().Sound, "Ready") { Width = width };
            var window = Show(line);
            Assert.Equal(above ? Dock.Top : Dock.Left, DockPanel.GetDock((UIElement)line.Children[0]));
            window.Close();
        });
    }

    private static WatchedSkill Skill()
    {
        var settings = new SkillNotifierSettings();
        return settings.AddSkill("W");
    }

    private static void Shown(MapleOverlay.Core.Alerts.ISoundChoice choice, string name, Func<string?> pick, Action<FrameworkElement> check) =>
        StaThread.Run(() =>
        {
            var line = new SoundOptionsView(choice, new FakeAlertServices().Sound, name, pick);
            var window = Show(line);
            check(line);
            window.Close();
        });

    private static Window Show(FrameworkElement line)
    {
        var window = new Window { Content = line, Width = 400, Height = 100, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        Settle();
        return window;
    }

    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            foreach (var next in Descendants(child))
            {
                yield return next;
            }
        }
    }
}
