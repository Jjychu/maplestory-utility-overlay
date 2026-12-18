using System.Windows.Input;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Tray;
using MapleOverlay.TestSupport;
using ScreenRect = MapleOverlay.App.Overlay.PixelRect;

namespace MapleOverlay.App.Tests;

public sealed class QuickMenuTests
{
    private sealed class FakeHotkeyApi : IHotkeyApi
    {
        public (ModifierKeys, int)? Held { get; private set; }

        public bool Refuse { get; set; }

        public event EventHandler? Pressed;

        public bool Register(ModifierKeys modifiers, int virtualKey)
        {
            if (Refuse)
            {
                return false;
            }
            Held = (modifiers, virtualKey);
            return true;
        }

        public void Unregister() => Held = null;

        public void Press() => Pressed?.Invoke(this, EventArgs.Empty);

        public void Dispose() => Held = null;
    }

    private sealed class Foreground : IForegroundWindowReader
    {
        public int? ProcessId { get; set; }

        public int? GetForegroundProcessId() => ProcessId;
    }

    private readonly FakeHotkeyApi _api = new();
    private readonly Foreground _foreground = new() { ProcessId = 7 };
    private readonly StubGameWindowTracker _game =
        new(new GameWindowState(GameWindowStatus.Visible, new ScreenRect(0, 0, 1280, 720), 7));
    private readonly QuickMenuSettings _settings = new();

    private QuickMenuHotkey Hotkey() => new(_api, _foreground, _game, () => _settings, startTimer: false);

    private static IReadOnlyList<QuickMenuEntry> Contents(List<string> picked, Action? detect = null)
    {
        var registry = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(registry);
        var overlay = new OverlayController(
            registry, _ => throw new InvalidOperationException(),
            new ModuleEnablement(new InMemorySettingsSection()), new WidgetLayout(new InMemorySettingsSection()),
            new StubGameWindowTracker(GameWindowState.NotFound), new NoView());
        var characters = new CharacterMenu(
            [("a", "Main"), ("b", "A rather long alternate character name")], "b", picked.Add, () => { }, () => { }, () => { }) { Detect = detect };
        return QuickMenuContents.Build(
            characters, overlay, new PipelineMenu("Running", true, () => { }, false, () => { }),
            () => { }, () => { }, () => { });
    }

    [Fact]
    public void Detect_character_is_on_the_d_key_and_follows_the_close_after_choosing_setting()
    {
        var detected = 0;

        var entry = Contents([], () => detected++).Single(e => e.Text == QuickMenuContents.DetectText);

        Assert.Equal('D', entry.Shortcut);
        Assert.True(entry.ReturnsToGame);
        Assert.False(entry.KeepsOpen);
        entry.Run();
        Assert.Equal(1, detected);
        Assert.DoesNotContain(Contents([]), e => e.Text == QuickMenuContents.DetectText);
    }

    [Fact]
    public void The_detect_keybind_is_off_by_default_and_only_held_while_the_game_is_in_front()
    {
        var settings = new CharacterDetectSettings();
        using var hotkey = new QuickMenuHotkey(_api, _foreground, _game, () => settings.ToKeys(), startTimer: false);
        hotkey.Refresh();
        Assert.Null(_api.Held);

        settings.VirtualKey = 0x75; // F6
        hotkey.Refresh();
        Assert.Equal((ModifierKeys.None, 0x75), _api.Held);

        _foreground.ProcessId = 99;
        hotkey.Refresh();
        Assert.Null(_api.Held);
    }

    [Fact]
    public void The_menu_lists_characters_first_and_only_they_have_number_keys()
    {
        var picked = new List<string>();

        var entries = Contents(picked);

        Assert.Equal(['1', '2'], entries.Take(2).Select(e => e.Shortcut!.Value));
        Assert.True(entries[1].IsChecked);
        entries[0].Run();
        Assert.Equal(["a"], picked);
        Assert.All(entries.Skip(2), e => Assert.Null(e.Shortcut));
        Assert.Contains(entries, e => e.Text == "Calibrate" && !e.ReturnsToGame);
    }

    internal sealed class NoView : IOverlayView
    {
        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved { add { } remove { } }

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized { add { } remove { } }

        public event EventHandler? EditDoneRequested { add { } remove { } }

        public void ShowGameWindow(GameWindowState state) { }

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) { }

        public void RemoveWidget(string moduleId) { }

