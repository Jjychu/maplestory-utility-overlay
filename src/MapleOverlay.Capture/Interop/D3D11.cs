using System.Runtime.InteropServices;

using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Capture.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11Texture2DDesc
{
    public uint Width;
    public uint Height;
    public uint MipLevels;
    public uint ArraySize;
    public uint Format;
    public uint SampleCount;
    public uint SampleQuality;
    public uint Usage;
    public uint BindFlags;
    public uint CpuAccessFlags;
    public uint MiscFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11Box
{
    public uint Left;
    public uint Top;
    public uint Front;
    public uint Right;
    public uint Bottom;
    public uint Back;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct D3D11MappedSubresource
{
    public void* Data;
    public uint RowPitch;
    public uint DepthPitch;
}

/// <summary>
/// A Direct3D 11 device plus the WinRT IDirect3DDevice wrapper Windows Graphics Capture needs, and a reusable
/// CPU-readable staging texture to copy frames into. Used from the capture thread only.
/// </summary>
internal sealed unsafe partial class D3D11Device : IDisposable
{
    public const uint FormatB8G8R8A8Unorm = 87;

    private const int DriverTypeHardware = 1;
    private const int DriverTypeWarp = 5;
    private const uint CreateDeviceBgraSupport = 0x20;
    private const uint SdkVersion = 7;
    private const uint UsageStaging = 3;
    private const uint CpuAccessRead = 0x20000;
    private const int MapRead = 1;

    // ID3D11Device vtable slots.
    private const int DeviceCreateTexture2D = 5;

    // ID3D11DeviceContext vtable slots.
    private const int ContextMap = 14;
    private const int ContextUnmap = 15;
    private const int ContextCopySubresourceRegion = 46;

    private nint _device;
    private nint _context;
    private nint _winrtDevice;
    private nint _staging;
    private uint _stagingWidth;
    private uint _stagingHeight;

    private D3D11Device(nint device, nint context, nint winrtDevice)
    {
        _device = device;
        _context = context;
        _winrtDevice = winrtDevice;
    }

    /// <summary>The device as a WinRT IDirect3DDevice, for creating capture frame pools.</summary>
    public nint WinRTDevice => _winrtDevice;

    /// <summary>Creates a hardware device, falling back to the WARP software rasterizer (e.g. on a VM).</summary>
    public static D3D11Device Create()
    {
        nint device = 0, context = 0, dxgiDevice = 0, inspectable = 0;
        try
        {
            var hr = CreateDevice(DriverTypeHardware, &device, &context);
            if (hr < 0)
            {
                hr = CreateDevice(DriverTypeWarp, &device, &context);
            }
            Com.ThrowIfFailed(hr, "D3D11CreateDevice");

            dxgiDevice = Com.QueryInterface(device, Iids.IDXGIDevice, "QueryInterface(IDXGIDevice)");
            Com.ThrowIfFailed(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, &inspectable), "CreateDirect3D11DeviceFromDXGIDevice");
            var winrtDevice = Com.QueryInterface(inspectable, Iids.IDirect3DDevice, "QueryInterface(IDirect3DDevice)");

            var result = new D3D11Device(device, context, winrtDevice);
            device = 0;
            context = 0;
            return result;
        }
        finally
        {
            Com.Release(ref inspectable);
            Com.Release(ref dxgiDevice);
            Com.Release(ref context);
            Com.Release(ref device);
        }
    }

    /// <summary>
    /// Copies <paramref name="region"/> of a GPU texture into <paramref name="buffer"/> as tightly packed BGRA rows
    /// (stride = width * 4), growing the buffer if needed.
    /// </summary>
    public void ReadRegion(nint texture, PixelRect region, ref byte[] buffer)
    {
        var width = (uint)region.Width;
        var height = (uint)region.Height;
        EnsureStaging(width, height);

        var box = new D3D11Box
        {
            Left = (uint)region.X,
            Top = (uint)region.Y,
            Front = 0,
            Right = (uint)region.Right,
            Bottom = (uint)region.Bottom,
            Back = 1,
        };
        var vtbl = Com.Vtbl(_context);
        ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, D3D11Box*, void>)vtbl[ContextCopySubresourceRegion])(
            _context, _staging, 0, 0, 0, 0, texture, 0, &box);

        D3D11MappedSubresource mapped;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, nint, uint, int, uint, D3D11MappedSubresource*, int>)vtbl[ContextMap])(
                _context, _staging, 0, MapRead, 0, &mapped),
            "ID3D11DeviceContext.Map");
        try
        {
            var rowBytes = (int)width * 4;
            var needed = rowBytes * (int)height;
            if (buffer.Length != needed)
            {
                buffer = new byte[needed];
            }
            fixed (byte* destination = buffer)
            {
                for (var y = 0; y < height; y++)
                {
                    Buffer.MemoryCopy(
                        (byte*)mapped.Data + (long)y * mapped.RowPitch, destination + (long)y * rowBytes, rowBytes, rowBytes);
                }
            }
        }
        finally
        {
            ((delegate* unmanaged<nint, nint, uint, void>)vtbl[ContextUnmap])(_context, _staging, 0);
        }
    }

    /// <summary>
    /// Copies several rectangles of a GPU texture (client-area coordinates, the client area starting at
    /// <paramref name="client"/> in the texture) into one small staging texture, stacked as <paramref name="layout"/> says,
    /// and then each into <paramref name="frame"/> at its own place (a whole client area, rows
    /// <paramref name="frameStride"/> bytes apart). One Map, so one wait for the GPU however many rectangles. Pixels of
    /// <paramref name="frame"/> outside the rectangles are left as they are.
    /// </summary>
    public void ReadRegions(nint texture, PixelRect client, ReadLayout layout, byte[] frame, int frameStride)
    {
        if (layout.Slices.Count == 0)
        {
            return;
        }
        EnsureStaging((uint)layout.Width, (uint)layout.Height);

        var vtbl = Com.Vtbl(_context);
        foreach (var slice in layout.Slices)
        {
            var source = ClampToClient(slice.Source, client);
            if (source.IsEmpty)
            {
                continue;
            }
            var box = new D3D11Box
            {
                Left = (uint)(client.X + source.X),
                Top = (uint)(client.Y + source.Y),
                Front = 0,
                Right = (uint)(client.X + source.Right),
                Bottom = (uint)(client.Y + source.Bottom),
                Back = 1,
            };
            ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, D3D11Box*, void>)vtbl[ContextCopySubresourceRegion])(
                _context, _staging, 0, 0, (uint)(slice.AtlasY + source.Y - slice.Source.Y), 0, texture, 0, &box);
        }

        D3D11MappedSubresource mapped;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, nint, uint, int, uint, D3D11MappedSubresource*, int>)vtbl[ContextMap])(
                _context, _staging, 0, MapRead, 0, &mapped),
            "ID3D11DeviceContext.Map");
        try
        {
            fixed (byte* destination = frame)
            {
                foreach (var slice in layout.Slices)
                {
                    var source = ClampToClient(slice.Source, client);
                    if (source.IsEmpty)
                    {
                        continue;
                    }
                    var rowBytes = source.Width * 4;
                    for (var row = 0; row < source.Height; row++)
                    {
                        var from = (byte*)mapped.Data + (long)(slice.AtlasY + source.Y - slice.Source.Y + row) * mapped.RowPitch;
                        var to = destination + (long)(source.Y + row) * frameStride + (long)source.X * 4;
                        Buffer.MemoryCopy(from, to, rowBytes, rowBytes);
                    }
                }
            }
        }
        finally
        {
            ((delegate* unmanaged<nint, nint, uint, void>)vtbl[ContextUnmap])(_context, _staging, 0);
        }
    }

    // A rectangle asked for at another client size must never reach outside the texture's client area.
    private static ClientRect ClampToClient(ClientRect rect, PixelRect client)
    {
        var left = Math.Max(0, rect.X);
        var top = Math.Max(0, rect.Y);
        var right = Math.Min(client.Width, rect.Right);
        var bottom = Math.Min(client.Height, rect.Bottom);
        return right <= left || bottom <= top ? default : new ClientRect(left, top, right - left, bottom - top);
    }

    public void Dispose()
    {
        Com.Release(ref _staging);
        Com.Release(ref _winrtDevice);
        Com.Release(ref _context);
        Com.Release(ref _device);
    }

    private void EnsureStaging(uint width, uint height)
    {
        if (_staging != 0 && _stagingWidth == width && _stagingHeight == height)
        {
            return;
        }
        Com.Release(ref _staging);
        var desc = new D3D11Texture2DDesc
        {
            Width = width,
            Height = height,
            MipLevels = 1,
            ArraySize = 1,
            Format = FormatB8G8R8A8Unorm,
            SampleCount = 1,
            SampleQuality = 0,
            Usage = UsageStaging,
            BindFlags = 0,
            CpuAccessFlags = CpuAccessRead,
            MiscFlags = 0,
        };
        nint staging;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, D3D11Texture2DDesc*, void*, nint*, int>)Com.Vtbl(_device)[DeviceCreateTexture2D])(
                _device, &desc, null, &staging),
            "ID3D11Device.CreateTexture2D");
        _staging = staging;
        _stagingWidth = width;
        _stagingHeight = height;
    }

    private static int CreateDevice(int driverType, nint* device, nint* context) =>
        D3D11CreateDevice(0, driverType, 0, CreateDeviceBgraSupport, null, 0, SdkVersion, device, null, context);

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(
        nint adapter, int driverType, nint software, uint flags, int* featureLevels, uint featureLevelCount,
        uint sdkVersion, nint* device, int* featureLevel, nint* immediateContext);

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, nint* graphicsDevice);
}
