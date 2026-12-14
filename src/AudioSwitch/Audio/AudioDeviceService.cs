using System.Diagnostics;
using System.Runtime.InteropServices;
using AudioSwitch.Settings;

namespace AudioSwitch.Audio;

internal sealed class AudioDeviceService
{
    private const uint Active = 0x00000001;
    private readonly object _gate = new();

    public IReadOnlyList<AudioOutput> GetPlaybackDevices()
    {
        lock (_gate)
        {
            try
            {
                return Enumerate(AudioDataFlow.Render);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                return Array.Empty<AudioOutput>();
            }
        }
    }

    public AudioOutput? GetDefaultPlayback()
    {
        return GetPlaybackDevices().FirstOrDefault(device => device.IsDefault);
    }

    public AudioOutput CyclePlayback(AppSettings settings) =>
        Cycle(AudioDataFlow.Render, settings.IsExcluded, "No outputs are included in the cycle.");

    public IReadOnlyList<AudioOutput> GetCaptureDevices()
    {
        lock (_gate)
        {
            try
            {
                return Enumerate(AudioDataFlow.Capture);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                return Array.Empty<AudioOutput>();
            }
        }
    }

    public AudioOutput? GetDefaultCapture() =>
        GetCaptureDevices().FirstOrDefault(device => device.IsDefault);

    public AudioOutput CycleCapture(AppSettings settings) =>
        Cycle(AudioDataFlow.Capture, settings.IsInputExcluded, "No inputs are included in the cycle.");

    public AudioOutput SetCapture(string id) =>
        Select(AudioDataFlow.Capture, id, "That input is no longer available.");

    private AudioOutput Cycle(AudioDataFlow flow, Func<string, bool> excluded, string emptyMessage)
    {
        lock (_gate)
        {
            var devices = Enumerate(flow);
            var cycle = devices.Where(device => !excluded(device.Id)).ToList();
            if (cycle.Count == 0)
                throw new InvalidOperationException(emptyMessage);

            var currentId = devices.FirstOrDefault(device => device.IsDefault)?.Id;
            var index = cycle.FindIndex(device => string.Equals(device.Id, currentId, StringComparison.OrdinalIgnoreCase));
            var next = cycle[(index + 1) % cycle.Count];
            if (!string.Equals(next.Id, currentId, StringComparison.OrdinalIgnoreCase))
                SetDefault(next.Id);
            return next with { IsDefault = true };
        }
    }

    public bool TryGetVolume(out float level, out bool muted)
    {
        var readLevel = 0f;
        var readMuted = false;
        bool ok;
        lock (_gate)
        {
            ok = WithDefaultVolume(volume =>
            {
                if (volume.GetMasterVolumeLevelScalar(out readLevel) < 0 || volume.GetMute(out var muteFlag) < 0)
                    return false;
                readLevel = Math.Clamp(readLevel, 0f, 1f);
                readMuted = muteFlag != 0;
                return true;
            });
        }

        level = readLevel;
        muted = readMuted;
        return ok;
    }

    public bool TrySetVolume(float level)
    {
        level = Math.Clamp(level, 0f, 1f);
        lock (_gate)
        {
            return WithDefaultVolume(volume =>
            {
                var context = Guid.Empty;
                if (volume.SetMasterVolumeLevelScalar(level, ref context) < 0)
                    return false;
                volume.SetMute(0, ref context);
                return true;
            });
        }
    }

    public bool TryApplyLevel(float level, bool muted)
    {
        level = Math.Clamp(level, 0f, 1f);
        lock (_gate)
        {
            return WithDefaultVolume(volume =>
            {
                var context = Guid.Empty;
                if (volume.SetMasterVolumeLevelScalar(level, ref context) < 0)
                    return false;
                volume.SetMute(muted ? 1 : 0, ref context);
                return true;
            });
        }
    }

    public bool TryToggleMute(out bool muted)
    {
        muted = false;
        var nextMuted = false;
        var changed = false;
        lock (_gate)
        {
            changed = WithDefaultVolume(volume =>
            {
                var context = Guid.Empty;
                if (volume.GetMute(out var muteFlag) < 0)
                    return false;
                var next = muteFlag == 0 ? 1 : 0;
                if (volume.SetMute(next, ref context) < 0)
                    return false;
                nextMuted = next != 0;
                return true;
            });
        }

        muted = nextMuted;
        return changed;
    }

    public AudioOutput SetPlayback(string id) =>
        Select(AudioDataFlow.Render, id, "That output is no longer available.");

