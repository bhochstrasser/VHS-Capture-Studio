using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Studio;

// Core Audio interfaces are used on a worker thread, never shared between reads.
// Only active eCapture endpoints are eligible. Never use the Windows default.
[SupportedOSPlatform("windows")]
internal sealed class WindowsGain : IGainBackend
{
    private static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly PropertyKey Friendly = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    private static readonly PropertyKey EndpointGuid = new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 4);
    private const int Capture = 1, Active = 1;

    private static IDevices Enumerator() => (IDevices)Activator.CreateInstance(
        Type.GetTypeFromCLSID(EnumeratorClass, throwOnError: true)!)!;

    public IReadOnlyList<RecordingEndpoint> Enumerate()
    {
        var result = new List<RecordingEndpoint>();
        var enumerator = Enumerator();
        try
        {
            enumerator.EnumAudioEndpoints(Capture, Active, out var all);
            try
            {
                all.GetCount(out uint count);
                for (uint n = 0; n < count; n++)
                {
                    all.Item(n, out var device);
                    try { result.Add(Describe(device)); }
                    finally { Marshal.ReleaseComObject(device); }
                }
            }
            finally { Marshal.ReleaseComObject(all); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
        return result;
    }

    private static RecordingEndpoint Describe(IDevice device)
    {
        device.GetId(out string id);
        device.OpenPropertyStore(0, out var properties);
        try
        {
            string name = Value(properties, Friendly);
            string wave = Value(properties, EndpointGuid);
            return new(id, name, Guid.TryParse(wave, out var guid) ? guid : null);
        }
        finally { Marshal.ReleaseComObject(properties); }
    }

    private static string Value(IProperties properties, PropertyKey key)
    {
        properties.GetValue(ref key, out var value);
        try
        {
            return value.Kind switch
            {
                31 => Marshal.PtrToStringUni(value.Pointer) ?? "",
                72 when value.Pointer != IntPtr.Zero => Marshal.PtrToStructure<Guid>(value.Pointer).ToString(),
                _ => ""
            };
        }
        finally { PropVariantClear(ref value); }
    }

    public GainReading Read(RecordingEndpoint endpoint) => Access(endpoint, null);
    public GainReading SetUnity(GainReading expected) => Access(expected.Endpoint, expected);

    private static GainReading Access(RecordingEndpoint endpoint, GainReading? expected)
    {
        var enumerator = Enumerator();
        try
        {
            enumerator.GetDevice(endpoint.Id, out var device);
            try
            {
                device.GetState(out var state);
                if (state != Active || Describe(device) != endpoint)
                    throw new InvalidOperationException("Recording input changed. Refresh devices.");
                var iid = typeof(IVolume).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out var raw);
                try
                {
                    var control = (IVolume)raw;
                    GainReading ReadBack()
                    {
                        control.GetMasterVolumeLevel(out var db);
                        control.GetVolumeRange(out var min, out var max, out var step);
                        control.GetMute(out var mute);
                        return new(endpoint, db, min, max, step, mute != 0);
                    }
                    var before = ReadBack();
                    if (expected == null) return before;
                    if (before != expected || endpoint.WaveId is null || !before.SupportsUnity)
                        throw new InvalidOperationException("Recording level changed. Check the current value.");
                    control.SetMasterVolumeLevel(0f, IntPtr.Zero);
                    return ReadBack();
                }
                finally { Marshal.ReleaseComObject(raw); }
            }
            finally { Marshal.ReleaseComObject(device); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(string key, uint pid)
    {
        public Guid Format = new(key);
        public uint Pid = pid;
    }

    // PROPVARIANT is 16 bytes on x86 and 24 on x64. The union starts at offset 8.
    [StructLayout(LayoutKind.Sequential)]
    private struct Variant
    {
        public ushort Kind, Reserved1, Reserved2, Reserved3;
        public IntPtr Pointer, Tail;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref Variant value);

    // HRESULT failures use the COM interop default exception mapping.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices
    {
        void EnumAudioEndpoints(int flow, int mask, out ICollection devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(ref Guid iid, int context, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        void OpenPropertyStore(int access, out IProperties properties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProperties
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out Variant value);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume
    {
        void RegisterControlChangeNotify(IntPtr callback);
        void UnregisterControlChangeNotify(IntPtr callback);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float db, IntPtr context);
        void SetMasterVolumeLevelScalar(float volume, IntPtr context);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float volume);
        void SetChannelVolumeLevel(uint channel, float db, IntPtr context);
        void SetChannelVolumeLevelScalar(uint channel, float volume, IntPtr context);
        void GetChannelVolumeLevel(uint channel, out float db);
        void GetChannelVolumeLevelScalar(uint channel, out float volume);
        void SetMute(int mute, IntPtr context);
        void GetMute(out int mute);
        void GetVolumeStepInfo(out uint current, out uint count);
        void VolumeStepUp(IntPtr context);
        void VolumeStepDown(IntPtr context);
        void QueryHardwareSupport(out uint flags);
        void GetVolumeRange(out float min, out float max, out float step);
    }
}
