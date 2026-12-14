using Microsoft.Win32;

namespace AudioSwitch.Settings;

internal static class StartupRegistration
{
    private const string ValueName = "AudioSwitch";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
            ?? throw new InvalidOperationException("Couldn't open the Windows startup key.");

        if (!enabled)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        var path = Environment.ProcessPath
            ?? throw new InvalidOperationException("Couldn't find AudioSwitch's path.");
        key.SetValue(ValueName, $"\"{path}\"");
    }
}
