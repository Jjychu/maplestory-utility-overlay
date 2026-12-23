using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace MapleOverlay.Capture.Interop;

/// <summary>
/// TypedEventHandler&lt;Direct3D11CaptureFramePool, IInspectable&gt;, the delegate of the pool's FrameArrived event. The
/// IID of a generic delegate isn't in the documentation: it is the UUID v5 of its type signature, as the WinRT type
/// system defines it.
/// </summary>
[GeneratedComInterface]
[Guid("51A947F7-79CF-5A3E-A3A5-1289CFA6DFE8")]
internal partial interface IFrameArrivedHandler
{
    void Invoke(nint sender, nint args);
}

/// <summary>Marks an object that may be called from any thread; the free-threaded pool calls from its own.</summary>
[GeneratedComInterface]
[Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
internal partial interface IAgileObject;

/// <summary>Sets an event when a frame arrives, so the capture thread can sleep until then.</summary>
[GeneratedComClass]
internal sealed partial class FrameArrivedHandler(EventWaitHandle arrived) : IFrameArrivedHandler, IAgileObject
{
    private static readonly StrategyBasedComWrappers s_wrappers = new();

    public void Invoke(nint sender, nint args) => arrived.Set();

    /// <summary>This handler as an <see cref="IFrameArrivedHandler"/> COM pointer. The caller must release it.</summary>
    public nint ToCom()
    {
        var unknown = s_wrappers.GetOrCreateComInterfaceForObject(this, CreateComInterfaceFlags.None);
        try
        {
            // The wrapper hands out IUnknown, whose vtable has no Invoke; the event needs the delegate's own.
            return Com.QueryInterface(unknown, typeof(IFrameArrivedHandler).GUID, "QueryInterface(FrameArrived handler)");
        }
        finally
        {
            Com.Release(ref unknown);
        }
    }
}
