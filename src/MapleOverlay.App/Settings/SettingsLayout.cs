using System.Windows;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The settings window's size class, set on the window and inherited by everything in it, so a style or a view can have a
/// compact and a roomy form and follow the window as it is resized. The themes' styles react to it (Better dark shows the
/// brand name and breadcrumb only when roomy); the pages' own layouts do not yet.
/// </summary>
public static class SettingsLayout
{
    /// <summary>Wide and tall enough for the roomy form (device-independent units).</summary>
    public const double RoomyWidth = 1000;

    public const double RoomyHeight = 640;

    public static readonly DependencyProperty IsRoomyProperty = DependencyProperty.RegisterAttached(
        "IsRoomy", typeof(bool), typeof(SettingsLayout),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsRoomy(DependencyObject element) => (bool)element.GetValue(IsRoomyProperty);

    public static void SetIsRoomy(DependencyObject element, bool value) => element.SetValue(IsRoomyProperty, value);

    /// <summary>Whether a window of this size gets the roomy form.</summary>
    public static bool IsRoomyAt(double width, double height) => width >= RoomyWidth && height >= RoomyHeight;
}
