using System.Runtime.InteropServices;
using OpalShell.Platform;
using Windows.Graphics.DirectX;
using Windows.UI.Composition;
using WinRT;

namespace OpalShell.App;

/// <summary>Copies icon pixels into GPU surfaces the compositor can draw.</summary>
sealed unsafe class SurfaceFactory : IDisposable
{
    readonly CompositionGraphicsDevice graphics;
    readonly nint device, context;

    static Task<(nint Device, nint Context)>? early;

    /// <summary>Makes the first one's connection to the graphics card, which is slow, while the program is still starting.</summary>
    public static void Prepare() => early = Task.Run(Connect);

    static (nint Device, nint Context) Connect()
    {
        const uint bgra = 0x20;
        int hr = D3D11CreateDevice(0, 1, 0, bgra, 0, 0, 7, out nint device, out _, out nint context);
        if (hr < 0) hr = D3D11CreateDevice(0, 5, 0, bgra, 0, 0, 7, out device, out _, out context); // WARP: no usable graphics card
        Marshal.ThrowExceptionForHR(hr);
        return (device, context);
    }

    public SurfaceFactory(Compositor compositor)
    {
        (device, context) = Interlocked.Exchange(ref early, null) is { } ready ? ready.GetAwaiter().GetResult() : Connect();
        Marshal.ThrowExceptionForHR(compositor.As<ICompositorInterop>().CreateGraphicsDevice(device, out nint raw));
        graphics = CompositionGraphicsDevice.FromAbi(raw);
        Marshal.Release(raw);
    }

    public CompositionDrawingSurface Create(IconImage image)
    {
        var surface = graphics.CreateDrawingSurface(new(image.Width, image.Height), DirectXPixelFormat.B8G8R8A8UIntNormalized, DirectXAlphaMode.Premultiplied);
        var interop = surface.As<ICompositionDrawingSurfaceInterop>();
        Guid iid = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C"); // ID3D11Texture2D
        Marshal.ThrowExceptionForHR(interop.BeginDraw(0, iid, out nint texture, out POINT at));
        try
        {
            // The texture is an atlas shared with other surfaces: write only our part.
            var box = new Box { Left = (uint)at.X, Top = (uint)at.Y, Right = (uint)(at.X + image.Width), Bottom = (uint)(at.Y + image.Height), Back = 1 };
            fixed (byte* pixels = image.Pixels)
            {
                // ID3D11DeviceContext::UpdateSubresource is entry 48 of its function table.
                var update = (delegate* unmanaged[Stdcall]<nint, nint, uint, Box*, void*, uint, uint, void>)(*(void***)context)[48];
                update(context, texture, 0, &box, pixels, (uint)image.Width * 4, 0);
            }
        }
        finally
        {
            Marshal.Release(texture);
            Marshal.ThrowExceptionForHR(interop.EndDraw());
        }
        return surface;
    }

    public void Dispose() { graphics.Dispose(); Marshal.Release(context); Marshal.Release(device); }

    [StructLayout(LayoutKind.Sequential)] struct Box { public uint Left, Top, Front, Right, Bottom, Back; }

    [ComImport, Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorInterop
    {
        [PreserveSig] int CreateCompositionSurfaceForHandle(nint swapChain, out nint result);
        [PreserveSig] int CreateCompositionSurfaceForSwapChain(nint swapChain, out nint result);
        [PreserveSig] int CreateGraphicsDevice(nint renderingDevice, out nint result);
    }

    [ComImport, Guid("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositionDrawingSurfaceInterop
    {
        [PreserveSig] int BeginDraw(nint updateRect, in Guid iid, out nint updateObject, out POINT offset);
        [PreserveSig] int EndDraw();
    }

    [DllImport("d3d11")]
    static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, nint levels, uint count, uint sdk, out nint device, out int level, out nint context);
}
