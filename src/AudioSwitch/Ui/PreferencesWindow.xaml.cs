using System.Diagnostics;
using System.Reflection;
using System.Windows;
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
}

public partial class PreferencesWindow : Window
{
    private readonly SettingsStore _store;
    private readonly AudioDeviceService _audio;
    private readonly HotkeyService _hotkeys;
    private readonly Action _previewPopup;
    private bool _loading = true;
    private bool _listening;
    private string _deviceSignature = "";

    internal PreferencesWindow(SettingsStore store, AudioDeviceService audio, HotkeyService hotkeys, Action previewPopup)
    {
        _store = store;
        _audio = audio;
        _hotkeys = hotkeys;
        _previewPopup = previewPopup;
        InitializeComponent();

        var settings = store.Current;
        StartWithWindowsBox.IsChecked = settings.StartWithWindows;
        PopupBox.IsChecked = settings.ShowPopup;
        DurationSlider.Value = settings.PopupDurationMs;
        DurationValue.Text = FormatDuration(settings.PopupDurationMs);
        DurationSlider.IsEnabled = settings.ShowPopup;
        HotkeyValue.Text = HotkeyDescriptor.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey);

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = version is null ? "AudioSwitch" : "Version " + version.ToString(3);
        RefreshDevices();
        _loading = false;
    }

    public void RefreshDevices()
    {
        var devices = _audio.GetPlaybackDevices();
        var signature = string.Join("|", devices.Select(device => (device.IsDefault ? "*" : "") + device.Id));
        if (signature == _deviceSignature && DeviceItems.ItemsSource is not null)
            return;

        _deviceSignature = signature;
        var loading = _loading;
        _loading = true;
        DeviceItems.ItemsSource = devices.Select(device => new CycleDeviceOption
        {
            Id = device.Id,
            Title = device.Title,
            Subtitle = device.Subtitle,
            GlyphKind = device.GlyphKind,
            IsDefault = device.IsDefault,
            Included = !_store.Current.IsExcluded(device.Id)
        }).ToList();
        EmptyDevices.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _loading = loading;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_listening || e.Key != Key.Escape)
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
        if (sender is not System.Windows.Controls.CheckBox { Tag: string id } box)
            return;

        var excluded = box.IsChecked != true;
        if (_store.Current.IsExcluded(id) == excluded)
            return;
        _store.Current.SetExcluded(id, excluded);
        _store.Save();
    }

    private void HotkeyBox_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _listening = true;
        HotkeyBox.BorderBrush = (Brush)FindResource("AccentBrush");
        HotkeyValue.Text = "Press a shortcut";
        HotkeyError.Visibility = Visibility.Collapsed;
        HotkeyBox.Focus();
        e.Handled = true;
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_listening)
            return;

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = HotkeyDescriptor.ModifiersFromKeyboard();
        if (key == Key.Escape && modifiers == 0)
        {
            StopListening(revert: true);
            return;
        }

        if (HotkeyDescriptor.IsModifier(key) || key is Key.None)
            return;

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!HotkeyDescriptor.IsValid(modifiers, virtualKey))
        {
            HotkeyError.Text = "Use Ctrl, Alt, Shift, or Win, or a function key on its own.";
            HotkeyError.Visibility = Visibility.Visible;
            return;
        }

        if (!_hotkeys.TryRegister(modifiers, virtualKey))
        {
            HotkeyError.Text = HotkeyDescriptor.Format(modifiers, virtualKey) + " is already in use.";
            HotkeyError.Visibility = Visibility.Visible;
            StopListening(revert: true);
            return;
        }

        _store.Current.HotkeyModifiers = modifiers;
        _store.Current.HotkeyVirtualKey = virtualKey;
        _store.Save();
        HotkeyError.Visibility = Visibility.Collapsed;
        StopListening(revert: false);
        HotkeyValue.Text = HotkeyDescriptor.Format(modifiers, virtualKey);
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_listening)
            StopListening(revert: true);
    }

    private void StopListening(bool revert)
    {
        _listening = false;
        HotkeyBox.BorderBrush = (Brush)FindResource("StrokeBrush");
        if (revert)
            HotkeyValue.Text = HotkeyDescriptor.Format(_store.Current.HotkeyModifiers, _store.Current.HotkeyVirtualKey);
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

    private static string FormatDuration(int milliseconds) => $"{milliseconds / 1000.0:0.0} s";
}
