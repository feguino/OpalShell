using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>A Windows tooltip that says something about the part of a window the pointer is on.</summary>
public sealed class HintWindow : IDisposable
{
    readonly nint owner, tip;
    string shown = "";
    bool? dark; // like the theme

    public HintWindow(nint owner)
    {
        this.owner = owner;
        InitCommonControlsEx(new Classes { Size = 8, Which = 4 }); // ICC_BAR_CLASSES
        tip = CreateWindowExW(WS_EX_TOPMOST | WS_EX_NOACTIVATE, "tooltips_class32", "", WS_POPUP | 0x3, 0, 0, 0, 0, owner, 0, 0, 0); // TTS_ALWAYSTIP, TTS_NOPREFIX
        SendMessageW(tip, 0x418, 0, 400); // TTM_SETMAXTIPWIDTH: allows several lines
        Send(0x432, "", default); // TTM_ADDTOOLW
    }

    /// <param name="area">In the owner's window: Windows waits a moment while the pointer rests there.</param>
    /// <param name="text">Or "" for none.</param>
    public void Set(string text, Box area)
    {
        if (text == shown) return;
        shown = text;
        if (text != "" && dark != (dark = Menus.Look().IsDark)) SetWindowTheme(tip, dark == true ? "DarkMode_Explorer" : "Explorer", null);
        SendMessageW(tip, 0x41C, 0, 0); // TTM_POP
        Send(0x439, text, area); // TTM_UPDATETIPTEXTW
        Send(0x434, text, area); // TTM_NEWTOOLRECTW
    }

    unsafe void Send(uint message, string text, Box area)
    {
        fixed (char* letters = text)
        {
            var tool = new Tool { Size = sizeof(Tool), Flags = 0x10u | (Words.RightToLeft ? 2u : 0), Owner = owner, Id = 1, Text = (nint)letters, Area = new RECT { Left = area.X, Top = area.Y, Right = area.Right, Bottom = area.Bottom } }; // TTF_SUBCLASS, TTF_RTLREADING
            SendMessageW(tip, message, 0, (nint)(&tool));
        }
    }

    public void Dispose() => DestroyWindow(tip);

    [StructLayout(LayoutKind.Sequential)] struct Classes { public int Size, Which; }
    [StructLayout(LayoutKind.Sequential)] struct Tool { public int Size; public uint Flags; public nint Owner, Id; public RECT Area; public nint Instance, Text, Data; } // as Windows XP knew it, which every version accepts

    [DllImport("uxtheme", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(nint h, string name, string? parts);
    [DllImport("comctl32")] static extern bool InitCommonControlsEx(in Classes classes);
    [DllImport("user32")] static extern nint SendMessageW(nint h, uint m, nint w, nint l);
}
