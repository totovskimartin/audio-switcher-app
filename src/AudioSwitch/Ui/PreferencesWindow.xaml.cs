using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AudioSwitch.Audio;
using AudioSwitch.Input;
using AudioSwitch.Settings;

namespace AudioSwitch.Ui;

public sealed class CycleDeviceOption
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required string GlyphKind { get; init; }
    public bool IsDefault { get; init; }
    public bool Included { get; set; }
    public string ShortcutText { get; init; } = "Add shortcut";
    public bool HasShortcut { get; init; }
    public bool SwitchOnConnect { get; init; }
}

public partial class PreferencesWindow : Window
{
    private enum ShortcutField { None, Cycle, Swap, Mute, Input, Device }

    private readonly SettingsStore _store;
    private readonly AudioDeviceService _audio;
    private readonly HotkeyBindings _bindings;
    private readonly Action _previewPopup;
    private bool _loading = true;
    private string _deviceSignature = "";
    private ShortcutField _field;
    private string? _deviceId;
    private Border? _box;
    private TextBlock? _label;

    internal PreferencesWindow(SettingsStore store, AudioDeviceService audio, HotkeyBindings bindings, Action previewPopup)
    {
        _store = store;
        _audio = audio;
        _bindings = bindings;
        _previewPopup = previewPopup;
        InitializeComponent();

        var settings = store.Current;
        StartWithWindowsBox.IsChecked = settings.StartWithWindows;
        PopupBox.IsChecked = settings.ShowPopup;
        DurationSlider.Value = settings.PopupDurationMs;
        DurationValue.Text = FormatDuration(settings.PopupDurationMs);
        DurationSlider.IsEnabled = settings.ShowPopup;
        HotkeyValue.Text = HotkeyDescriptor.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        SwapValue.Text = ShortcutLabel(settings.SwapModifiers, settings.SwapVirtualKey);
        MuteValue.Text = ShortcutLabel(settings.MuteModifiers, settings.MuteVirtualKey);
        InputValue.Text = ShortcutLabel(settings.InputModifiers, settings.InputVirtualKey);

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = version is null ? "AudioSwitch" : "Version " + version.ToString(3);
        RefreshDevices();
        _loading = false;
    }

    public void RefreshDevices()
    {
        var devices = _audio.GetPlaybackDevices();
        var inputs = _audio.GetCaptureDevices();
        var signature = string.Join("|", devices.Select(device => (device.IsDefault ? "*" : "") + device.Id))
            + "#" + string.Join("|", inputs.Select(device => (device.IsDefault ? "*" : "") + device.Id));
        if (signature == _deviceSignature && DeviceItems.ItemsSource is not null)
            return;

        _deviceSignature = signature;
        var loading = _loading;
        _loading = true;
        DeviceItems.ItemsSource = devices.Select(device =>
        {
            var shortcut = _store.Current.ShortcutFor(device.Id);
            return new CycleDeviceOption
            {
                Id = device.Id,
                Title = device.Title,
                Subtitle = device.Subtitle,
                GlyphKind = device.GlyphKind,
                IsDefault = device.IsDefault,
                Included = !_store.Current.IsExcluded(device.Id),
                HasShortcut = shortcut is not null,
                ShortcutText = shortcut is null
                    ? "Add shortcut"
                    : HotkeyDescriptor.Format(shortcut.Modifiers, shortcut.VirtualKey),
                SwitchOnConnect = string.Equals(_store.Current.AutoSwitchDeviceId, device.Id, StringComparison.OrdinalIgnoreCase)
            };
        }).ToList();
        EmptyDevices.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        InputItems.ItemsSource = inputs.Select(device => new CycleDeviceOption
        {
            Id = device.Id,
            Title = device.Title,
            Subtitle = device.Subtitle,
            GlyphKind = device.GlyphKind,
            IsDefault = device.IsDefault,
            Included = !_store.Current.IsInputExcluded(device.Id)
        }).ToList();
        EmptyInputs.Visibility = inputs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _loading = loading;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_field != ShortcutField.None)
        {
            HandleShortcutKey(e);
            return;
        }

