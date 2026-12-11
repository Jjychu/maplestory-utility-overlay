using System.Runtime.InteropServices;

namespace MapleOverlay.Capture.Interop;

/// <summary>
/// Minimal raw COM/WinRT helpers. Interfaces are called through their vtables with function pointers, so the
/// project needs neither the CsWinRT projections (which would force a Windows 10 TFM on every project that
/// references Capture) nor runtime COM marshalling. Vtable slot numbers follow the Windows SDK headers.
/// </summary>
internal static unsafe class Com
{
    // IUnknown: 0 QueryInterface, 1 AddRef, 2 Release. IInspectable adds 3-5, so WinRT methods start at 6.
    public const int FirstInspectableMethod = 6;

    public static void** Vtbl(nint instance) => *(void***)instance;

    public static int QueryInterface(nint instance, Guid iid, out nint result)
    {
        nint value;
        var hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)Vtbl(instance)[0])(instance, &iid, &value);
        result = hr >= 0 ? value : 0;
        return hr;
    }

    public static nint QueryInterface(nint instance, Guid iid, string what)
    {
        ThrowIfFailed(QueryInterface(instance, iid, out var result), what);
        return result;
    }

    public static void Release(ref nint instance)
    {
        var value = instance;
        instance = 0;
        if (value != 0)
        {
            ((delegate* unmanaged<nint, uint>)Vtbl(value)[2])(value);
        }
    }

    /// <summary>Calls IClosable.Close (if the object has it) and then releases it.</summary>
    public static void CloseAndRelease(ref nint instance)
    {
        if (instance == 0)
        {
            return;
        }
        if (QueryInterface(instance, Iids.IClosable, out var closable) >= 0)
        {
            ((delegate* unmanaged<nint, int>)Vtbl(closable)[FirstInspectableMethod])(closable);
            Release(ref closable);
        }
        Release(ref instance);
    }

    public static void ThrowIfFailed(int hr, string what)
    {
        if (hr < 0)
        {
            throw new COMException($"{what} failed (0x{hr:X8}).", hr);
        }
    }
}

internal static class Iids
{
    public static readonly Guid IClosable = new("30D5A829-7FA4-4026-83BB-D75BAE4EA99E");
    public static readonly Guid IGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    public static readonly Guid IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    public static readonly Guid IGraphicsCaptureSession = new("814E42A9-F70F-4AD7-939B-FDDCC6EB880D");
    public static readonly Guid IGraphicsCaptureSession2 = new("2C39AE40-7D2E-5044-804E-8B6799D4CF9E");
    public static readonly Guid IGraphicsCaptureSession3 = new("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
    public static readonly Guid IGraphicsCaptureSessionStatics = new("2224A540-5974-49AA-B232-0882536F4CB5");
    public static readonly Guid IDirect3D11CaptureFramePool = new("24EB6D22-1975-422E-82E7-780DBD8DDF24");
    public static readonly Guid IDirect3D11CaptureFramePoolStatics2 = new("589B103F-6BBC-5DF5-A991-02E28B3B66D5");
    public static readonly Guid IDirect3D11CaptureFrame = new("FA50C623-38DA-4B32-ACF3-FA9734AD800E");
    public static readonly Guid IDirect3DDevice = new("A37624AB-8D5F-4650-9D3E-9EAE3D9BC670");
    public static readonly Guid IDirect3DDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    public static readonly Guid IDXGIDevice = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
    public static readonly Guid ID3D11Texture2D = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
}

[StructLayout(LayoutKind.Sequential)]
internal struct SizeInt32
{
    public int Width;
    public int Height;

    public SizeInt32(int width, int height)
    {
        Width = width;
        Height = height;
    }
}

internal static unsafe partial class Combase
{
    public const int RoInitMultithreaded = 1;

    [LibraryImport("combase.dll")]
    public static partial int RoInitialize(int initType);

    [LibraryImport("combase.dll")]
    public static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, nint* factory);

    [LibraryImport("combase.dll")]
    public static partial int WindowsCreateString(char* sourceString, uint length, nint* hstring);

    [LibraryImport("combase.dll")]
    public static partial int WindowsDeleteString(nint hstring);

    /// <summary>Gets a WinRT activation factory (or static interface) for a runtime class.</summary>
    public static nint GetActivationFactory(string runtimeClass, Guid iid)
    {
        nint hstring;
        fixed (char* chars = runtimeClass)
        {
            Com.ThrowIfFailed(WindowsCreateString(chars, (uint)runtimeClass.Length, &hstring), "WindowsCreateString");
        }
        try
        {
            nint factory;
            Com.ThrowIfFailed(RoGetActivationFactory(hstring, &iid, &factory), $"RoGetActivationFactory({runtimeClass})");
            return factory;
        }
        finally
        {
            WindowsDeleteString(hstring);
        }
    }
}
