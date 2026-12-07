using System.Runtime.InteropServices;
using Tallgrass.Core;

namespace Tallgrass.Player.Libretro;

/// <summary>
/// Minimal headless OpenGL context for libretro HW-render cores (Spike C / Azahar): a hidden window, a WGL
/// context of the requested version/profile, and one FBO the core renders into, read back with glReadPixels.
/// Windows-only, single-threaded (the thread that creates it must be the one calling retro_run).
/// </summary>
internal sealed partial class WglContext : IDisposable
{
    private const uint GlFramebuffer = 0x8D40, GlRenderbuffer = 0x8D41, GlTexture2D = 0x0DE1, GlRgba8 = 0x8058, GlRgba = 0x1908;
    private const uint GlUnsignedByte = 0x1401, GlBgra = 0x80E1, GlColorAttachment0 = 0x8CE0, GlDepthStencilAttachment = 0x821A;
    private const uint GlDepth24Stencil8 = 0x88F0, GlFramebufferComplete = 0x8CD5;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate nint WglCreateContextAttribsArb(nint hdc, nint share, int[] attribs);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlGen(int n, out uint id);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlBind(uint target, uint id);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlTexImage2D(uint target, int level, int internalFormat, int w, int h, int border, uint format, uint type, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlFramebufferTexture2D(uint target, uint attachment, uint texTarget, uint tex, int level);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlRenderbufferStorage(uint target, uint format, int w, int h);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlFramebufferRenderbuffer(uint target, uint attachment, uint rbTarget, uint rb);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate uint GlCheckFramebufferStatus(uint target);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GlReadPixels(int x, int y, int w, int h, uint format, uint type, nint data);

    private readonly nint opengl32;
    private nint hwnd, hdc, hglrc;
    private GlBind? bindFramebuffer;
    private GlReadPixels? readPixels;
    private byte[] readScratch = [];

    public uint Framebuffer { get; private set; }

    public string Version { get; private set; } = "";

    private WglContext()
    {
        opengl32 = NativeLibrary.Load("opengl32.dll");
    }

    /// <summary>Creates and makes current a context of at least major.minor; core profile when requested.
    /// The step-by-step sequencing and failure-cleanup ordering (never leak a window/HDC/legacy context
    /// when a driver can't create the requested GL version) lives in Tallgrass.Core.
    /// WglContextCreationSequence (task R3) — this method only supplies the real WGL/GDI calls.</summary>
    public static WglContext Create(int major, int minor, bool coreProfile)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("WGL OpenGL contexts are only supported on Windows.");
        }