        public void SetEditMode(bool editing) { }
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(4, 1, 0)]
    [InlineData(0, -1, 4)]
    [InlineData(-1, 1, 0)]
    [InlineData(-1, -1, 4)]
    public void Arrows_move_through_the_rows_and_wrap(int from, int step, int expected) =>
        Assert.Equal(expected, QuickMenuWindow.Move(from, step, 5));

    [Fact]
    public void The_key_is_held_only_while_the_game_is_in_front()
    {
        using var hotkey = Hotkey();
        hotkey.Refresh();
        Assert.Equal((ModifierKeys.Control, QuickMenuSettings.DefaultVirtualKey), _api.Held);

        _foreground.ProcessId = 8; // a browser, or this app's settings window
        hotkey.Refresh();
        Assert.Null(_api.Held);
    }

    [Fact]
    public void Changing_or_turning_off_the_key_takes_effect()
    {
        using var hotkey = Hotkey();
        hotkey.Refresh();

        _settings.Modifiers = ModifierKeys.Alt;
        hotkey.Refresh();
        Assert.Equal((ModifierKeys.Alt, QuickMenuSettings.DefaultVirtualKey), _api.Held);

        _settings.VirtualKey = 0;
        hotkey.Refresh();
        Assert.Null(_api.Held);
    }

    [Fact]
    public void A_refused_key_is_tried_again_and_presses_are_passed_on()
    {
        using var hotkey = Hotkey();
        _api.Refuse = true;
        hotkey.Refresh();
        Assert.Null(_api.Held);

        _api.Refuse = false;
        hotkey.Refresh();
        Assert.NotNull(_api.Held);

        var presses = 0;
        hotkey.Pressed += (_, _) => presses++;
        _api.Press();
        Assert.Equal(1, presses);
    }

    private sealed class FakeElevation : IElevation
    {
        public bool IsElevated { get; set; }

        public bool Grants { get; set; } = true;

        public int Starts { get; private set; }

        public bool TryStartElevated()
        {
            Starts++;
            return Grants;
        }
    }

    [Theory]
    [InlineData(false, false, true, "Continue", 0)]
    [InlineData(true, true, true, "Continue", 0)]
    [InlineData(true, false, true, "Restarted", 1)]
    [InlineData(true, false, false, "Declined", 1)]
    public void Administrator_rights_are_asked_for_only_when_wanted_and_missing(
        bool wanted, bool elevated, bool grants, string expected, int starts)
    {
        var elevation = new FakeElevation { IsElevated = elevated, Grants = grants };

        var result = Elevation.AtStart(new QuickMenuSettings { AlwaysRunAsAdmin = wanted }, elevation, () => true);

        Assert.Equal(expected, result.ToString());
        Assert.Equal(starts, elevation.Starts);
    }

    [Theory]
    [InlineData(false, true, "Restarted", 1, 1)]
    [InlineData(false, false, "Continue", 1, 0)]
    [InlineData(true, true, "Continue", 0, 0)]
    public void Asking_at_start_elevates_only_on_yes(bool elevated, bool yes, string expected, int questions, int starts)
    {
        var elevation = new FakeElevation { IsElevated = elevated };
        var asked = 0;

        var result = Elevation.AtStart(new QuickMenuSettings { AskToRunAsAdmin = true }, elevation, () =>
        {
            asked++;
            return yes;
        });

        Assert.Equal(expected, result.ToString());
        Assert.Equal(questions, asked);
        Assert.Equal(starts, elevation.Starts);
    }

    [Fact]
    public void The_administrator_choice_is_saved_and_survives_a_new_hotkey()
    {
        StaThread.Run(() =>
        {
            var section = new InMemorySettingsSection(QuickMenuSettings.SectionKey);
            var view = new QuickMenuSettingsView(section, new FakeElevation());
            Assert.Equal(0, view.AtStartup!.SelectedIndex);

            view.AtStartup.SelectedIndex = 1;
            Assert.True(section.Get<QuickMenuSettings>().AskToRunAsAdmin);

            view.AtStartup.SelectedIndex = 2;
            Assert.False(section.Get<QuickMenuSettings>().AskToRunAsAdmin);
            view.Choose(Key.F6, ModifierKeys.None);

            var saved = section.Get<QuickMenuSettings>();
            Assert.True(saved.AlwaysRunAsAdmin);
            Assert.Equal("F6", saved.Describe());
        });
    }

    [Fact]
    public void The_settings_box_takes_a_new_key_but_not_a_lone_modifier()
    {
        StaThread.Run(() =>
        {
            var section = new InMemorySettingsSection(QuickMenuSettings.SectionKey);
            var view = new QuickMenuSettingsView(section);
            Assert.Equal("Ctrl + /", view.KeyBox.Text);

            view.Choose(Key.LeftCtrl, ModifierKeys.Control);
            Assert.Equal("Ctrl + /", view.KeyBox.Text);

            view.Choose(Key.OemTilde, ModifierKeys.Control);
            Assert.Equal("Ctrl + `", view.KeyBox.Text);
            Assert.Equal(ModifierKeys.Control, section.Get<QuickMenuSettings>().Modifiers);
        });
    }
}
