using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// A see-through window on which the picture of another window flies into the Dock or out of it. The
/// picture is cut into strips that lie across the way. Windows' compositor moves and bends them, so nothing is drawn meanwhile.
/// </summary>
sealed class GenieLayer : IDisposable
{
    const string ClassName = "OpalShell.Genie";
    const int Strips = 100; // more are not smoother, but cost frames on large screens
    static readonly TimeSpan duration = TimeSpan.FromMilliseconds(420);
    static readonly WndProc proc = (h, m, w, l) => m == 0x84 ? -1 : DefWindowProcW(h, m, w, l); // WM_NCHITTEST: the pointer goes through it
    static bool registered;

    readonly nint hwnd;
    public nint Handle => hwnd;
    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly SurfaceFactory surfaces;
    readonly ContainerVisual root, picture;
    readonly CompositionPropertySet way; // the numbers that the strips follow
    readonly SpriteVisual[] strips = new SpriteVisual[Strips];
    readonly DispatcherQueueTimer late;
    CompositionDrawingSurface? sheet;
    TaskCompletionSource? flying;

    public GenieLayer()
    {
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            if (RegisterClassExW(new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName }) == 0) throw new Win32Exception();
            registered = true;
        }
        const uint layered = 0x80000, transparent = 0x20;
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP | layered | transparent, ClassName, "", WS_POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        WindowPicture.Animate(hwnd, false);
        target = compositor.CreateTarget(hwnd);
        surfaces = new(compositor);
        target.Root = root = compositor.CreateContainerVisual();
        root.Children.InsertAtTop(picture = compositor.CreateContainerVisual());
        way = compositor.CreatePropertySet();
        // The names are those of GeniePath. "bend" and "slide" go from 0, in place, to 1, in the icon.
        foreach (string name in (string[])["bend", "slide", "left", "right", "top", "mouthLeft", "mouthRight", "end"]) way.InsertScalar(name, 0);
        for (int i = 0; i <= Strips; i++) foreach (string name in (string[])["rest", "rows", "along", "narrow"]) way.InsertScalar($"{name}{i}", name == "rows" ? 1 : 0);

        // Made once: for the next window, new numbers are enough.
        for (int i = 0; i <= Strips; i++)
        {
            Follow(way, $"along{i}", $"Min(way.rest{i} + way.slide * (way.end - way.top), way.end)");
            string part = $"Clamp((way.along{i} - way.top) / (way.end - way.top), 0, 1)";
            Follow(way, $"narrow{i}", $"way.bend * {part} * {part} * (3 - 2 * {part})");
        }
        for (int i = 0; i < Strips; i++)
        {
            SpriteVisual strip = strips[i] = compositor.CreateSpriteVisual();
            strip.BorderMode = CompositionBorderMode.Soft; // smooth slanted edges
            picture.Children.InsertAtBottom(strip);
            // The matrix that makes a rectangle into a trapezoid, from this strip's first row to that of the next one.
            string left = Left(i), nextLeft = Left(i + 1), width = Width(i), ratio = $"({width} / {Width(i + 1)})";
            Follow(strip, "TransformMatrix", $"Matrix4x4({width} / strip.Size.X, 0, 0, 0, " +
                $"({nextLeft} * {ratio} - {left}) / way.rows{i}, (way.along{i + 1} * {ratio} - way.along{i}) / way.rows{i}, 0, ({ratio} - 1) / way.rows{i}, " +
                $"0, 0, 1, 0, {left}, way.along{i}, 0, 1)");
        }
        late = DispatcherQueue.GetForCurrentThread().CreateTimer();
        late.Interval = duration + TimeSpan.FromMilliseconds(300);
        late.IsRepeating = false;
        late.Tick += (_, _) => Finish(); // Windows doesn't move anything while the screen is off

        static string Left(int i) => $"Lerp(way.left, way.mouthLeft, way.narrow{i})";
        static string Width(int i) => $"Lerp(way.right - way.left, way.mouthRight - way.mouthLeft, way.narrow{i})";

        void Follow(CompositionObject what, string property, string formula)
        {
            var rule = compositor.CreateExpressionAnimation(formula);
            rule.SetReferenceParameter("way", way);
            if (what is SpriteVisual) rule.SetReferenceParameter("strip", what);
            what.StartAnimation(property, rule);
        }
    }

    /// <summary>Shows the picture, in its place or in the icon.</summary>
    /// <param name="image">Its rows go toward the dock: see WindowPixels.Turn.</param>
    /// <param name="window">Its place on the screen.</param>
    /// <param name="secret">Ready, but not seen until Reveal.</param>
    public void Show(IconImage image, Box window, GenieIcon icon, bool away, bool secret = false)
    {
        WindowPicture.Cloak(hwnd, secret);
        Box area = GeniePath.Area(window, icon.Place, icon.Screen);
        GeniePath path = GeniePath.Create(window, icon.Place, area, icon.Side);
        root.Size = new(area.Width, area.Height);
        picture.TransformMatrix = icon.Side switch // from across and along to left and down
        {
            DockPosition.Left => new(0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1),
            DockPosition.Right => new(0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1),
            _ => Matrix4x4.Identity,
        };
        foreach (string name in (string[])["bend", "slide"]) { way.StopAnimation(name); way.InsertScalar(name, away ? 1 : 0); }
        foreach (var (name, value) in ((string, int)[])[("left", path.Left), ("right", path.Right), ("top", path.Top), ("end", path.End), ("mouthLeft", path.MouthLeft), ("mouthRight", path.MouthRight)]) way.InsertScalar(name, value);
        Free();
        sheet = surfaces.Create(image);
        for (int i = 0; i <= Strips; i++) way.InsertScalar($"rest{i}", path.Top + Row(i));
        for (int i = 0; i < Strips; i++)
        {
            int first = Row(i), rows = Row(i + 1) - first;
            CompositionSurfaceBrush part = compositor.CreateSurfaceBrush(sheet);
            (part.Stretch, part.HorizontalAlignmentRatio, part.VerticalAlignmentRatio, part.Offset) = (CompositionStretch.None, 0, 0, new(0, -first));
            strips[i].Brush = part;
            strips[i].Size = new(image.Width, rows + (i < Strips - 1 ? 1 : 0)); // over the first row of the next strip, or a line would show between them
            way.InsertScalar($"rows{i}", Math.Max(1, rows));
        }
        SetWindowPos(hwnd, icon.Dock, area.X, area.Y, area.Width, area.Height, SWP_NOACTIVATE | 0x40); // below the dock; SWP_SHOWWINDOW

        int Row(int i) => (int)((long)image.Height * i / Strips);
    }

    public void Reveal() => WindowPicture.Cloak(hwnd, false);

    /// <summary>Moves the picture into the icon, or out of it. Ends early with Finish.</summary>
    public Task Fly(bool away)
    {
        Finish();
        var done = flying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        // The sides bend first, and then the window slides along them. The way back is the same, backward.
        Move("bend", 0, 0.55f, new(0.35f, 0), new(0.35f, 1));
        Move("slide", 0.18f, 1, new(0.45f, 0), new(0.75f, 0.75f));
        batch.Completed += (_, _) => { if (flying == done) Finish(); };
        batch.End();
        late.Start();
        return done.Task;

        void Move(string name, float from, float to, Vector2 one, Vector2 two)
        {
            float start = away ? 0 : 1, end = 1 - start;
            if (!away) (from, to, one, two) = (1 - to, 1 - from, Vector2.One - two, Vector2.One - one);
            var move = compositor.CreateScalarKeyFrameAnimation();
            var still = compositor.CreateLinearEasingFunction();
            move.InsertKeyFrame(0, start);
            if (from > 0) move.InsertKeyFrame(from, start, still);
            move.InsertKeyFrame(to, end, compositor.CreateCubicBezierEasingFunction(one, two));
            if (to < 1) move.InsertKeyFrame(1, end, still);
            move.Duration = duration;
            way.StartAnimation(name, move);
        }
    }

    public void Finish()
    {
        late.Stop();
        TaskCompletionSource? done = flying;
        flying = null;
        done?.TrySetResult();
    }

    public void Hide()
    {
        ShowWindow(hwnd, SW_HIDE);
        Free();
    }

    /// <summary>Gives the picture's memory back.</summary>
    void Free()
    {
        foreach (SpriteVisual strip in strips)
        {
            CompositionBrush? old = strip.Brush;
            strip.Brush = null;
            old?.Dispose();
        }
        sheet?.Dispose();
        sheet = null;
    }

    public void Dispose()
    {
        Finish();
        Free();
        target.Dispose();
        surfaces.Dispose();
        compositor.Dispose();
        DestroyWindow(hwnd);
    }
}
