using AudioSwitch.Settings;

namespace AudioSwitch.Input;

internal sealed class HotkeyBindings
{
    private readonly HotkeyService _hotkeys;
    private readonly SettingsStore _settings;
    private readonly Dictionary<int, string> _deviceByHotkeyId = new();

    public HotkeyBindings(HotkeyService hotkeys, SettingsStore settings)
    {
        _hotkeys = hotkeys;
        _settings = settings;
        _hotkeys.Pressed += id => Pressed?.Invoke(id);
    }

    public event Action<int>? Pressed;

    public string? DeviceFor(int hotkeyId) =>
        _deviceByHotkeyId.TryGetValue(hotkeyId, out var deviceId) ? deviceId : null;

    public string? Apply()
    {
        var failed = new List<string>();
        var settings = _settings.Current;
        if (!_hotkeys.TryRegister(HotkeyService.CycleId, settings.HotkeyModifiers, settings.HotkeyVirtualKey))
            failed.Add(HotkeyDescriptor.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey));

        RegisterOptional(HotkeyService.SwapId, settings.SwapModifiers, settings.SwapVirtualKey, failed);
        RegisterOptional(HotkeyService.MuteId, settings.MuteModifiers, settings.MuteVirtualKey, failed);
        RegisterOptional(HotkeyService.InputId, settings.InputModifiers, settings.InputVirtualKey, failed);

        _deviceByHotkeyId.Clear();
        _hotkeys.UnregisterFrom(HotkeyService.DeviceIdBase);
        for (var index = 0; index < settings.DeviceShortcuts.Count && index < 48; index++)
        {
            var shortcut = settings.DeviceShortcuts[index];
            var id = HotkeyService.DeviceIdBase + index;
            if (_hotkeys.TryRegister(id, shortcut.Modifiers, shortcut.VirtualKey))
                _deviceByHotkeyId[id] = shortcut.DeviceId;
            else
                failed.Add(HotkeyDescriptor.Format(shortcut.Modifiers, shortcut.VirtualKey));
        }

        return failed.Count == 0
            ? null
            : "Couldn't register " + string.Join(", ", failed) + ".";
    }

    public bool TryAssignCycle(uint modifiers, uint virtualKey)
    {
        if (!HotkeyDescriptor.IsValid(modifiers, virtualKey) || Conflicts(HotkeyService.CycleId, null, modifiers, virtualKey))
            return false;
        if (!_hotkeys.TryRegister(HotkeyService.CycleId, modifiers, virtualKey))
            return false;

        _settings.Current.HotkeyModifiers = modifiers;
        _settings.Current.HotkeyVirtualKey = virtualKey;
        _settings.Save();
        return true;
    }

    public bool TryAssignSwap(uint modifiers, uint virtualKey) =>
        TryAssignOptional(HotkeyService.SwapId, modifiers, virtualKey, (modifiers, virtualKey) =>
        {
            _settings.Current.SwapModifiers = modifiers;
            _settings.Current.SwapVirtualKey = virtualKey;
        });

    public bool TryAssignMute(uint modifiers, uint virtualKey) =>
        TryAssignOptional(HotkeyService.MuteId, modifiers, virtualKey, (modifiers, virtualKey) =>
        {
            _settings.Current.MuteModifiers = modifiers;
            _settings.Current.MuteVirtualKey = virtualKey;
        });

    public bool TryAssignInput(uint modifiers, uint virtualKey) =>
        TryAssignOptional(HotkeyService.InputId, modifiers, virtualKey, (modifiers, virtualKey) =>
        {
            _settings.Current.InputModifiers = modifiers;
            _settings.Current.InputVirtualKey = virtualKey;
        });

    public bool TryAssignDevice(string deviceId, uint modifiers, uint virtualKey)
    {
        if (virtualKey != 0 && (!HotkeyDescriptor.IsValid(modifiers, virtualKey) || Conflicts(-1, deviceId, modifiers, virtualKey)))
            return false;

        var backup = _settings.Current.DeviceShortcuts
            .Select(shortcut => new DeviceShortcut
            {
                DeviceId = shortcut.DeviceId,
                Modifiers = shortcut.Modifiers,
                VirtualKey = shortcut.VirtualKey
            })
            .ToList();

        _settings.Current.DeviceShortcuts.RemoveAll(shortcut =>
            string.Equals(shortcut.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
        if (virtualKey != 0)
        {
            _settings.Current.DeviceShortcuts.Add(new DeviceShortcut
            {
                DeviceId = deviceId,
                Modifiers = modifiers,
                VirtualKey = virtualKey
            });
        }

        Apply();
        var registered = virtualKey == 0 || _deviceByHotkeyId.Values.Any(id =>
            string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase));
        if (!registered)
        {
            _settings.Current.DeviceShortcuts = backup;
            Apply();
            return false;
        }

        _settings.Save();
        return true;
    }

    private bool TryAssignOptional(int id, uint modifiers, uint virtualKey, Action<uint, uint> store)
    {
        if (virtualKey == 0)
        {
            _hotkeys.Unregister(id);
            store(0, 0);
            _settings.Save();
            return true;
        }

        if (!HotkeyDescriptor.IsValid(modifiers, virtualKey) || Conflicts(id, null, modifiers, virtualKey))
            return false;
        if (!_hotkeys.TryRegister(id, modifiers, virtualKey))
            return false;

        store(modifiers, virtualKey);
        _settings.Save();
        return true;
    }

    private void RegisterOptional(int id, uint modifiers, uint virtualKey, List<string> failed)
    {
        if (virtualKey == 0)
            return;
        if (!_hotkeys.TryRegister(id, modifiers, virtualKey))
            failed.Add(HotkeyDescriptor.Format(modifiers, virtualKey));
    }

    private bool Conflicts(int exceptId, string? exceptDeviceId, uint modifiers, uint virtualKey)
    {
        var settings = _settings.Current;
        if (exceptId != HotkeyService.CycleId && Same(settings.HotkeyModifiers, settings.HotkeyVirtualKey, modifiers, virtualKey))
            return true;
        if (exceptId != HotkeyService.SwapId && Same(settings.SwapModifiers, settings.SwapVirtualKey, modifiers, virtualKey))
            return true;
        if (exceptId != HotkeyService.MuteId && Same(settings.MuteModifiers, settings.MuteVirtualKey, modifiers, virtualKey))
            return true;
        if (exceptId != HotkeyService.InputId && Same(settings.InputModifiers, settings.InputVirtualKey, modifiers, virtualKey))
            return true;

        return settings.DeviceShortcuts.Any(shortcut =>
            !string.Equals(shortcut.DeviceId, exceptDeviceId, StringComparison.OrdinalIgnoreCase)
            && Same(shortcut.Modifiers, shortcut.VirtualKey, modifiers, virtualKey));
    }

    private static bool Same(uint modifiers, uint virtualKey, uint otherModifiers, uint otherVirtualKey) =>
        virtualKey != 0 && virtualKey == otherVirtualKey && modifiers == otherModifiers;
}
