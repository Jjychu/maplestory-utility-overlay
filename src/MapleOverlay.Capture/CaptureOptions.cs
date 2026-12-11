namespace MapleOverlay.Capture;

/// <summary>Settings for finding and capturing the game window.</summary>
public sealed record CaptureOptions
{
    /// <summary>Default capture rate. High enough to see the skill-ready flash, low enough to stay cheap.</summary>
    public const double DefaultFramesPerSecond = 15;

    public const double MinFramesPerSecond = 0.5;

    public const double MaxFramesPerSecond = 60;

    /// <summary>
    /// Window class names of the game's main window. A window with one of these classes is preferred over a
    /// window that only matches by process name.
    /// </summary>
    public IReadOnlyList<string> WindowClassNames { get; init; } = ["MapleStoryClass"];

    /// <summary>Executable names (without ".exe") of the game process.</summary>
    public IReadOnlyList<string> ProcessNames { get; init; } = ["MapleStory"];

    /// <summary>How many frames per second to capture.</summary>
    public double FramesPerSecond { get; init; } = DefaultFramesPerSecond;

    /// <summary>How often to look for the game window and check whether it moved, resized, minimized or closed.</summary>
    public TimeSpan WindowPollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Throws if a value is out of range.</summary>
    public void Validate()
    {
        ValidateFramesPerSecond(FramesPerSecond);
        if (WindowPollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(WindowPollInterval), WindowPollInterval, "Must be positive.");
        }
        if (WindowClassNames.Count == 0 && ProcessNames.Count == 0)
        {
            throw new ArgumentException("At least one window class or process name is needed to find the game.");
        }
    }

    internal static void ValidateFramesPerSecond(double fps)
    {
        if (double.IsNaN(fps) || fps < MinFramesPerSecond || fps > MaxFramesPerSecond)
        {
            throw new ArgumentOutOfRangeException(
                nameof(FramesPerSecond), fps, $"Must be between {MinFramesPerSecond} and {MaxFramesPerSecond}.");
        }
    }
}
