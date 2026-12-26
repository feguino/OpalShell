using System.Numerics;
using System.Runtime.InteropServices;
using OpalShell.Core;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace OpalShell.App;

/// <summary>What everything drawn by the Windows compositor has in common.</summary>
static class Visuals
{
    public static DesktopWindowTarget CreateTarget(this Compositor compositor, nint hwnd)
    {
        Marshal.ThrowExceptionForHR(compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(hwnd, false, out nint raw));
        var target = DesktopWindowTarget.FromAbi(raw);
        Marshal.Release(raw);
        return target;
    }

    public static CompositionColorBrush Paint(this Compositor compositor, Argb colour) => compositor.CreateColorBrush(ToColor(colour));

    /// <param name="down">From top to bottom instead of left to right.</param>
    public static CompositionLinearGradientBrush Gradient(this Compositor compositor, IReadOnlyList<Argb> colours, bool down = false)
    {
        var b = compositor.CreateLinearGradientBrush();
        if (down) b.EndPoint = new(0, 1);
        for (int i = 0; i < colours.Count; i++)
            b.ColorStops.Add(compositor.CreateColorGradientStop(colours.Count == 1 ? 0 : i / (colours.Count - 1f), ToColor(colours[i])));
        return b;
    }

    public static RectangleClip Rounded(this Compositor compositor, Vector2 size, float radius)
    {
        var corner = new Vector2(radius);
        return compositor.CreateRectangleClip(0, 0, size.X, size.Y, corner, corner, corner, corner);
    }

    /// <summary>Quick at first, then slowing down.</summary>
    public static CompositionEasingFunction Ease(this Compositor compositor) => compositor.CreateCubicBezierEasingFunction(new(0.2f, 0.7f), new(0.3f, 1));

    public static Color ToColor(Argb c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop { [PreserveSig] int CreateDesktopWindowTarget(nint hwnd, bool topmost, out nint target); }
}
