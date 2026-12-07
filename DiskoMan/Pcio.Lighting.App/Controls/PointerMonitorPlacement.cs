using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Pcio.Lighting.App.Controls;

public static class PointerMonitorPlacement
{
    public static void Configure(Window window, bool fillWorkArea = false)
    {
        var workArea = CursorWorkArea();
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Loaded += (_, _) => Place(window, workArea, fillWorkArea);
    }

    public static Rect CursorWorkArea()
    {
        if (!GetCursorPos(out var cursor)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var monitor = MonitorFromPoint(cursor, 2);
        if (monitor == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var area = info.WorkArea;
        return new Rect(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
    }

    private static void Place(Window window, Rect workArea, bool fillWorkArea)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out var current)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var bounds = CalculateBounds(workArea, new Size(current.Right - current.Left, current.Bottom - current.Top), fillWorkArea);
        if (!SetWindowPos(handle, IntPtr.Zero, (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height, 0x0014))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static Rect CalculateBounds(Rect workArea, Size windowSize, bool fillWorkArea)
    {
        var width = fillWorkArea ? workArea.Width : Math.Min(windowSize.Width, workArea.Width);
        var height = fillWorkArea ? workArea.Height : Math.Min(windowSize.Height, workArea.Height);
        return new Rect(workArea.X + Math.Floor((workArea.Width - width) / 2), workArea.Y + Math.Floor((workArea.Height - height) / 2), width, height);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, WorkArea; public uint Flags; }
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
