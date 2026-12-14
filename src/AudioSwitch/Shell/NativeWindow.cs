using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AudioSwitch.Shell;

internal static class NativeWindow
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTransparent = 0x00000020;
    private const int WsExAppWindow = 0x00040000;
    private const uint MonitorDefaultToNearest = 2;

    public static void ConfigureFloating(Window window, bool noActivate, bool clickThrough)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var style = GetExStyle(hwnd);
        style |= WsExToolWindow;
        style &= ~WsExAppWindow;
        if (noActivate) style |= WsExNoActivate;
        if (clickThrough) style |= WsExTransparent;
        SetExStyle(hwnd, style);
    }

    public static void PlaceBottomCenter(Window window)
    {
        var area = WorkArea(out _, out _, out _);
        var (width, height) = Measure(window);
        window.Left = area.Left + Math.Max(0, (area.Width - width) / 2);
        window.Top = area.Bottom - height - 24;
    }

    public static void PlaceAboveCursor(Window window)
    {
        var area = WorkArea(out var scale, out var cursorX, out var cursorY);
        var (width, height) = Measure(window);
        var left = cursorX / scale - width / 2;
        var top = cursorY / scale - height - 8;
        if (top < area.Top + 8)
            top = cursorY / scale + 12;
        window.Left = ClampTo(left, area.Left + 8, area.Right - width - 8, area.Left);
        window.Top = ClampTo(top, area.Top + 8, area.Bottom - height - 8, area.Top);
    }

    private static double ClampTo(double value, double min, double max, double fallback)
    {
        if (max < min)
            return fallback;
        return Math.Clamp(value, min, max);
    }

    private static (double Width, double Height) Measure(Window window)
    {
        if (window.IsLoaded)
        {
            window.UpdateLayout();
            if (window.ActualWidth > 1 && window.ActualHeight > 1)
                return (window.ActualWidth, window.ActualHeight);
        }

        window.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return (Math.Max(window.DesiredSize.Width, 1), Math.Max(window.DesiredSize.Height, 1));
    }

    private readonly record struct WorkRect(double Left, double Top, double Right, double Bottom)
    {
        public double Width => Right - Left;
    }

    private static WorkRect WorkArea(out double scale, out int cursorX, out int cursorY)
    {
        scale = 1;
        if (!GetCursorPos(out var point))
        {
            cursorX = 0;
            cursorY = 0;
            var primary = SystemParameters.WorkArea;
            return new WorkRect(primary.Left, primary.Top, primary.Right, primary.Bottom);
        }

        cursorX = point.X;
        cursorY = point.Y;
        var monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            var primary = SystemParameters.WorkArea;
            return new WorkRect(primary.Left, primary.Top, primary.Right, primary.Bottom);
        }

        uint dpiX = 96;
        if (GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi >= 96)
            dpiX = dpi;
        scale = dpiX / 96.0;
        return new WorkRect(
            info.Work.Left / scale,
            info.Work.Top / scale,
            info.Work.Right / scale,
            info.Work.Bottom / scale);
    }

    private static int GetExStyle(IntPtr hwnd) =>
        IntPtr.Size == 8
            ? unchecked((int)GetWindowLongPtr(hwnd, GwlExStyle).ToInt64())
            : GetWindowLong(hwnd, GwlExStyle);

    private static void SetExStyle(IntPtr hwnd, int style)
    {
        if (IntPtr.Size == 8)
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style));
        else
            SetWindowLong(hwnd, GwlExStyle, style);
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointNative point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(PointNative point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }
}
