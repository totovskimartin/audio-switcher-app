using System.IO;
using System.Text.Json;

namespace AudioSwitch.Settings;

public sealed class OutputLevel
{
    public float Volume { get; set; }
    public bool Muted { get; set; }
}

public sealed class DeviceShortcut
{
    public string DeviceId { get; set; } = "";
    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }
}

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; }
    public bool ShowPopup { get; set; } = true;
    public int PopupDurationMs { get; set; } = 1400;
    public uint HotkeyModifiers { get; set; } = Input.HotkeyDescriptor.DefaultModifiers;
    public uint HotkeyVirtualKey { get; set; } = Input.HotkeyDescriptor.DefaultVirtualKey;
    public uint SwapModifiers { get; set; } = Input.HotkeyDescriptor.DefaultModifiers;
    public uint SwapVirtualKey { get; set; } = 0x7A;
    public uint MuteModifiers { get; set; } = Input.HotkeyDescriptor.DefaultModifiers;
    public uint MuteVirtualKey { get; set; } = 0x79;
    public uint InputModifiers { get; set; } = Input.HotkeyDescriptor.DefaultModifiers;
    public uint InputVirtualKey { get; set; } = 0x78;
    public string? PreviousDeviceId { get; set; }
    public string? AutoSwitchDeviceId { get; set; }
    public string? AutoSwitchFallbackId { get; set; }
    public string? AutoSwitchFallbackInputId { get; set; }
    public Dictionary<string, OutputLevel> OutputLevels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DeviceShortcut> DeviceShortcuts { get; set; } = [];
    public List<string> ExcludedDeviceIds { get; set; } = [];
    public List<string> ExcludedInputIds { get; set; } = [];
    public bool HasShownWelcome { get; set; }

    public bool IsExcluded(string id) =>
        ExcludedDeviceIds.Any(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));

    public void SetExcluded(string id, bool excluded)
    {
        ExcludedDeviceIds.RemoveAll(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        if (excluded)
            ExcludedDeviceIds.Add(id);
    }

    public bool IsInputExcluded(string id) =>
        ExcludedInputIds.Any(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));

    public void SetInputExcluded(string id, bool excluded)
    {
        ExcludedInputIds.RemoveAll(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        if (excluded)
            ExcludedInputIds.Add(id);
    }

    public void Repair()
    {
        PopupDurationMs = Math.Clamp(PopupDurationMs == 0 ? 1400 : PopupDurationMs, 600, 3000);
        if (HotkeyVirtualKey == 0 || !Input.HotkeyDescriptor.IsValid(HotkeyModifiers, HotkeyVirtualKey))
        {
            HotkeyModifiers = Input.HotkeyDescriptor.DefaultModifiers;
            HotkeyVirtualKey = Input.HotkeyDescriptor.DefaultVirtualKey;
        }

        if (SwapVirtualKey != 0 && !Input.HotkeyDescriptor.IsValid(SwapModifiers, SwapVirtualKey))
        {
            SwapModifiers = 0;
            SwapVirtualKey = 0;
        }

        if (MuteVirtualKey != 0 && !Input.HotkeyDescriptor.IsValid(MuteModifiers, MuteVirtualKey))
        {
            MuteModifiers = 0;
            MuteVirtualKey = 0;
        }

        if (InputVirtualKey != 0 && !Input.HotkeyDescriptor.IsValid(InputModifiers, InputVirtualKey))
        {
            InputModifiers = 0;
            InputVirtualKey = 0;
        }

        ExcludedDeviceIds = DistinctIds(ExcludedDeviceIds);
        ExcludedInputIds = DistinctIds(ExcludedInputIds);
        OutputLevels ??= new Dictionary<string, OutputLevel>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in OutputLevels.ToList())
        {
            if (pair.Value is null || string.IsNullOrWhiteSpace(pair.Key))
            {
                OutputLevels.Remove(pair.Key);
                continue;
            }

            pair.Value.Volume = Math.Clamp(pair.Value.Volume, 0f, 1f);
        }

        var seenCombos = new HashSet<string>(StringComparer.Ordinal);
        void Reserve(uint modifiers, uint virtualKey)
        {
            if (virtualKey != 0)
                seenCombos.Add(modifiers + ":" + virtualKey);
        }

        Reserve(HotkeyModifiers, HotkeyVirtualKey);
        Reserve(SwapModifiers, SwapVirtualKey);
        Reserve(MuteModifiers, MuteVirtualKey);
        Reserve(InputModifiers, InputVirtualKey);
        DeviceShortcuts = (DeviceShortcuts ?? [])
            .Where(shortcut => !string.IsNullOrWhiteSpace(shortcut.DeviceId)
                && Input.HotkeyDescriptor.IsValid(shortcut.Modifiers, shortcut.VirtualKey)
                && seenCombos.Add(shortcut.Modifiers + ":" + shortcut.VirtualKey))
            .GroupBy(shortcut => shortcut.DeviceId, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    private static List<string> DistinctIds(List<string>? ids) =>
        (ids ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public OutputLevel? LevelFor(string id)
    {
        if (OutputLevels is null)
            return null;
        foreach (var pair in OutputLevels)
        {
            if (string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase))
                return pair.Value;
        }

        return null;
    }

    public bool RememberLevel(string id, float volume, bool muted)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        volume = Math.Clamp(volume, 0f, 1f);
        OutputLevels ??= new Dictionary<string, OutputLevel>(StringComparer.OrdinalIgnoreCase);
        var existing = LevelFor(id);
        if (existing is not null && existing.Muted == muted && Math.Abs(existing.Volume - volume) < 0.004f)
            return false;

        var key = OutputLevels.Keys.FirstOrDefault(candidate => string.Equals(candidate, id, StringComparison.OrdinalIgnoreCase)) ?? id;
        OutputLevels[key] = new OutputLevel { Volume = volume, Muted = muted };
        return true;
    }

    public DeviceShortcut? ShortcutFor(string id) =>
        DeviceShortcuts.FirstOrDefault(shortcut => string.Equals(shortcut.DeviceId, id, StringComparison.OrdinalIgnoreCase));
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