    private AudioOutput Select(AudioDataFlow flow, string id, string missingMessage)
    {
        lock (_gate)
        {
            var devices = Enumerate(flow);
            var match = devices.FirstOrDefault(device => string.Equals(device.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException(missingMessage);
            if (!match.IsDefault)
                SetDefault(match.Id);
            return match with { IsDefault = true };
        }
    }

    private static List<AudioOutput> Enumerate(AudioDataFlow flow)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            var capture = flow == AudioDataFlow.Capture;
            var defaultId = ReadDefaultId(enumerator, flow);
            if (enumerator.EnumAudioEndpoints(flow, Active, out var collection) < 0 || collection is null)
                return [];

            try
            {
                if (collection.GetCount(out var count) < 0)
                    return [];

                var devices = new List<AudioOutput>((int)count);
                for (uint index = 0; index < count; index++)
                {
                    IMMDevice? device = null;
                    try
                    {
                        if (collection.Item(index, out device) < 0 || device is null)
                            continue;
                        if (device.GetId(out var id) < 0 || string.IsNullOrWhiteSpace(id))
                            continue;

                        var (name, form) = ReadProperties(device, capture);
                        devices.Add(AudioOutput.Create(
                            id,
                            name,
                            form,
                            string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase),
                            capture));
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex);
                    }
                    finally
                    {
                        Release(device);
                    }
                }

                devices.Sort(static (left, right) =>
                {
                    var byDefault = right.IsDefault.CompareTo(left.IsDefault);
                    return byDefault != 0
                        ? byDefault
                        : string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
                });
                return devices;
            }
            finally
            {
                Release(collection);
            }
        }
        finally
        {
            Release(enumerator);
        }
    }

    private static string? ReadDefaultId(IMMDeviceEnumerator enumerator, AudioDataFlow flow)
    {
        IMMDevice? device = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(flow, AudioRole.Multimedia, out device) < 0 || device is null)
                return null;
            return device.GetId(out var id) >= 0 ? id : null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return null;
        }
        finally
        {
            Release(device);
        }
    }

    private static (string Name, EndpointFormFactor Form) ReadProperties(IMMDevice device, bool capture)
    {
        var fallback = capture ? "Recording device" : "Playback device";
        if (device.OpenPropertyStore(0, out var store) < 0 || store is null)
            return (fallback, capture ? EndpointFormFactor.Microphone : EndpointFormFactor.Speakers);

        try
        {
            var friendly = new PropertyKey(CoreAudioNative.FriendlyNameId, 14);
            var adapter = new PropertyKey(CoreAudioNative.InterfaceNameId, 2);
            var formKey = new PropertyKey(CoreAudioNative.FormFactorId, 0);
            var name = ReadString(store, friendly);
            if (string.IsNullOrWhiteSpace(name))
                name = ReadString(store, adapter);
            if (string.IsNullOrWhiteSpace(name))
                name = fallback;
            return (name.Trim(), ReadFormFactor(store, formKey));
        }
        finally
        {
            Release(store);
        }
    }

    private static string? ReadString(IPropertyStore store, PropertyKey key)
    {
        var value = new PropVariant();
        if (store.GetValue(ref key, ref value) < 0)
            return null;

        try
        {
            if (value.VariantType == 31 && value.Pointer != IntPtr.Zero)
                return Marshal.PtrToStringUni(value.Pointer);
            return null;
        }
        finally
        {
            CoreAudioNative.PropVariantClear(ref value);
        }
    }

    private static EndpointFormFactor ReadFormFactor(IPropertyStore store, PropertyKey key)
    {
        var value = new PropVariant();
        if (store.GetValue(ref key, ref value) < 0)
            return EndpointFormFactor.Speakers;

        try
        {
            if (value.VariantType != 19)
                return EndpointFormFactor.Speakers;
            var form = (EndpointFormFactor)value.UIntValue;
            return Enum.IsDefined(form) ? form : EndpointFormFactor.Unknown;
        }
        finally
        {
            CoreAudioNative.PropVariantClear(ref value);
        }
    }

    private static void SetDefault(string deviceId)
    {
        object policy = new PolicyConfigClient();
        try
        {
            if (policy is IPolicyConfig modern)
            {
                ApplyRoles(deviceId, modern.SetDefaultEndpoint);
                return;
            }

            if (policy is IPolicyConfigVista vista)
            {
                ApplyRoles(deviceId, vista.SetDefaultEndpoint);
                return;
            }

            throw new InvalidOperationException("Couldn't switch the output.");
        }
        finally
        {
            Release(policy);
        }
    }

    private static void ApplyRoles(string deviceId, Func<string, AudioRole, int> set)
    {
        foreach (var role in new[] { AudioRole.Console, AudioRole.Multimedia, AudioRole.Communications })
        {
            var result = set(deviceId, role);
            if (result < 0)
                Marshal.ThrowExceptionForHR(result);
        }
    }

    private static bool WithDefaultVolume(Func<IAudioEndpointVolume, bool> action)
    {
        IAudioEndpointVolume? volume = null;
        try
        {
            if (!TryOpenDefaultVolume(out volume) || volume is null)
                return false;
            return action(volume);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return false;
        }
        finally
        {
            Release(volume);
        }
    }

    private static bool TryOpenDefaultVolume(out IAudioEndpointVolume? volume)
    {
        volume = null;
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        IMMDevice? device = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(AudioDataFlow.Render, AudioRole.Multimedia, out device) < 0 || device is null)
                return false;

            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out var instance) < 0 || instance is not IAudioEndpointVolume opened)
                return false;

            volume = opened;
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return false;
        }
        finally
        {
            Release(device);
            Release(enumerator);
        }
    }

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
            Marshal.ReleaseComObject(com);
    }
}
