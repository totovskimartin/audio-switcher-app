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
    private readonly HotkeyBindings _bindings;
    private readonly TrayIconHost _tray;
    private readonly OsdWindow _osd;
    private readonly DispatcherTimer _poll;
    private readonly HashSet<string> _seenIds = new(StringComparer.OrdinalIgnoreCase);
    private FlyoutWindow? _flyout;
    private PreferencesWindow? _preferences;
    private readonly long _ignoreClicksUntil = Environment.TickCount64 + 700;
    private string _signature = "";
    private bool _flyoutWasOpen;
    private bool _trayPressed;
    private bool _busy;
    private bool _seenReady;

    public bool IsDisposed { get; private set; }

    public ShellController()
    {
        _settings = SettingsStore.Load();
        _audio = new AudioDeviceService();
        _hotkeys = new HotkeyService();
        _bindings = new HotkeyBindings(_hotkeys, _settings);
        _osd = new OsdWindow();
        _tray = new TrayIconHost();
        _bindings.Pressed += OnHotkey;
        _tray.MouseDown += OnTrayMouseDown;
        _tray.MouseUp += OnTrayMouseUp;

        if (_settings.Current.StartWithWindows)
        {
            try { StartupRegistration.Apply(true); }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        var devices = _audio.GetPlaybackDevices();
        _seenIds.UnionWith(devices.Select(device => device.Id));
        _seenReady = true;
        Remember(devices);

        var hotkeyFailure = _bindings.Apply();
        if (hotkeyFailure is not null)
        {
            _osd.ShowMessage("SHORTCUT", "Couldn't register a shortcut.", "Choose another one in Preferences.", 3200);
        }
        else if (!_settings.Current.HasShownWelcome)
        {
            var current = devices.FirstOrDefault(device => device.IsDefault);
            var hint = HotkeyDescriptor.Format(_settings.Current.HotkeyModifiers, _settings.Current.HotkeyVirtualKey) + " switches output";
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
        PublishFlyout(devices, present: true);
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;

        IsDisposed = true;
        _poll.Stop();
        _bindings.Pressed -= OnHotkey;
        _hotkeys.Dispose();
        _tray.Dispose();
        CloseQuietly(_osd);
        CloseQuietly(_flyout);
        CloseQuietly(_preferences);
    }

    private void OnHotkey(int id)
    {
        if (id == HotkeyService.CycleId)
            Cycle();
        else if (id == HotkeyService.SwapId)
            Swap();
        else if (id == HotkeyService.MuteId)
            ToggleMute(showPopup: true);
        else if (id == HotkeyService.InputId)
            CycleInput();
        else if (_bindings.DeviceFor(id) is string deviceId)
            Jump(deviceId);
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
        flyout.InputChosen += OnInputChosen;
        flyout.PreferencesRequested += ShowPreferences;
        flyout.ExitRequested += Quit;
        flyout.VolumeChosen += OnVolumeChosen;
        flyout.MuteToggled += () => ToggleMute(showPopup: false);
        return flyout;
    }

    private void OnDeviceChosen(string id)
    {
        _flyout?.Hide();
        var current = _audio.GetDefaultPlayback();
        if (current is not null && SameId(current.Id, id))
            return;
        CommitSwitch(id, "SWITCHED");
    }

    private void OnInputChosen(string id)
    {
        _flyout?.Hide();
        var current = _audio.GetDefaultCapture();
        if (current is not null && SameId(current.Id, id))
            return;
        CommitInput(id, showPopup: true);
    }

    private void OnVolumeChosen(float level)
    {
        if (_audio.TrySetVolume(level))
            _flyout?.SetMuted(false);
    }

    private void Cycle()
    {
        if (_busy || IsDisposed)
            return;

        _busy = true;
        try
        {
            var before = _audio.GetDefaultPlayback()?.Id;
            KeepVolume(before);
            var selected = _audio.CyclePlayback(_settings.Current);
            if (!SameId(before, selected.Id))
            {
                NotePrevious(before);
                RestoreVolume(selected.Id);
            }
            var devices = MarkDefault(_audio.GetPlaybackDevices(), selected.Id);
            Remember(devices);
            if (_settings.Current.ShowPopup)
            {
                var changed = !SameId(before, selected.Id);
                _osd.ShowDevice(changed ? "SWITCHED" : "OUTPUT", selected, _settings.Current.PopupDurationMs);
            }

            PublishFlyout(devices, present: false);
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

    private void CycleInput()
    {
        if (_busy || IsDisposed)
            return;

        _busy = true;
        try
        {
            var before = _audio.GetDefaultCapture()?.Id;
            var selected = _audio.CycleCapture(_settings.Current);
            var devices = _audio.GetPlaybackDevices();
            Remember(devices);
            if (_settings.Current.ShowPopup)
            {
                var changed = !SameId(before, selected.Id);
                _osd.ShowDevice(changed ? "SWITCHED" : "INPUT", selected, _settings.Current.PopupDurationMs);
            }

            PublishFlyout(devices, present: false);
            if (_preferences is { IsVisible: true })
                _preferences.RefreshDevices();
        }
        catch (InvalidOperationException ex)
        {
            _osd.ShowMessage("AUDIO", ex.Message, "", Math.Max(1600, _settings.Current.PopupDurationMs));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _osd.ShowMessage("AUDIO", "Couldn't switch the input.", "", 1800);
        }
        finally
        {
            _busy = false;
        }
    }

    private bool CommitInput(string targetId, bool showPopup)
    {
        if (_busy || IsDisposed)
            return false;

        _busy = true;
        try
        {
            var before = _audio.GetDefaultCapture();
            var selected = _audio.SetCapture(targetId);
            var changed = before is null || !SameId(before.Id, selected.Id);
            var devices = _audio.GetPlaybackDevices();
            Remember(devices);
            if (showPopup && _settings.Current.ShowPopup)
                _osd.ShowDevice(changed ? "SWITCHED" : "INPUT", selected, _settings.Current.PopupDurationMs);
            PublishFlyout(devices, present: false);
            if (_preferences is { IsVisible: true })
                _preferences.RefreshDevices();
            return true;
        }
        catch (InvalidOperationException ex)
        {
            _osd.ShowMessage("AUDIO", ex.Message, "", 1800);
            return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _osd.ShowMessage("AUDIO", "Couldn't switch the input.", "", 1800);
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    private void Swap()
    {
        if (_busy || IsDisposed)
            return;

        var devices = _audio.GetPlaybackDevices();
        var current = devices.FirstOrDefault(device => device.IsDefault);
        var previousId = _settings.Current.PreviousDeviceId;
        var target = string.IsNullOrWhiteSpace(previousId)
            ? null
            : devices.FirstOrDefault(device => SameId(device.Id, previousId) && (current is null || !SameId(device.Id, current.Id)));
        target ??= devices.FirstOrDefault(device =>
            !_settings.Current.IsExcluded(device.Id) && (current is null || !SameId(device.Id, current.Id)));
        if (target is null)
        {
            _osd.ShowMessage("AUDIO", "No previous output.", "", 1600);
            return;
        }

        CommitSwitch(target.Id, "SWITCHED");
    }

    private void Jump(string id)
    {
        if (_busy || IsDisposed)
            return;

        var devices = _audio.GetPlaybackDevices();
        var match = devices.FirstOrDefault(device => SameId(device.Id, id));
        if (match is null)
        {
            _osd.ShowMessage("AUDIO", "That output is not connected.", "", 1800);
            return;
        }

        if (match.IsDefault)
        {
            if (_settings.Current.ShowPopup)
                _osd.ShowDevice("OUTPUT", match, _settings.Current.PopupDurationMs);
            return;
        }

        CommitSwitch(id, "SWITCHED");
    }

    private void ToggleMute(bool showPopup)
    {
        if (_busy || IsDisposed)
            return;
        if (!_audio.TryToggleMute(out var muted))
        {
            _osd.ShowMessage("AUDIO", "Couldn't change the volume.", "", 1600);
            return;
        }

        if (_flyout is { IsVisible: true })
            PublishFlyout(_audio.GetPlaybackDevices(), present: false);

        if (!showPopup || !_settings.Current.ShowPopup)
            return;

        var current = _audio.GetDefaultPlayback();
        if (current is null)
            _osd.ShowMessage(muted ? "MUTED" : "SOUND ON", muted ? "Muted" : "Sound on", "", _settings.Current.PopupDurationMs);
        else
            _osd.ShowDevice(muted ? "MUTED" : "SOUND ON", current with { Subtitle = muted ? "Muted" : "Sound on" }, _settings.Current.PopupDurationMs);
    }

    private bool CommitSwitch(string targetId, string eyebrow)
    {
        if (_busy || IsDisposed)
            return false;

        _busy = true;
        try
        {
            var before = _audio.GetDefaultPlayback();
            KeepVolume(before?.Id);
            var selected = _audio.SetPlayback(targetId);
            var changed = before is null || !SameId(before.Id, selected.Id);
            if (changed && before is not null)
                NotePrevious(before.Id);
            if (changed)
                RestoreVolume(selected.Id);

            var devices = MarkDefault(_audio.GetPlaybackDevices(), selected.Id);
            Remember(devices);
            if (_settings.Current.ShowPopup)
                _osd.ShowDevice(changed ? eyebrow : "OUTPUT", selected, _settings.Current.PopupDurationMs);
            PublishFlyout(devices, present: false);
            if (_preferences is { IsVisible: true })
                _preferences.RefreshDevices();
            return true;
        }
        catch (InvalidOperationException ex)
        {
            _osd.ShowMessage("AUDIO", ex.Message, "", 1800);
            return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _osd.ShowMessage("AUDIO", "Couldn't switch the output.", "", 1800);
            return false;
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

        _preferences = new PreferencesWindow(_settings, _audio, _bindings, PreviewPopup);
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
            var switched = TryAutoSwitch(devices);
            if (switched)
                devices = _audio.GetPlaybackDevices();
            if (!switched && Snapshot(devices) == _signature)
                return;

            Remember(devices);
            PublishFlyout(devices, present: false);
            if (_preferences is { IsVisible: true })
                _preferences.RefreshDevices();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private bool TryAutoSwitch(IReadOnlyList<AudioOutput> devices)
    {
        var ids = devices.Select(device => device.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!_seenReady)
        {
            _seenIds.Clear();
            _seenIds.UnionWith(ids);
            _seenReady = true;
            return false;
        }

        var autoId = _settings.Current.AutoSwitchDeviceId;
        if (!string.IsNullOrWhiteSpace(autoId) && _busy)
            return false;

        var switched = false;
        if (!string.IsNullOrWhiteSpace(autoId))
        {
            var wasConnected = _seenIds.Contains(autoId);
            var connected = ids.Contains(autoId);
            if (!wasConnected && connected)
                switched = SwitchWhenConnected(devices, autoId);
            else if (wasConnected && !connected)
                switched = SwitchWhenDisconnected(ids);
        }

        _seenIds.Clear();
        _seenIds.UnionWith(switched
            ? _audio.GetPlaybackDevices().Select(device => device.Id)
            : ids);
        return switched;
    }

    private bool SwitchWhenConnected(IReadOnlyList<AudioOutput> devices, string autoId)
    {
        var current = devices.FirstOrDefault(device => device.IsDefault);
        var playbackMoved = false;
        if (current is not null && !SameId(current.Id, autoId))
        {
            _settings.Current.AutoSwitchFallbackId = current.Id;
            _settings.Save();
            playbackMoved = CommitSwitch(autoId, "CONNECTED");
        }

        var inputMoved = MoveMatchingInput(autoId, showPopup: !playbackMoved);
        return playbackMoved || inputMoved;
    }

    private bool SwitchWhenDisconnected(IReadOnlySet<string> connectedIds)
    {
        var playbackMoved = false;
        var fallback = _settings.Current.AutoSwitchFallbackId;
        if (!string.IsNullOrWhiteSpace(fallback) && connectedIds.Contains(fallback))
        {
            var current = _audio.GetDefaultPlayback();
            if (current is null || !SameId(current.Id, fallback))
                playbackMoved = CommitSwitch(fallback, "DISCONNECTED");
        }

        var inputMoved = RestoreMatchingInput(showPopup: !playbackMoved);
        return playbackMoved || inputMoved;
    }

    private bool MoveMatchingInput(string playbackId, bool showPopup)
    {
        var playback = _audio.GetPlaybackDevices().FirstOrDefault(device => SameId(device.Id, playbackId));
        if (playback is null)
            return false;

        var inputs = _audio.GetCaptureDevices();
        var match = AudioOutput.MatchingInput(playback, inputs);
        if (match is null || match.IsDefault)
            return false;

        var current = inputs.FirstOrDefault(device => device.IsDefault);
        _settings.Current.AutoSwitchFallbackInputId = current?.Id;
        _settings.Save();
        return CommitInput(match.Id, showPopup);
    }

    private bool RestoreMatchingInput(bool showPopup)
    {
        var fallback = _settings.Current.AutoSwitchFallbackInputId;
        if (string.IsNullOrWhiteSpace(fallback))
            return false;

        var inputs = _audio.GetCaptureDevices();
        var match = inputs.FirstOrDefault(device => SameId(device.Id, fallback));
        if (match is null || match.IsDefault)
            return false;
        return CommitInput(match.Id, showPopup);
    }

    private void KeepVolume(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || !_audio.TryGetVolume(out var level, out var muted))
            return;
        if (_settings.Current.RememberLevel(deviceId, level, muted))
            _settings.Save();
    }

    private void RestoreVolume(string deviceId)
    {
        var saved = _settings.Current.LevelFor(deviceId);
        if (saved is null)
            return;
        _audio.TryApplyLevel(saved.Volume, saved.Muted);
    }

    private void Quit()
    {
        Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void NotePrevious(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || SameId(_settings.Current.PreviousDeviceId, deviceId))
            return;
        _settings.Current.PreviousDeviceId = deviceId;
        _settings.Save();
    }

    private void Remember(IReadOnlyList<AudioOutput> devices)
    {
        _signature = Snapshot(devices);
        _tray.SetTooltip(Tooltip(devices));
        _tray.SetOutputKind(devices.FirstOrDefault(device => device.IsDefault)?.GlyphKind);
    }

    private void PublishFlyout(IReadOnlyList<AudioOutput> devices, bool present)
    {
        if (_flyout is null || (!present && !_flyout.IsVisible))
            return;

        var inputs = _audio.GetCaptureDevices();
        var level = _audio.TryGetVolume(out var volume, out var muted) ? volume : (float?)null;
        _flyout.SetVolume(level, muted);
        if (present)
            _flyout.Present(devices, inputs, Hint());
        else
            _flyout.UpdateContent(devices, inputs, Hint());
    }

    private string Hint()
    {
        var settings = _settings.Current;
        var parts = new List<string>
        {
            HotkeyDescriptor.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey) + " cycles"
        };
        if (settings.SwapVirtualKey != 0)
            parts.Add(HotkeyDescriptor.Format(settings.SwapModifiers, settings.SwapVirtualKey) + " returns");
        if (settings.MuteVirtualKey != 0)
            parts.Add(HotkeyDescriptor.Format(settings.MuteModifiers, settings.MuteVirtualKey) + " mutes");
        if (settings.InputVirtualKey != 0)
            parts.Add(HotkeyDescriptor.Format(settings.InputModifiers, settings.InputVirtualKey) + " switches input");
        return string.Join(" · ", parts);
    }

    private string Snapshot(IReadOnlyList<AudioOutput> devices) =>
        Signature(devices) + "#" + Signature(_audio.GetCaptureDevices());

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
            IsDefault = SameId(device.Id, id)
        }).ToList();

    private static bool SameId(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static void CloseQuietly(System.Windows.Window? window)
    {
        if (window is not { IsLoaded: true })
            return;

        try { window.Close(); }
        catch (InvalidOperationException) { }
    }
}
