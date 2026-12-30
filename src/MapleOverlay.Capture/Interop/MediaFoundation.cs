using System.Runtime.InteropServices;

namespace MapleOverlay.Capture.Interop;

/// <summary>
/// The few Media Foundation calls that decoding a video file takes, through the vtables as in <see cref="Com"/>. Slot
/// numbers follow mfobjects.h and mfreadwrite.h.
/// </summary>
internal static unsafe partial class MediaFoundation
{
    public const uint FirstVideoStream = 0xFFFFFFFC;
    public const uint AllStreams = 0xFFFFFFFE;
    public const uint MediaSource = 0xFFFFFFFF;

    // What ReadSample says besides the sample.
    public const uint ReadError = 0x1, EndOfStream = 0x2, TypeChanged = 0x20;

    public static readonly Guid MajorType = new("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F");
    public static readonly Guid Subtype = new("F7E34C9A-42E8-4714-B74B-CB29D72C35E5");
    public static readonly Guid Video = new("73646976-0000-0010-8000-00AA00389B71");
    public static readonly Guid Nv12 = new("3231564E-0000-0010-8000-00AA00389B71");
    public static readonly Guid FrameSize = new("1652C33D-D6B2-4012-B834-72030849A37D");
    public static readonly Guid DefaultStride = new("644B4E48-1E02-4516-B0EB-C01CA9D49AC6");
    public static readonly Guid DisplayAperture = new("D7388766-18FE-48C6-A177-EE894867C8C4");
    public static readonly Guid YuvMatrix = new("3E23D450-2C75-4D25-A00E-B91670D12327");
    public static readonly Guid NominalRange = new("C21B8EE5-B956-4071-8DAF-325EDF5CAB11");
    public static readonly Guid Duration = new("6C990D33-BB8E-477A-8598-0D5D96FCD88A");
    public static readonly Guid AdvancedVideoProcessing = new("0F81DA2C-B537-4672-A8B2-A681B17307A3");

    [LibraryImport("mfplat.dll")]
    public static partial int MFStartup(uint version, uint flags);

    [LibraryImport("mfplat.dll")]
    public static partial int MFShutdown();

    [LibraryImport("mfplat.dll")]
    public static partial int MFCreateAttributes(nint* attributes, uint initialSize);

    [LibraryImport("mfplat.dll")]
    public static partial int MFCreateMediaType(nint* type);

    [LibraryImport("mfreadwrite.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MFCreateSourceReaderFromURL(string url, nint attributes, nint* reader);

    // IMFAttributes, which media types and samples are too: 3 to 32.
    public static bool TryGetUInt32(nint attributes, Guid key, out uint value)
    {
        uint found;
        var hr = ((delegate* unmanaged<nint, Guid*, uint*, int>)Com.Vtbl(attributes)[7])(attributes, &key, &found);
        value = hr >= 0 ? found : 0;
        return hr >= 0;
    }

    public static bool TryGetUInt64(nint attributes, Guid key, out ulong value)
    {
        ulong found;
        var hr = ((delegate* unmanaged<nint, Guid*, ulong*, int>)Com.Vtbl(attributes)[8])(attributes, &key, &found);
        value = hr >= 0 ? found : 0;
        return hr >= 0;
    }

    public static bool TryGetBlob<T>(nint attributes, Guid key, out T value) where T : unmanaged
    {
        T found;
        uint size;
        var hr = ((delegate* unmanaged<nint, Guid*, void*, uint, uint*, int>)Com.Vtbl(attributes)[15])(attributes, &key, &found, (uint)sizeof(T), &size);
        value = hr >= 0 && size == sizeof(T) ? found : default;
        return hr >= 0 && size == sizeof(T);
    }

    public static int SetUInt32(nint attributes, Guid key, uint value) =>
        ((delegate* unmanaged<nint, Guid*, uint, int>)Com.Vtbl(attributes)[21])(attributes, &key, value);

    public static int SetGuid(nint attributes, Guid key, Guid value) =>
        ((delegate* unmanaged<nint, Guid*, Guid*, int>)Com.Vtbl(attributes)[24])(attributes, &key, &value);

    // IMFSample: 33 to 46.
    public static int ConvertToContiguousBuffer(nint sample, nint* buffer) =>
        ((delegate* unmanaged<nint, nint*, int>)Com.Vtbl(sample)[41])(sample, buffer);

    // IMFMediaBuffer.
    public static int Lock(nint buffer, byte** bytes, uint* length) =>
        ((delegate* unmanaged<nint, byte**, uint*, uint*, int>)Com.Vtbl(buffer)[3])(buffer, bytes, null, length);

    public static void Unlock(nint buffer) => ((delegate* unmanaged<nint, int>)Com.Vtbl(buffer)[4])(buffer);

    // IMFSourceReader.
    public static int SelectStream(nint reader, uint stream, bool on) =>
        ((delegate* unmanaged<nint, uint, int, int>)Com.Vtbl(reader)[4])(reader, stream, on ? 1 : 0);

    public static int GetCurrentType(nint reader, uint stream, nint* type) =>
        ((delegate* unmanaged<nint, uint, nint*, int>)Com.Vtbl(reader)[6])(reader, stream, type);

    public static int SetCurrentType(nint reader, uint stream, nint type) =>
        ((delegate* unmanaged<nint, uint, uint*, nint, int>)Com.Vtbl(reader)[7])(reader, stream, null, type);

    public static int SetPosition(nint reader, long ticks)
    {
        var format = Guid.Empty; // 100 ns units
        var position = new Variant { Type = 20 /* VT_I8 */, Value = ticks };
        return ((delegate* unmanaged<nint, Guid*, Variant*, int>)Com.Vtbl(reader)[8])(reader, &format, &position);
    }

    public static int ReadSample(nint reader, uint stream, uint* flags, long* ticks, nint* sample) =>
        ((delegate* unmanaged<nint, uint, uint, uint*, uint*, long*, nint*, int>)Com.Vtbl(reader)[9])(reader, stream, 0, null, flags, ticks, sample);

    public static long? DurationOf(nint reader)
    {
        var key = Duration;
        Variant value = default;
        var hr = ((delegate* unmanaged<nint, uint, Guid*, Variant*, int>)Com.Vtbl(reader)[12])(reader, MediaSource, &key, &value);
        return hr >= 0 && value.Type is 21 /* VT_UI8 */ or 20 ? value.Value : null;
    }

    /// <summary>A PROPVARIANT that holds a 64-bit number.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 24)]
    private struct Variant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public long Value;
    }

    /// <summary>MFVideoArea: which part of a decoded picture is shown.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct VideoArea
    {
        public ushort XFraction;
        public short X;
        public ushort YFraction;
        public short Y;
        public int Width;
        public int Height;
    }
}
