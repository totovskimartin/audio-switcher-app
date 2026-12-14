using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AudioSwitch.Ui;

internal static class ThemeBrushes
{
    public static void Apply(Application application)
    {
        var accent = ReadAccent();
        application.Resources["AccentBrush"] = Brush(accent);
        application.Resources["AccentTextBrush"] = Brush(ForText(accent));
        application.Resources["AccentSoftBrush"] = Brush(Color.FromArgb(0x2E, accent.R, accent.G, accent.B));
        application.Resources["AccentSoftHoverBrush"] = Brush(Color.FromArgb(0x48, accent.R, accent.G, accent.B));
    }

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color ReadAccent()
    {
        var fallback = Color.FromRgb(0x6D, 0x9B, 0xFF);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr)
            {
                var color = Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16));
                if (IsUsable(color))
                    return color;
            }
        }
        catch
        {
            // A missing or unreadable accent color falls back to the app blue.
        }

        return fallback;
    }

    private static bool IsUsable(Color color)
    {
        var max = Math.Max(color.R, Math.Max(color.G, color.B));
        var min = Math.Min(color.R, Math.Min(color.G, color.B));
        var saturation = max == 0 ? 0 : (max - min) / (double)max;
        var luminance = Luminance(color);
        return saturation > 0.18 && luminance is > 0.28 and < 0.9;
    }

    private static Color ForText(Color color)
    {
        if (Luminance(color) >= 0.55)
            return color;

        return Color.FromRgb(
            (byte)(color.R + (255 - color.R) * 0.38),
            (byte)(color.G + (255 - color.G) * 0.38),
            (byte)(color.B + (255 - color.B) * 0.38));
    }

    private static double Luminance(Color color) =>
        (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
}
