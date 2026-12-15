// Licensed under the repository's Business Source License 1.1. See LICENSE.

using System;
using Avalonia.Controls;

namespace Kirin_Tool.UI;

/// <summary>
/// Clamp a window to the screen it opens on. Every window in this app uses
/// SystemDecorations="BorderOnly" (custom caption or in-content buttons), so a window taller or
/// wider than the working area loses its close/cancel row off-screen and the only way out is the
/// window manager shortcut (Alt+F4). The XAML sizes are the desktop defaults; on a small screen
/// or a tall scale factor they are clamped here, and the content layouts keep their button row
/// pinned below a scrollable body.
/// </summary>
public static class WindowFit
{
    /// <summary>Clamp the window each time it is opened (also covers a move to a smaller monitor).</summary>
    public static void Attach(Window window) => window.Opened += (_, _) => Constrain(window);

    public static void Constrain(Window window)
    {
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        if (screen is null) return;

        double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
        double availW = screen.WorkingArea.Width / scale;
        double availH = screen.WorkingArea.Height / scale;
        if (availW <= 0 || availH <= 0) return;

        double maxW = Math.Max(320, availW);
        double maxH = Math.Max(240, availH);
        window.MaxWidth = double.IsNaN(window.MaxWidth) || double.IsInfinity(window.MaxWidth)
            ? maxW
            : Math.Min(window.MaxWidth, maxW);
        window.MaxHeight = double.IsNaN(window.MaxHeight) || double.IsInfinity(window.MaxHeight)
            ? maxH
            : Math.Min(window.MaxHeight, maxH);

        // A Min* larger than the available screen would keep the window past the edge.
        if (window.MinWidth > window.MaxWidth) window.MinWidth = window.MaxWidth;
        if (window.MinHeight > window.MaxHeight) window.MinHeight = window.MaxHeight;

        if (!double.IsNaN(window.Width) && window.Width > window.MaxWidth)
            window.Width = window.MaxWidth;
        if (!double.IsNaN(window.Height) && window.Height > window.MaxHeight)
            window.Height = window.MaxHeight;
    }
}
