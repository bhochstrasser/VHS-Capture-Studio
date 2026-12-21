using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Studio;

// Keep this HWND in the same visual tree through resizing and full screen.
// A disabled parent keeps keyboard focus and pointer handling with WPF.
public sealed class VideoHost : HwndHost
{
    [DllImport("user32.dll", EntryPoint="CreateWindowExW", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern IntPtr CreateChild(int ex, string cls, string caption, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        const int child = 0x40000000, visible = 0x10000000, clipChildren = 0x02000000,
            clipSiblings = 0x04000000, disabled = 0x08000000, blackRect = 4;
        IntPtr handle = CreateChild(0, "STATIC", "", child | visible | clipChildren | clipSiblings | disabled | blackRect,
            0,0,1,1,hwndParent.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new HandleRef(this,handle);
    }

    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);
}
