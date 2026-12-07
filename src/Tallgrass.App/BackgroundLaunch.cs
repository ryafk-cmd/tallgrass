using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>Task OPS-11 (Ryan 14 Oct 2026, "a tonne of screen flickering"): when a test script starts the app
/// (tools/win/behind-lib.ps1 sets <c>TALLGRASS_BACKGROUND=1</c>), the main window opens off-screen and never activates, so it
/// can't take Ryan's focus or show over his windows for a frame. A normal launch has no flag and is unchanged.</summary>
internal static partial class BackgroundLaunch
{
    public const string EnvVar = "TALLGRASS_BACKGROUND";
    public static readonly PixelPoint OffScreen = new(-20000, -20000);

    public static bool Requested => Environment.GetEnvironmentVariable(EnvVar) == "1";

    /// <summary>Task V200-1: the window state the TV screen asks for. A normal launch goes full screen; a script launch keeps the
    /// window as it is, because full screen would move the off-screen window onto Ryan's monitor.</summary>
    public static WindowState TvWindowState(bool background, WindowState current) => background ? current : WindowState.FullScreen;

    /// <summary>Call before the window is first shown.</summary>
    public static void Apply(Window window)
    {
        if (!Requested) return;
        window.ShowActivated = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = OffScreen;
        // Show() puts a Manual window back at (0,0) on Avalonia 12.1 (measured S634), so move it again once it is open.
        window.Opened += (_, _) => window.Position = OffScreen;
        if (OperatingSystem.IsWindows()) BlockActivation();
    }

    // Every UI Automation pattern call (Invoke, Toggle, SetValue, scroll) makes Windows activate the target window, even a
    // disabled or WS_EX_NOACTIVATE one, from either UIA client (measured S635/S636). A CBT hook on the UI thread is asked
    // before any window of that thread activates; in background mode it says no. By then Windows has already moved the
    // foreground to this app (so no window would be active and Ryan's keys would go nowhere), so it also hands the
    // foreground straight back to the last window of another app, tracked with a foreground WinEvent hook.
    private static nint _hook, _lastForeign;

    internal static bool ActivationBlocked => _hook != 0;

    private static unsafe void BlockActivation()
    {
        if (_hook != 0) return;
        _lastForeign = GetForegroundWindow();
        SetWinEventHook(EventSystemForeground, EventSystemForeground, 0,
            (nint)(delegate* unmanaged<nint, uint, nint, int, int, uint, uint, void>)&ForegroundChanged, 0, 0, WineventSkipOwnProcess);
        _hook = SetWindowsHookExW(WhCbt, (nint)(delegate* unmanaged<int, nint, nint, nint>)&CbtProc, 0, GetCurrentThreadId());
    }

    private const int WhCbt = 5, HcbtActivate = 5;
    private const uint EventSystemForeground = 3, WineventSkipOwnProcess = 2;

    [UnmanagedCallersOnly]
    private static void ForegroundChanged(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd != 0) _lastForeign = hwnd;
    }

    [UnmanagedCallersOnly]
    private static nint CbtProc(int code, nint wParam, nint lParam)
    {
        if (code != HcbtActivate) return CallNextHookEx(0, code, wParam, lParam);
        var back = _lastForeign != 0 && SetForegroundWindow(_lastForeign);
        var probe = Environment.GetEnvironmentVariable("TALLGRASS_CBT_PROBE");
        if (!string.IsNullOrEmpty(probe))
            File.AppendAllText(probe, $"{DateTime.Now:HH:mm:ss.fff} activate {wParam:X} back={_lastForeign:X} ok={back} fg={GetForegroundWindow():X}\n");
        return 1;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(uint eventMin, uint eventMax, nint hmod, nint proc, uint pid, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowsHookExW(int idHook, nint lpfn, nint hmod, uint dwThreadId);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
