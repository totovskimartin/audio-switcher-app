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
                return Enumerate();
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

    public AudioOutput CyclePlayback(AppSettings settings)
    {
        lock (_gate)
        {
            var devices = Enumerate();
            var cycle = devices.Where(device => !settings.IsExcluded(device.Id)).ToList();
            if (cycle.Count == 0)
                throw new InvalidOperationException("No outputs are included in the cycle.");

            var currentId = devices.FirstOrDefault(device => device.IsDefault)?.Id;
            var index = cycle.FindIndex(device => string.Equals(device.Id, currentId, StringComparison.OrdinalIgnoreCase));
            var next = cycle[(index + 1) % cycle.Count];
            if (!string.Equals(next.Id, currentId, StringComparison.OrdinalIgnoreCase))
                SetDefault(next.Id);
            return next with { IsDefault = true };
        }
    }

    public AudioOutput SetPlayback(string id)
    {
        lock (_gate)
        {
            var devices = Enumerate();
            var match = devices.FirstOrDefault(device => string.Equals(device.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("That output is no longer available.");
            if (!match.IsDefault)
                SetDefault(match.Id);
            return match with { IsDefault = true };
        }
    }

    private static List<AudioOutput> Enumerate()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            var defaultId = ReadDefaultId(enumerator);
            if (enumerator.EnumAudioEndpoints(AudioDataFlow.Render, Active, out var collection) < 0 || collection is null)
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

                        var (name, form) = ReadProperties(device);
                        devices.Add(AudioOutput.Create(
                            id,
                            name,
                            form,
                            string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)));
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

    private static string? ReadDefaultId(IMMDeviceEnumerator enumerator)
    {
        IMMDevice? device = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(AudioDataFlow.Render, AudioRole.Multimedia, out device) < 0 || device is null)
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

    private static (string Name, EndpointFormFactor Form) ReadProperties(IMMDevice device)
    {
        if (device.OpenPropertyStore(0, out var store) < 0 || store is null)
            return ("Playback device", EndpointFormFactor.Speakers);

        try
        {
            var friendly = new PropertyKey(CoreAudioNative.FriendlyNameId, 14);
            var adapter = new PropertyKey(CoreAudioNative.InterfaceNameId, 2);
            var formKey = new PropertyKey(CoreAudioNative.FormFactorId, 0);
            var name = ReadString(store, friendly);
            if (string.IsNullOrWhiteSpace(name))
                name = ReadString(store, adapter);
            if (string.IsNullOrWhiteSpace(name))
                name = "Playback device";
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

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
            Marshal.ReleaseComObject(com);
    }
}