        var ctx = new WglContext();
        var handles = WglContextCreationSequence.Create(new NativeCalls(), major, minor, coreProfile);
        ctx.hwnd = handles.Hwnd;
        ctx.hdc = handles.Hdc;
        ctx.hglrc = handles.Hglrc;
        ctx.Version = Marshal.PtrToStringAnsi(glGetString(0x1F02)) + " / " + Marshal.PtrToStringAnsi(glGetString(0x1F01));
        return ctx;
    }

    /// <summary>The real WGL/GDI calls behind IWglNativeCalls, for the one real WglContext.Create ever
    /// drives (a fake stands in for tests — see WglContextCreationSequenceTests).</summary>
    private sealed class NativeCalls : IWglNativeCalls
    {
        public nint CreateWindow() => CreateWindowExW(0, "STATIC", "tallgrass-gl", 0, 0, 0, 16, 16, 0, 0, 0, 0);

        public nint GetDeviceContext(nint hwnd) => GetDC(hwnd);

        public int ChoosePixelFormat(nint hdc)
        {
            pfd = new PixelFormatDescriptor
            {
                Size = (ushort)Marshal.SizeOf<PixelFormatDescriptor>(),
                Version = 1,
                Flags = 0x4 | 0x20 | 0x1, // DRAW_TO_WINDOW | SUPPORT_OPENGL | DOUBLEBUFFER
                ColorBits = 32,
                DepthBits = 24,
                StencilBits = 8,
            };
            return WglContext.ChoosePixelFormat(hdc, ref pfd);
        }

        public bool SetPixelFormat(nint hdc, int format) => WglContext.SetPixelFormat(hdc, format, ref pfd);

        public nint CreateLegacyContext(nint hdc) => wglCreateContext(hdc);

        public bool MakeCurrent(nint hdc, nint hglrc) => wglMakeCurrent(hdc, hglrc);

        public nint GetCreateContextAttribsArb() => wglGetProcAddress("wglCreateContextAttribsARB");

        public nint CreateModernContext(nint hdc, nint createContextAttribsArb, int major, int minor, bool coreProfile)
        {
            int[] attribs = [0x2091, major, 0x2092, minor, 0x9126, coreProfile ? 0x1 : 0x2, 0];
            return Marshal.GetDelegateForFunctionPointer<WglCreateContextAttribsArb>(createContextAttribsArb)(hdc, 0, attribs);
        }

        public void DeleteContext(nint hglrc) => wglDeleteContext(hglrc);

        public void ReleaseDeviceContext(nint hwnd, nint hdc) => _ = ReleaseDC(hwnd, hdc);

        public void DestroyWindow(nint hwnd) => WglContext.DestroyWindow(hwnd);

        private PixelFormatDescriptor pfd;
    }

    /// <summary>libretro get_proc_address: wglGetProcAddress, falling back to opengl32 exports for GL 1.1 entry points.</summary>
    public nint GetProcAddress(string name)
    {
        var p = wglGetProcAddress(name);
        if (p is 0 or 1 or 2 or 3 or -1)
        {
            p = NativeLibrary.TryGetExport(opengl32, name, out var e) ? e : 0;
        }

        return p;
    }

    /// <summary>RGBA8 color + depth24/stencil8 FBO that the core renders into (libretro get_current_framebuffer).</summary>
    public void CreateFramebuffer(int width, int height)
    {
        Get<GlGen>("glGenFramebuffers")(1, out var fbo);
        Get<GlBind>("glBindFramebuffer")(GlFramebuffer, fbo);
        Get<GlGen>("glGenTextures")(1, out var tex);
        Get<GlBind>("glBindTexture")(GlTexture2D, tex);
        Get<GlTexImage2D>("glTexImage2D")(GlTexture2D, 0, (int)GlRgba8, width, height, 0, GlRgba, GlUnsignedByte, 0);
        Get<GlFramebufferTexture2D>("glFramebufferTexture2D")(GlFramebuffer, GlColorAttachment0, GlTexture2D, tex, 0);
        Get<GlGen>("glGenRenderbuffers")(1, out var rb);
        Get<GlBind>("glBindRenderbuffer")(GlRenderbuffer, rb);
        Get<GlRenderbufferStorage>("glRenderbufferStorage")(GlRenderbuffer, GlDepth24Stencil8, width, height);
        Get<GlFramebufferRenderbuffer>("glFramebufferRenderbuffer")(GlFramebuffer, GlDepthStencilAttachment, GlRenderbuffer, rb);
        var status = Get<GlCheckFramebufferStatus>("glCheckFramebufferStatus")(GlFramebuffer);
        if (status != GlFramebufferComplete)
        {
            throw new InvalidOperationException($"FBO incomplete: 0x{status:X}");
        }

        Framebuffer = fbo;
    }

    /// <summary>Reads width x height from the FBO as top-down BGRA rows (= libretro XRGB8888 in memory).</summary>
    public unsafe void ReadFrame(int width, int height, byte[] dest)
    {
        bindFramebuffer ??= Get<GlBind>("glBindFramebuffer");
        readPixels ??= Get<GlReadPixels>("glReadPixels");
        bindFramebuffer(GlFramebuffer, Framebuffer);
        var stride = width * 4;
        var needed = stride * height;
        if (readScratch.Length < needed)
        {
            readScratch = new byte[needed];
        }

        fixed (byte* ptr = readScratch)
        {
            readPixels(0, 0, width, height, GlBgra, GlUnsignedByte, (nint)ptr);
        }

        for (var y = 0; y < height; y++)
        {
            Buffer.BlockCopy(readScratch, (height - 1 - y) * stride, dest, y * stride, stride); // GL rows are bottom-up
        }
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            if (hglrc != 0)
            {
                wglMakeCurrent(0, 0);
                wglDeleteContext(hglrc);
                hglrc = 0;
            }

            if (hwnd != 0)
            {
                _ = ReleaseDC(hwnd, hdc);
                _ = DestroyWindow(hwnd);
                hwnd = 0;
            }
        }

        if (opengl32 != 0)
        {
            NativeLibrary.Free(opengl32);
        }
    }

    private T Get<T>(string name) where T : Delegate
    {
        var p = GetProcAddress(name);
        return p == 0 ? throw new InvalidOperationException("missing GL entry point " + name) : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelFormatDescriptor
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift;
        public byte AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits, DepthBits, StencilBits, AuxBuffers, LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint hwnd, nint hdc);

    [LibraryImport("gdi32.dll")]
    private static partial int ChoosePixelFormat(nint hdc, ref PixelFormatDescriptor pfd);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetPixelFormat(nint hdc, int format, ref PixelFormatDescriptor pfd);

    [LibraryImport("opengl32.dll")]
    private static partial nint wglCreateContext(nint hdc);

    [LibraryImport("opengl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool wglMakeCurrent(nint hdc, nint hglrc);

    [LibraryImport("opengl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool wglDeleteContext(nint hglrc);

    [LibraryImport("opengl32.dll", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint wglGetProcAddress(string name);

    [LibraryImport("opengl32.dll")]
    private static partial nint glGetString(uint name);
}
