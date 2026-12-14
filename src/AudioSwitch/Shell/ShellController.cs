using System.Diagnostics;
using System.Windows.Threading;
using AudioSwitch.Audio;
using AudioSwitch.Input;
using AudioSwitch.Settings;
using AudioSwitch.Ui;

namespace AudioSwitch.Shell;

internal sealed class ShellController : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly AudioDeviceService _audio;
    private readonly HotkeyService _hotkeys;
    private readonly TrayIconHost _tray;
    private readonly OsdWindow _osd;
    private readonly DispatcherTimer _poll;
    private FlyoutWindow? _flyout;
    private PreferencesWindow? _preferences;
    private readonly long _ignoreClicksUntil = Environment.TickCount64 + 700;
    private string _signature = "";
    private bool _flyoutWasOpen;
    private bool _trayPressed;
    private bool _busy;

    public bool IsDisposed { get; private set; }

    public ShellController()
    {
        _settings = SettingsStore.Load();
        _audio = new AudioDeviceService();
        _hotkeys = new HotkeyService();
        _osd = new OsdWindow();
        _tray = new TrayIconHost();
        _hotkeys.Pressed += Cycle;
        _tray.MouseDown += OnTrayMouseDown;
        _tray.MouseUp += OnTrayMouseUp;

        if (_settings.Current.StartWithWindows)
        {
            try { StartupRegistration.Apply(true); }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        var devices = _audio.GetPlaybackDevices();
        Remember(devices);

        if (!_hotkeys.TryRegister(_settings.Current.HotkeyModifiers, _settings.Current.HotkeyVirtualKey))
        {
            _osd.ShowMessage("SHORTCUT", "Couldn't register the shortcut.", "Choose another one in Preferences.", 2800);
        }
        else if (!_settings.Current.HasShownWelcome)
        {
            var current = devices.FirstOrDefault(device => device.IsDefault);
            var hint = HotkeyText() + " switches output";
            if (current is null)
                _osd.ShowMessage("READY", "No playback device", hint, 2600);
            else
                _osd.ShowDevice("READY", current with { Subtitle = hint }, 2600);

            _settings.Current.HasShownWelcome = true;
            _settings.Save();
        }

        _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _poll.Tick += (_, _) => Poll();
        _poll.Start();

        var promote = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        promote.Tick += (_, _) =>
        {
            promote.Stop();
            if (!IsDisposed)
                _tray.Promote();
        };
        promote.Start();
    }

    public void ShowFlyout()
    {
        if (IsDisposed)
            return;

        var devices = _audio.GetPlaybackDevices();
        Remember(devices);
        _flyout ??= CreateFlyout();
        _flyout.Present(devices, HotkeyText());
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;

        IsDisposed = true;
        _poll.Stop();
        _hotkeys.Pressed -= Cycle;
        _hotkeys.Dispose();
        _tray.Dispose();
        CloseQuietly(_osd);
        CloseQuietly(_flyout);
        CloseQuietly(_preferences);
    }

    private void OnTrayMouseDown()
    {
        if (Environment.TickCount64 < _ignoreClicksUntil)
            return;
        _trayPressed = true;
        _flyoutWasOpen = _flyout is { IsVisible: true };
    }

    private void OnTrayMouseUp()
    {
        if (!_trayPressed)
            return;
        _trayPressed = false;
        if (!_flyoutWasOpen)
            ShowFlyout();
    }

    private FlyoutWindow CreateFlyout()
    {
        var flyout = new FlyoutWindow();
        flyout.DeviceChosen += OnDeviceChosen;
        flyout.PreferencesRequested += ShowPreferences;
        flyout.ExitRequested += Quit;
        return flyout;
    }

    private void OnDeviceChosen(string id)
    {
        _flyout?.Hide();
        if (_busy)
            return;

        _busy = true;
        try
        {
            var current = _audio.GetDefaultPlayback();
            if (current is not null && string.Equals(current.Id, id, StringComparison.OrdinalIgnoreCase))
                return;

            var selected = _audio.SetPlayback(id);
            Remember(MarkDefault(_audio.GetPlaybackDevices(), selected.Id));
            if (_settings.Current.ShowPopup)
                _osd.ShowDevice("SWITCHED", selected, _settings.Current.PopupDurationMs);
        }
        catch (InvalidOperationException ex)
        {
            _osd.ShowMessage("AUDIO", ex.Message, "", 1800);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _osd.ShowMessage("AUDIO", "Couldn't switch the output.", "", 1800);
        }
        finally
        {
            _busy = false;
        }
    }

    private void Cycle()
    {
        if (_busy || IsDisposed)
            return;

        _busy = true;
        try
        {
            var before = _audio.GetDefaultPlayback()?.Id;
            var selected = _audio.CyclePlayback(_settings.Current);
            Remember(MarkDefault(_audio.GetPlaybackDevices(), selected.Id));
            if (_settings.Current.ShowPopup)
            {
                var changed = !string.Equals(before, selected.Id, StringComparison.OrdinalIgnoreCase);
                _osd.ShowDevice(changed ? "SWITCHED" : "OUTPUT", selected, _settings.Current.PopupDurationMs);
            }

            if (_flyout is { IsVisible: true })
                _flyout.UpdateContent(_audio.GetPlaybackDevices(), HotkeyText());
        }
        catch (InvalidOperationException ex)
        {
            _osd.ShowMessage("AUDIO", ex.Message, "", Math.Max(1600, _settings.Current.PopupDurationMs));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _osd.ShowMessage("AUDIO", "Couldn't switch the output.", "", 1800);
        }
        finally
        {
            _busy = false;
        }
    }

    private void ShowPreferences()
    {
        _flyout?.Hide();
        if (_preferences is { IsVisible: true })
        {
            _preferences.Activate();
            _preferences.RefreshDevices();
            return;
        }

        _preferences = new PreferencesWindow(_settings, _audio, _hotkeys, PreviewPopup);
        _preferences.Closed += (_, _) => _preferences = null;
        _preferences.Show();
        _preferences.Activate();
    }

    private void PreviewPopup()
    {
        var current = _audio.GetDefaultPlayback();
        if (current is null)
            _osd.ShowMessage("PREVIEW", "No playback device", "", _settings.Current.PopupDurationMs);
        else
            _osd.ShowDevice("PREVIEW", current, _settings.Current.PopupDurationMs);
    }

    private void Poll()
    {
        if (IsDisposed)
            return;

        try
        {
            var devices = _audio.GetPlaybackDevices();
            if (Signature(devices) == _signature)
                return;

            Remember(devices);
            if (_flyout is { IsVisible: true })
                _flyout.UpdateContent(devices, HotkeyText());
            if (_preferences is { IsVisible: true })
                _preferences.RefreshDevices();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private void Quit()
    {
        Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void Remember(IReadOnlyList<AudioOutput> devices)
    {
        _signature = Signature(devices);
        _tray.SetTooltip(Tooltip(devices));
    }

    private string HotkeyText() =>
        HotkeyDescriptor.Format(_settings.Current.HotkeyModifiers, _settings.Current.HotkeyVirtualKey);

    private static string Signature(IReadOnlyList<AudioOutput> devices) =>
        string.Join("|", devices.Select(device => (device.IsDefault ? "*" : "") + device.Id));

    private static string Tooltip(IReadOnlyList<AudioOutput> devices)
    {
        var current = devices.FirstOrDefault(device => device.IsDefault);
        var text = current is null ? "AudioSwitch — No playback device" : "AudioSwitch — " + current.Name;
        return text.Length <= 127 ? text : text[..127];
    }

    private static IReadOnlyList<AudioOutput> MarkDefault(IReadOnlyList<AudioOutput> devices, string id) =>
        devices.Select(device => device with
        {
            IsDefault = string.Equals(device.Id, id, StringComparison.OrdinalIgnoreCase)
        }).ToList();

    private static void CloseQuietly(System.Windows.Window? window)
    {
        if (window is not { IsLoaded: true })
            return;

        try { window.Close(); }
        catch (InvalidOperationException) { }
    }
}
