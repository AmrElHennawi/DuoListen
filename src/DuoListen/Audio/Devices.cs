using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace DuoListen.Audio;

public sealed record AudioDeviceInfo(
    string Id,
    string Name,          // e.g. "WH-1000XM5"
    string EndpointName,  // e.g. "Headphones (WH-1000XM5)"
    bool IsBluetooth,
    bool IsHandsFree,     // Bluetooth HFP endpoint: mono, phone-call quality
    bool IsConnected,
    bool IsDefault);

public static class DeviceCatalog
{
    public static List<AudioDeviceInfo> Enumerate(MMDeviceEnumerator enumerator)
    {
        string? defaultId = null;
        try { defaultId = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID; } catch { }

        var list = new List<(AudioDeviceInfo info, DeviceState state)>();
        // Paired Bluetooth headsets that are connected to something else (e.g. a phone) show up as
        // Unplugged or NotPresent; keep them so the user can press Connect.
        foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.Render,
                     DeviceState.Active | DeviceState.Unplugged | DeviceState.NotPresent))
        {
            try
            {
                var (bt, hf) = Classify(d);
                bool connected = d.State == DeviceState.Active;
                if (!connected && !bt) continue; // only show disconnected Bluetooth (they can be reconnected)

                string endpoint = d.FriendlyName;
                string name = SafeGet(() => d.DeviceFriendlyName) is { Length: > 0 } n ? n : endpoint;
                list.Add((new AudioDeviceInfo(d.ID, name, endpoint, bt, hf, connected, d.ID == defaultId), d.State));
            }
            catch { /* device vanished mid-enumeration */ }
        }

        // Windows can keep stale duplicate endpoints for the same headset; keep the most alive one.
        static int Rank(DeviceState s) => s == DeviceState.Active ? 0 : s == DeviceState.Unplugged ? 1 : 2;
        return list
            .GroupBy(x => x.info.IsConnected ? x.info.Id : x.info.EndpointName)
            .Select(g => g.OrderBy(x => Rank(x.state)).First())
            .GroupBy(x => x.info.EndpointName)
            .SelectMany(g => g.Any(x => x.info.IsConnected) ? g.Where(x => x.info.IsConnected) : g.Take(1))
            .Select(x => x.info)
            .OrderByDescending(x => x.IsConnected)
            .ThenByDescending(x => x.IsBluetooth)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Bluetooth endpoints carry the parent device path (BTHENUM = A2DP, BTHHFENUM = hands-free,
    /// BTHLE = LE Audio) somewhere in their property store. Scan it rather than rely on one key.
    /// </summary>
    private static (bool bluetooth, bool handsFree) Classify(MMDevice d)
    {
        bool bt = false, hf = false;
        try
        {
            var props = d.Properties;
            for (int i = 0; i < props.Count; i++)
            {
                string? s;
                try { s = props[i].Value as string; } catch { continue; }
                if (s is null) continue;
                if (s.Contains("BTHHFENUM", StringComparison.OrdinalIgnoreCase)) { bt = hf = true; }
                else if (s.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase) ||
                         s.Contains("BTHLE", StringComparison.OrdinalIgnoreCase)) bt = true;
            }
        }
        catch { }

        string fn = SafeGet(() => d.FriendlyName) ?? "";
        if (fn.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase)) { hf = true; bt = true; }
        return (bt, hf);
    }

    private static string? SafeGet(Func<string> f)
    {
        try { return f(); } catch { return null; }
    }
}

/// <summary>Forwards Windows audio device change notifications.</summary>
public sealed class DeviceNotifier : IMMNotificationClient
{
    public event Action? DevicesChanged;
    public event Action<string>? DefaultRenderChanged;

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => DevicesChanged?.Invoke();
    public void OnDeviceAdded(string pwstrDeviceId) => DevicesChanged?.Invoke();
    public void OnDeviceRemoved(string deviceId) => DevicesChanged?.Invoke();

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia && defaultDeviceId is not null)
            DefaultRenderChanged?.Invoke(defaultDeviceId);
    }

    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
}

