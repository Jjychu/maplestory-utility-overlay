namespace MapleOverlay.Core;

/// <summary>One of a module's overlay widgets, moved and resized on its own.</summary>
/// <param name="Id">Unique within the module and lasting: its place on screen is saved under it.</param>
/// <param name="View">A WPF <c>UIElement</c>; the same instance for as long as the widget exists.</param>
public sealed record ModuleWidget(string Id, string DisplayName, object View);

/// <summary>
/// Implemented by a module with a widget per thing it tracks, in place of <see cref="IFeatureModule.CreateWidget"/>.
/// </summary>
public interface IMultiWidgetModule
{
    IReadOnlyList<ModuleWidget> Widgets { get; }

    /// <summary>Raised on the UI thread when <see cref="Widgets"/> gained or lost one, or one was renamed.</summary>
    event EventHandler? WidgetsChanged;
}

/// <summary>
/// Implemented by a module whose widgets hide themselves or can be empty, so that they can still be seen, moved and
/// resized in edit layout.
/// </summary>
public interface ILayoutPreview
{
    /// <summary>
    /// Called on the UI thread when edit layout opens (true) and closes (false), also while the module is stopped. While
    /// on, every widget shows sample content, whatever it would show otherwise; nothing else about the module changes.
    /// </summary>
    void SetLayoutPreview(bool on);
}
