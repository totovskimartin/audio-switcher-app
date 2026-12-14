using System.IO;
using System.Text.Json;

namespace AudioSwitch.Settings;

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; }
    public bool ShowPopup { get; set; } = true;
    public int PopupDurationMs { get; set; } = 1400;
    public uint HotkeyModifiers { get; set; } = Input.HotkeyDescriptor.DefaultModifiers;
    public uint HotkeyVirtualKey { get; set; } = Input.HotkeyDescriptor.DefaultVirtualKey;
    public List<string> ExcludedDeviceIds { get; set; } = [];
    public bool HasShownWelcome { get; set; }

    public bool IsExcluded(string id) =>
        ExcludedDeviceIds.Any(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));

    public void SetExcluded(string id, bool excluded)
    {
        ExcludedDeviceIds.RemoveAll(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        if (excluded)
            ExcludedDeviceIds.Add(id);
    }

    public void Repair()
    {
        PopupDurationMs = Math.Clamp(PopupDurationMs == 0 ? 1400 : PopupDurationMs, 600, 3000);
        if (HotkeyVirtualKey == 0 || !Input.HotkeyDescriptor.IsValid(HotkeyModifiers, HotkeyVirtualKey))
        {
            HotkeyModifiers = Input.HotkeyDescriptor.DefaultModifiers;
            HotkeyVirtualKey = Input.HotkeyDescriptor.DefaultVirtualKey;
        }

        ExcludedDeviceIds = (ExcludedDeviceIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AppSettings Current { get; private set; }

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AudioSwitch",
        "settings.json");

    private SettingsStore(AppSettings current) => Current = current;

    public static SettingsStore Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
                settings.Repair();
                return new SettingsStore(settings);
            }
        }
        catch
        {
            // A damaged settings file should not stop the tray app from starting.
        }

        var fresh = new AppSettings();
        fresh.Repair();
        return new SettingsStore(fresh);
    }

    public void Save()
    {
        Current.Repair();
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Current, JsonOptions));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
