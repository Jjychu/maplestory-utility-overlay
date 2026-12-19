using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Settings;

/// <summary>How often the app reads the screen, saved in the global <see cref="SectionKey"/> section.</summary>
internal sealed class ReadRateSettings
{
    public const string SectionKey = "read-rate";

    /// <summary>Frames read per second. A missing, hand-edited or out-of-range value means <see cref="ReadRate.Default"/>.</summary>
    public int FramesPerSecond { get; set; } = (int)ReadRate.Default;

    /// <summary><see cref="FramesPerSecond"/> within <see cref="ReadRate.Min"/> and <see cref="ReadRate.Max"/>, else the default.</summary>
    public double Rate => ReadRate.Valid(FramesPerSecond);
}

/// <summary>The "Screen Reading" card on the General page: a slider for how often the screen is read, applied at once.</summary>
internal sealed class ReadRateSettingsView : StackPanel
{
    public ReadRateSettingsView(ISettingsSection settings, Action<double>? changed = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var fps = settings.Get<ReadRateSettings>().Rate;
        Rate = new Slider
        {
            Minimum = ReadRate.Min,
            Maximum = ReadRate.Max,
            SmallChange = 1,
            LargeChange = 5,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Value = fps,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var value = new TextBlock { MinWidth = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = Text(fps) };
        Rate.ValueChanged += (_, e) =>
        {
            value.Text = Text(e.NewValue);
            var saved = settings.Get<ReadRateSettings>();
            saved.FramesPerSecond = (int)Math.Round(e.NewValue);
            settings.Set(saved);
            changed?.Invoke(saved.Rate);
        };
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var label = new TextBlock { Text = "Reads per second", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(value);
        row.Children.Add(Rate);
        row.ToolTip = ToolTipText;
        Children.Add(row);
    }

    public const string ToolTipText =
        "How often the game picture is read. 15 is the default. Higher catches short flashes and the ends of countdowns "
        + "sooner but uses more CPU; lower saves CPU and reacts later. Applies at once.";

    internal Slider Rate { get; }

    private static string Text(double fps) => string.Create(CultureInfo.InvariantCulture, $"{fps:0} fps");
}
