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
