namespace Tallgrass.Core;

/// <summary>The native WGL/GDI calls a headless GL context's creation sequence needs (task R3), abstracted
/// so the failure/cleanup ordering can be tested without a real GPU, window, or native call. 0 means "the
/// call failed" throughout, matching how the real Win32/WGL APIs report failure (a null HWND/HDC/HGLRC).
/// Tallgrass.Player.Libretro.WglContext is the real implementation; tests use a fake.</summary>
public interface IWglNativeCalls
{
    nint CreateWindow();

    nint GetDeviceContext(nint hwnd);

    int ChoosePixelFormat(nint hdc);

    bool SetPixelFormat(nint hdc, int format);

    nint CreateLegacyContext(nint hdc);

    bool MakeCurrent(nint hdc, nint hglrc);

    nint GetCreateContextAttribsArb();

    nint CreateModernContext(nint hdc, nint createContextAttribsArb, int major, int minor, bool coreProfile);

    void DeleteContext(nint hglrc);

    void ReleaseDeviceContext(nint hwnd, nint hdc);

    void DestroyWindow(nint hwnd);
}

/// <summary>The window/HDC/context a successful sequence produced, for the caller to keep using and
/// eventually clean up itself (WglContext.Dispose already does this correctly — only creation-time partial
/// failure was ever the leak).</summary>
public readonly record struct WglContextHandles(nint Hwnd, nint Hdc, nint Hglrc);

/// <summary>Drives IWglNativeCalls through the exact steps a headless WGL context needs, in order — the
/// sequencing/cleanup-ordering logic task R3 extracts out of WglContext.cs to narrow the Phase 0 reviewer's
/// item 3 (a resource leak when context creation fails partway through) to its smallest possible
/// Windows-only remainder. Every step that succeeds is undone, in reverse order, the moment a later step
/// fails, so a driver that can't create the requested GL version never leaks a window, device context, or
/// legacy context — only the real WGL/GDI calls themselves (behind IWglNativeCalls) stay untested here.
/// </summary>
public static class WglContextCreationSequence
{
    public static WglContextHandles Create(IWglNativeCalls calls, int major, int minor, bool coreProfile)
    {
        ArgumentNullException.ThrowIfNull(calls);
        nint hwnd = 0, hdc = 0, legacy = 0, hglrc = 0;
        try
        {
            hwnd = calls.CreateWindow();
            if (hwnd == 0)
            {
                throw new InvalidOperationException("CreateWindowEx failed");
            }

            hdc = calls.GetDeviceContext(hwnd);
            if (hdc == 0)
            {
                throw new InvalidOperationException("GetDC failed");
            }

            var format = calls.ChoosePixelFormat(hdc);
            if (format == 0 || !calls.SetPixelFormat(hdc, format))
            {
                throw new InvalidOperationException("no usable pixel format");
            }

            // A legacy context is needed first, only to fetch wglCreateContextAttribsARB.
            legacy = calls.CreateLegacyContext(hdc);
            if (legacy == 0)
            {
                throw new InvalidOperationException("could not create a legacy GL context");
            }

            if (!calls.MakeCurrent(hdc, legacy))
            {
                throw new InvalidOperationException("wglMakeCurrent (legacy) failed");
            }

            var createAttribs = calls.GetCreateContextAttribsArb();
            if (createAttribs == 0)
            {
                throw new InvalidOperationException("driver lacks wglCreateContextAttribsARB");
            }

            hglrc = calls.CreateModernContext(hdc, createAttribs, major, minor, coreProfile);
            calls.MakeCurrent(0, 0);
            calls.DeleteContext(legacy);
            legacy = 0; // already cleaned up on every path from here, success or failure

            if (hglrc == 0 || !calls.MakeCurrent(hdc, hglrc))
            {
                throw new InvalidOperationException($"could not create a GL {major}.{minor} context");
            }

            return new WglContextHandles(hwnd, hdc, hglrc);
        }
        catch
        {
            if (hglrc != 0)
            {
                calls.MakeCurrent(0, 0);
                calls.DeleteContext(hglrc);
            }

            if (legacy != 0)
            {
                calls.MakeCurrent(0, 0);
                calls.DeleteContext(legacy);
            }

            if (hdc != 0)
            {
                calls.ReleaseDeviceContext(hwnd, hdc);
            }

            if (hwnd != 0)
            {
                calls.DestroyWindow(hwnd);
            }

            throw;
        }
    }
}