/// <summary>Sets the Windows default playback device (same mechanism the Sound control panel uses).</summary>
public static class DefaultDevice
{
    public static void Set(string deviceId)
    {
        var policy = (IPolicyConfig)new CPolicyConfigClient();
        try
        {
            Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(deviceId, 0)); // eConsole
            Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(deviceId, 1)); // eMultimedia
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class CPolicyConfigClient;

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, IntPtr defaultPeriod, IntPtr minPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
    }
}

/// <summary>
/// Connects / disconnects an already-paired Bluetooth audio device by sending the
/// KSPROPERTY_ONESHOT_RECONNECT / DISCONNECT request to its Bluetooth audio driver.
/// </summary>
public static class BluetoothAudioControl
{
    private static readonly Guid KsPropSetIdBtAudio = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
    private const uint OneshotReconnect = 0;
    private const uint OneshotDisconnect = 1;
    private const uint KsPropertyTypeGet = 1;
    private const int ClsCtxAll = 0x17;

    public static void Connect(string endpointId) => Send(endpointId, OneshotReconnect);
    public static void Disconnect(string endpointId) => Send(endpointId, OneshotDisconnect);

    private static void Send(string endpointId, uint request)
    {
        // Create by CLSID and cast to the interface only: the enumerator is a per-process singleton,
        // so the runtime may hand back NAudio's existing wrapper object for it.
        var enumerator = (IMMDeviceEnumeratorNative)Activator.CreateInstance(
            Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.GetDevice(endpointId, out var endpoint));
            var iidTopology = typeof(IDeviceTopology).GUID;
            Marshal.ThrowExceptionForHR(endpoint.Activate(ref iidTopology, ClsCtxAll, IntPtr.Zero, out var topoObj));
            var topology = (IDeviceTopology)topoObj;
            Marshal.ThrowExceptionForHR(topology.GetConnector(0, out var connector));
            Marshal.ThrowExceptionForHR(connector.GetDeviceIdConnectedTo(out var filterId));

            Marshal.ThrowExceptionForHR(enumerator.GetDevice(filterId, out var filter));
            var iidKs = typeof(IKsControl).GUID;
            Marshal.ThrowExceptionForHR(filter.Activate(ref iidKs, ClsCtxAll, IntPtr.Zero, out var ksObj));
            var ks = (IKsControl)ksObj;

            var prop = new KsProperty { Set = KsPropSetIdBtAudio, Id = request, Flags = KsPropertyTypeGet };
            Marshal.ThrowExceptionForHR(ks.KsProperty(ref prop, (uint)Marshal.SizeOf<KsProperty>(), IntPtr.Zero, 0, out _));
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KsProperty
    {
        public Guid Set;
        public uint Id;
        public uint Flags;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumeratorNative
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDeviceNative endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDeviceNative device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceNative
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out uint count);
        [PreserveSig] int GetConnector(uint index, out IConnector connector);
        [PreserveSig] int GetSubunitCount(out uint count);
        [PreserveSig] int GetSubunit(uint index, out IntPtr subunit);
        [PreserveSig] int GetPartById(uint id, out IntPtr part);
        [PreserveSig] int GetDeviceId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSignalPath(IntPtr from, IntPtr to, int rejectMixedPaths, out IntPtr parts);
    }

    [ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        [PreserveSig] int GetConnectorType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(IntPtr connectTo);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected(out int connected);
        [PreserveSig] int GetConnectedTo(out IntPtr connectTo);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KsProperty property, uint propertyLength, IntPtr data, uint dataLength, out uint bytesReturned);
        [PreserveSig] int KsMethod(IntPtr method, uint methodLength, IntPtr data, uint dataLength, out uint bytesReturned);
        [PreserveSig] int KsEvent(IntPtr evt, uint eventLength, IntPtr data, uint dataLength, out uint bytesReturned);
    }
}
