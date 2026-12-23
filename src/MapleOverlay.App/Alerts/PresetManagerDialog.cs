using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Theme;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>The player's own screen effect presets, newest first, one to a row with its own buttons. The list scrolls past eight.</summary>
internal sealed class PresetManagerDialog : Window
{
    internal const int RowsShown = 8;
    private const double RowHeight = 32;
    private const double RowGap = 6;

    private readonly ScreenEffectPresets _presets;
    private readonly Action<string> _saveOver;

    public PresetManagerDialog(ScreenEffectPresets presets, Action<string> saveOver)
    {
        _presets = presets;
        _saveOver = saveOver;
        Title = "Your screen effect presets";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        var close = AppDialog.Button("Close", null);
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new ScrollViewer { Content = Rows, MaxHeight = RowsShown * (RowHeight + RowGap), VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                AppDialog.Buttons(close),
            },
        };
        ContentRendered += (_, _) => Activate();
        Fill();
    }

    internal StackPanel Rows { get; } = new();

    private void Fill()
    {
        Rows.Children.Clear();
        foreach (var preset in _presets.Own.Reverse())
        {
            Rows.Children.Add(Row(preset.Name));
        }
        if (Rows.Children.Count == 0)
        {
            Rows.Children.Add(new TextBlock { Text = "No presets of your own yet. Use \u201cSave as\u2026\u201d to make one.", TextWrapping = TextWrapping.Wrap });
        }
    }

    private DockPanel Row(string name)
    {
        var row = new DockPanel { Height = RowHeight, Margin = new Thickness(0, 0, 6, RowGap) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Entry("Save over", $"Save the current settings over \"{name}\"", null, () =>
                {
                    if (AppDialog.Ask("Update preset", $"Replace the preset \"{name}\" with these settings?", "Replace", "Cancel", owner: this))
                    {
                        _saveOver(name);
                    }
                }),
                Entry("Rename\u2026", $"Rename \"{name}\"", null, () =>
                {
                    if (NameDialog.Ask("Rename preset", name, ScreenEffectPreset.MaxNameLength) is { } renamed && !_presets.Rename(name, renamed))
                    {
                        AppDialog.Tell("Rename preset", "Another preset has that name.", this);
                    }
                }),
                Entry("Delete", $"Delete \"{name}\"", "DangerButton", () =>
                {
                    if (AppDialog.Ask("Delete preset", $"Delete the preset \"{name}\"? Effects already set from it stay as they are.", "Delete", "Cancel", danger: true, owner: this))
                    {
                        _presets.Delete(name);
                    }
                }),
            },
        };
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        // a TextBlock, so an underscore in a name stays
        row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return row;
    }

    private Button Entry(string text, string spoken, string? style, Action run)
    {
        var button = AppDialog.Button(text, style);
        button.MinWidth = 0;
        System.Windows.Automation.AutomationProperties.SetName(button, spoken);
        button.Click += (_, _) =>
        {
            run();
            Fill();
        };
        return button;
    }
}
