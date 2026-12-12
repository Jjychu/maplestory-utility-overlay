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

        DontAskAgain = new CheckBox { Content = "Don't ask again for this resolution", Margin = new Thickness(0, 14, 0, 0) };
        Yes = Button("Yes", isDefault: true, isCancel: false);
        Yes.Click += (_, _) =>
        {
            _calibrate = true;
            Close();
        };
        No = Button("No", isDefault: false, isCancel: true);
        No.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                DontAskAgain,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 14, 0, 0),
                    Children = { Yes, No },
                },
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

    private static Button Button(string text, bool isDefault, bool isCancel) => new()
    {
        Content = text,
        MinWidth = 80,
        Padding = new Thickness(10, 3, 10, 3),
        Margin = new Thickness(8, 0, 0, 0),
        IsDefault = isDefault,
        IsCancel = isCancel,
    };
}
