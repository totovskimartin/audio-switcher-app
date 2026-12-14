using System.Windows.Forms;
using Microsoft.Win32;

namespace AudioSwitch.Shell;

internal sealed class TrayIconHost : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly System.Drawing.Icon _image;

    public event Action? MouseDown;
    public event Action? MouseUp;

    public TrayIconHost()
    {
        _image = LoadIcon();
        _icon = new NotifyIcon
        {
            Icon = _image,
            Text = "AudioSwitch",
            Visible = true
        };
        _icon.MouseDown += (_, args) =>
        {
            if (IsClick(args.Button))
                MouseDown?.Invoke();
        };
        _icon.MouseUp += (_, args) =>
        {
            if (IsClick(args.Button))
                MouseUp?.Invoke();
        };
        Promote();
    }

    public void Promote()
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", writable: true);
            if (root is null)
                return;

            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
                return;

            foreach (var name in root.GetSubKeyNames())
            {
                using var icon = root.OpenSubKey(name, writable: true);
                var path = icon?.GetValue("ExecutablePath") as string;
                if (icon is null || !string.Equals(path, exe, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (icon.GetValue("IsPromoted") is int promoted && promoted == 1)
                    continue;

                icon.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                _icon.Visible = false;
                _icon.Visible = true;
            }
        }
        catch
        {
            // The tray icon still works from the overflow if Windows will not promote it.
        }
    }

    public void SetTooltip(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            text = "AudioSwitch";
        if (text.Length > 127)
            text = text[..127];
        _icon.Text = text;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }

    private static bool IsClick(MouseButtons button) =>
        button is MouseButtons.Left or MouseButtons.Right;

    private static System.Drawing.Icon LoadIcon()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(path))
            {
                var extracted = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (extracted is not null)
                    return extracted;
            }
        }
        catch
        {
            // The process icon is unavailable in some hosts; the stock icon keeps the tray visible.
        }

        return (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
    }
}
