using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.App.Calibration;

/// <summary>What the player answered to the calibration prompt.</summary>
/// <param name="Calibrate">Open the wizard now.</param>
/// <param name="DontAskAgain">Don't ask at this client size again.</param>
internal sealed record CalibrationPromptAnswer(bool Calibrate, bool DontAskAgain);

/// <summary>
/// The "calibrate now?" question with its "Don't ask again for this resolution" box. A topmost window, so it is
/// in front of the game and the overlay like the app's message boxes.
/// </summary>
internal sealed class CalibrationPromptDialog : Window
{
    private bool _calibrate;

    public CalibrationPromptDialog(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Title = "MapleOverlay calibration";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        Theme.DarkTheme.Apply(this);

        DontAskAgain = new CheckBox { Content = "Don't ask again for this resolution", Margin = new Thickness(0, 14, 0, 0) };
        DontAskAgain.SetResourceReference(StyleProperty, "Switch");
        DontAskAgain.HorizontalAlignment = HorizontalAlignment.Left;
        Yes = Theme.AppDialog.Button("Calibrate", "Primary");
        Yes.IsDefault = true;
        Yes.Click += (_, _) =>
        {
            _calibrate = true;
            Close();
        };
        No = Theme.AppDialog.Button("Not now", null);
        No.IsCancel = true;
        No.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                DontAskAgain,
                Theme.AppDialog.Buttons(No, Yes),
            },
        };
        ContentRendered += (_, _) => Activate();
    }

    internal CheckBox DontAskAgain { get; }

    internal Button Yes { get; }

    internal Button No { get; }

    /// <summary>The answer so far; closing the window any other way counts as "No".</summary>
    internal CalibrationPromptAnswer Answer => new(_calibrate, DontAskAgain.IsChecked == true);

    /// <summary>Shows the question (blocking) and returns the answer.</summary>
    public static CalibrationPromptAnswer Ask(string message)
    {
        var dialog = new CalibrationPromptDialog(message);
        dialog.ShowDialog();
        return dialog.Answer;
    }
}
