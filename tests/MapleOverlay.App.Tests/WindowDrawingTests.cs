using System.Windows;
using System.Windows.Interop;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Tests;

public class WindowDrawingTests
{
    [Fact]
    public void Once_the_pc_woke_ordinary_windows_are_drawn_without_the_graphics_card() => StaThread.Run(() =>
    {
        var plain = Show(new Window());
        var overlay = Show(new Window { AllowsTransparency = true, WindowStyle = WindowStyle.None });
        try
        {
            Assert.Equal(RenderMode.Default, ModeOf(plain));

            WindowDrawing.OnWoke([plain, overlay]);

            Assert.True(WindowDrawing.Woke);
            Assert.Equal((RenderMode.SoftwareOnly, RenderMode.Default), (ModeOf(plain), ModeOf(overlay)));
        }
        finally
        {
            WindowDrawing.Forget();
            plain.Close();
            overlay.Close();
        }
    });

    private static Window Show(Window window)
    {
        (window.Width, window.Height, window.Left, window.Top) = (100, 100, -5000, -5000);
        (window.ShowActivated, window.ShowInTaskbar, window.WindowStartupLocation) = (false, false, WindowStartupLocation.Manual);
        window.Show();
        return window;
    }

    private static RenderMode ModeOf(Window window) => ((HwndSource)PresentationSource.FromVisual(window)!).CompositionTarget!.RenderMode;
}