        if (e.Key != Key.Escape)
            return;
        Close();
        e.Handled = true;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
            return;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // The header can receive the click after the mouse button is already up.
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void StartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        var enabled = StartWithWindowsBox.IsChecked == true;
        try
        {
            StartupRegistration.Apply(enabled);
            _store.Current.StartWithWindows = enabled;
            _store.Save();
            StartupError.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _loading = true;
            StartWithWindowsBox.IsChecked = _store.Current.StartWithWindows;
            _loading = false;
            StartupError.Text = "Couldn't update the Windows startup setting.";
            StartupError.Visibility = Visibility.Visible;
        }
    }

    private void Popup_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        var enabled = PopupBox.IsChecked == true;
        _store.Current.ShowPopup = enabled;
        _store.Save();
        DurationSlider.IsEnabled = enabled;
    }

    private void DurationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || DurationValue is null)
            return;

        var milliseconds = (int)Math.Round(DurationSlider.Value);
        DurationValue.Text = FormatDuration(milliseconds);
        if (milliseconds == _store.Current.PopupDurationMs)
            return;
        _store.Current.PopupDurationMs = milliseconds;
        _store.Save();
    }

    private void Preview_Click(object sender, RoutedEventArgs e) => _previewPopup();

    private void DeviceIncluded_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        if (sender is not CheckBox { Tag: string id } box)
            return;

        var excluded = box.IsChecked != true;
        if (_store.Current.IsExcluded(id) == excluded)
            return;
        _store.Current.SetExcluded(id, excluded);
        _store.Save();
    }

    private void InputIncluded_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        if (sender is not CheckBox { Tag: string id } box)
            return;

        var excluded = box.IsChecked != true;
        if (_store.Current.IsInputExcluded(id) == excluded)
            return;
        _store.Current.SetInputExcluded(id, excluded);
        _store.Save();
    }

    private void Connect_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        if (sender is not CheckBox { Tag: string id } box)
            return;

        var enabled = box.IsChecked == true;
        var matches = string.Equals(_store.Current.AutoSwitchDeviceId, id, StringComparison.OrdinalIgnoreCase);
        if (enabled == matches)
            return;

        _store.Current.AutoSwitchDeviceId = enabled ? id : null;
        if (enabled)
        {
            _store.Current.AutoSwitchFallbackId = null;
            _store.Current.AutoSwitchFallbackInputId = null;
        }
        _store.Save();
        _deviceSignature = "";
        RefreshDevices();
    }

    private void Shortcut_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border box)
            return;

        var tag = box.Tag as string;
        var field = tag switch
        {
            "cycle" => ShortcutField.Cycle,
            "swap" => ShortcutField.Swap,
            "mute" => ShortcutField.Mute,
            "input" => ShortcutField.Input,
            _ => ShortcutField.Device
        };
        BeginListen(field, field == ShortcutField.Device ? tag : null, box, box.Child as TextBlock);
        e.Handled = true;
    }

    private void Shortcut_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender == _box)
            StopListening(revert: true);
    }

    private void HandleShortcutKey(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = HotkeyDescriptor.ModifiersFromKeyboard();
        if (key == Key.Escape && modifiers == 0)
        {
            HideErrors();
            StopListening(revert: true);
            return;
        }

        if ((key is Key.Back or Key.Delete) && modifiers == 0)
        {
            if (_field == ShortcutField.Cycle)
            {
                ShowError("Choose a shortcut. Backspace clears the optional ones.");
                return;
            }

            Assign(0, 0);
            return;
        }

        if (HotkeyDescriptor.IsModifier(key) || key is Key.None)
            return;

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!HotkeyDescriptor.IsValid(modifiers, virtualKey))
        {
            ShowError("Use Ctrl, Alt, Shift, or Win, or a function key on its own.");
            return;
        }

        Assign(modifiers, virtualKey);
    }

    private void Assign(uint modifiers, uint virtualKey)
    {
        var field = _field;
        var deviceId = _deviceId;
        var ok = field switch
        {
            ShortcutField.Cycle => _bindings.TryAssignCycle(modifiers, virtualKey),
            ShortcutField.Swap => _bindings.TryAssignSwap(modifiers, virtualKey),
            ShortcutField.Mute => _bindings.TryAssignMute(modifiers, virtualKey),
            ShortcutField.Input => _bindings.TryAssignInput(modifiers, virtualKey),
            ShortcutField.Device when deviceId is not null => _bindings.TryAssignDevice(deviceId, modifiers, virtualKey),
            _ => false
        };
        if (!ok)
        {
            var label = virtualKey == 0 ? "That shortcut" : HotkeyDescriptor.Format(modifiers, virtualKey);
            ShowError(label + " is already in use.");
            StopListening(revert: true);
            return;
        }

        HideErrors();
        StopListening(revert: false);
        var settings = _store.Current;
        if (field == ShortcutField.Cycle)
            HotkeyValue.Text = HotkeyDescriptor.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        else if (field == ShortcutField.Swap)
            SwapValue.Text = ShortcutLabel(settings.SwapModifiers, settings.SwapVirtualKey);
        else if (field == ShortcutField.Mute)
            MuteValue.Text = ShortcutLabel(settings.MuteModifiers, settings.MuteVirtualKey);
        else if (field == ShortcutField.Input)
            InputValue.Text = ShortcutLabel(settings.InputModifiers, settings.InputVirtualKey);
        else
        {
            _deviceSignature = "";
            RefreshDevices();
        }
    }

    private void BeginListen(ShortcutField field, string? deviceId, Border box, TextBlock? label)
    {
        if (_box is not null && _box != box)
            StopListening(revert: true);

        _field = field;
        _deviceId = deviceId;
        _box = box;
        _label = label;
        box.BorderBrush = (Brush)FindResource("AccentBrush");
        if (label is not null)
            label.Text = "Press a shortcut";
        HideErrors();
        box.Focus();
    }

    private void StopListening(bool revert)
    {
        var box = _box;
        var label = _label;
        var field = _field;
        var deviceId = _deviceId;
        _field = ShortcutField.None;
        _deviceId = null;
        _box = null;
        _label = null;
        if (box is not null)
            box.BorderBrush = (Brush)FindResource("StrokeBrush");
        if (!revert || label is null)
            return;

        if (field == ShortcutField.Device)
        {
            var shortcut = deviceId is null ? null : _store.Current.ShortcutFor(deviceId);
            label.Text = shortcut is null ? "Add shortcut" : HotkeyDescriptor.Format(shortcut.Modifiers, shortcut.VirtualKey);
            label.Foreground = (Brush)FindResource(shortcut is null ? "FaintBrush" : "TextBrush");
            return;
        }

        var settings = _store.Current;
        label.Text = field switch
        {
            ShortcutField.Cycle => HotkeyDescriptor.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey),
            ShortcutField.Swap => ShortcutLabel(settings.SwapModifiers, settings.SwapVirtualKey),
            ShortcutField.Mute => ShortcutLabel(settings.MuteModifiers, settings.MuteVirtualKey),
            ShortcutField.Input => ShortcutLabel(settings.InputModifiers, settings.InputVirtualKey),
            _ => label.Text
        };
    }

    private void ShowError(string message)
    {
        var error = _field switch
        {
            ShortcutField.Swap => SwapError,
            ShortcutField.Mute => MuteError,
            ShortcutField.Input => InputError,
            ShortcutField.Device => DeviceShortcutError,
            _ => HotkeyError
        };
        error.Text = message;
        error.Visibility = Visibility.Visible;
    }

    private void HideErrors()
    {
        HotkeyError.Visibility = Visibility.Collapsed;
        SwapError.Visibility = Visibility.Collapsed;
        MuteError.Visibility = Visibility.Collapsed;
        InputError.Visibility = Visibility.Collapsed;
        DeviceShortcutError.Visibility = Visibility.Collapsed;
    }

    private void SoundSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private static string ShortcutLabel(uint modifiers, uint virtualKey) =>
        virtualKey == 0 ? "Add shortcut" : HotkeyDescriptor.Format(modifiers, virtualKey);

    private static string FormatDuration(int milliseconds) => $"{milliseconds / 1000.0:0.0} s";
}
