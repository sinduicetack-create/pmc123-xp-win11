using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

internal sealed class WindowCapture : IDisposable
{
    [ComImport, Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWindowItem
    {
        IntPtr CreateForWindow(IntPtr window, ref Guid iid);
    }

    [ComImport, Guid("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISurfaceAccess
    {
        IntPtr GetInterface(ref Guid iid);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDescription
    {
        public uint Width, Height, MipLevels, ArraySize, Format, Samples, Quality, Usage, Bind, Access, Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MappedTexture
    {
        public IntPtr Data;
        public int Pitch, SlicePitch;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTexture(IntPtr self, ref TextureDescription description, IntPtr initialData, out IntPtr texture);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CopyTexture(IntPtr self, IntPtr destination, IntPtr source);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int MapTexture(IntPtr self, IntPtr resource, uint subresource, uint mode, uint flags, out MappedTexture mapped);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void UnmapTexture(IntPtr self, IntPtr resource, uint subresource);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, uint driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint levelCount, uint sdkVersion, out IntPtr device, IntPtr featureLevel, out IntPtr context);

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr device);

    private GraphicsCaptureItem item;
    private IDirect3DDevice projectedDevice;
    private Direct3D11CaptureFramePool pool;
    private GraphicsCaptureSession session;
    private IntPtr device, context, staging;
    private CopyTexture copy;
    private MapTexture map;
    private UnmapTexture unmap;
    internal readonly int Width, Height;

    internal WindowCapture(IntPtr hwnd)
    {
        try
        {
            if (!GraphicsCaptureSession.IsSupported())
                throw new NotSupportedException("此 Windows 裝置無法擷取遊戲視窗。");
            var factory = (IWindowItem)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            Guid itemId = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            IntPtr itemPointer = factory.CreateForWindow(hwnd, ref itemId);
            try { item = (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(itemPointer); }
            finally { Marshal.Release(itemPointer); }
            Width = item.Size.Width;
            Height = item.Size.Height;

            Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7,
                out device, IntPtr.Zero, out context));
            Guid dxgiId = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            IntPtr dxgi, winrtDevice;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, ref dxgiId, out dxgi));
            try { Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out winrtDevice)); }
            finally { Marshal.Release(dxgi); }
            try { projectedDevice = (IDirect3DDevice)Marshal.GetObjectForIUnknown(winrtDevice); }
            finally { Marshal.Release(winrtDevice); }

            var description = new TextureDescription
            {
                Width = (uint)Width, Height = (uint)Height, MipLevels = 1, ArraySize = 1,
                Format = 87, Samples = 1, Usage = 3, Access = 0x20000
            };
            Marshal.ThrowExceptionForHR(Method<CreateTexture>(device, 5)(device, ref description, IntPtr.Zero, out staging));
            // ID3D11DeviceContext vtable slots for CopyResource, Map, and Unmap.
            copy = Method<CopyTexture>(context, 47);
            map = Method<MapTexture>(context, 14);
            unmap = Method<UnmapTexture>(context, 15);
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(projectedDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
            session = pool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = false;
            session.StartCapture();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static T Method<T>(IntPtr instance, int index) where T : class
    {
        IntPtr pointer = Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), index * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
    }

    internal bool Read(Action<IntPtr, int> render)
    {
        using (Direct3D11CaptureFrame frame = pool.TryGetNextFrame())
        {
            if (frame == null)
                return false;
            if (frame.ContentSize.Width != Width || frame.ContentSize.Height != Height)
                throw new InvalidOperationException("遊戲原視窗的尺寸已改變。");
            Guid textureId = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            IntPtr texture = ((ISurfaceAccess)frame.Surface).GetInterface(ref textureId);
            try { copy(context, staging, texture); }
            finally { Marshal.Release(texture); }
            MappedTexture mapped;
            Marshal.ThrowExceptionForHR(map(context, staging, 0, 1, 0, out mapped));
            try { render(mapped.Data, mapped.Pitch); }
            finally { unmap(context, staging, 0); }
            return true;
        }
    }

    public void Dispose()
    {
        if (session != null) { session.Dispose(); session = null; }
        if (pool != null) { pool.Dispose(); pool = null; }
        if (projectedDevice != null) { projectedDevice.Dispose(); projectedDevice = null; }
        if (staging != IntPtr.Zero) { Marshal.Release(staging); staging = IntPtr.Zero; }
        if (context != IntPtr.Zero) { Marshal.Release(context); context = IntPtr.Zero; }
        if (device != IntPtr.Zero) { Marshal.Release(device); device = IntPtr.Zero; }
    }
}
