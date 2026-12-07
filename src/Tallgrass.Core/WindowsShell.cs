using System.Runtime.InteropServices;

namespace Tallgrass.Core;

/// <summary>Windows-only helpers for the two GUI-subsystem executables (task V1-10, no console window): a message box for
/// failures the user must see, and console output for the command-line verbs the scripts and tests run.</summary>
public static partial class WindowsShell
{
    private const int StdOutput = -11;
    private const int StdError = -12;
    private const uint AttachParentProcess = 0xFFFFFFFF;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareWrite = 0x2;
    private const uint OpenExisting = 3;
    private const uint MbOk = 0x0;
    private const uint MbIconError = 0x10;
    private const int SwRestore = 9;

    /// <summary>A WinExe has no console, so Console.Write goes nowhere unless the output was redirected. For the command-line
    /// verbs, attach to the parent console (cmd, PowerShell, Git Bash) so text still shows. Harmless if already redirected.</summary>
    public static void AttachParentConsole()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var handle = GetStdHandle(StdOutput);
        if (handle != nint.Zero && handle != -1)
        {
            return;
        }

        if (!AttachConsole(AttachParentProcess))
        {
            return;
        }

        var con = CreateFileW("CONOUT$", GenericWrite, FileShareWrite, nint.Zero, OpenExisting, 0, nint.Zero);
        if (con == -1)
        {
            return;
        }

        SetStdHandle(StdOutput, con);
        SetStdHandle(StdError, con);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
    }

    /// <summary>Task OPS-9: for scripted and unattended runs (--script, --golden, --soak, ...). Tells Windows not to show the
    /// "Application Error" / fault dialog when this process dies, because a modal box in an unattended run blocks the whole
    /// lane until someone closes it (9 Oct 06:47). The crash handler still writes the crash file; this only removes the box.</summary>
    public static void SuppressErrorBoxes()
    {
        if (OperatingSystem.IsWindows())
        {
            _ = SetErrorMode(SemFailCriticalErrors | SemNoGpFaultErrorBox | SemNoOpenFileErrorBox);
        }
    }

    private const uint SemFailCriticalErrors = 0x1;
    private const uint SemNoGpFaultErrorBox = 0x2;
    private const uint SemNoOpenFileErrorBox = 0x8000;

    [LibraryImport("kernel32.dll")]
    private static partial uint SetErrorMode(uint mode);

    /// <summary>Shows an error box (Windows only; elsewhere writes to stderr). Blocks until dismissed.</summary>
    public static void ShowError(string title, string message)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = MessageBoxW(nint.Zero, message, title, MbOk | MbIconError);
        }
        else
        {
            Console.Error.WriteLine(title + ": " + message);
        }
    }

    /// <summary>Task V1-15: brings an existing top-level window with this exact title to the front - the single-
    /// instance guard's "found another instance, hand it the focus" step. False if no such window exists (this
    /// is the only instance) or off Windows.</summary>
    public static bool ActivateWindow(string title)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var hwnd = FindWindowW(null, title);
        if (hwnd == nint.Zero)
        {
            return false;
        }

        ShowWindow(hwnd, SwRestore);
        SetForegroundWindow(hwnd);
        return true;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int which);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetStdHandle(int which, nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint processId);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint owner, string text, string title, uint type);

    /// <summary>V142-1: sets a window's native title (WM_SETTEXT). The App's extended title bar left it empty. False off Windows.</summary>
    public static bool SetWindowTitle(nint hwnd, string title) => OperatingSystem.IsWindows() && hwnd != nint.Zero && SetWindowTextW(hwnd, title);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowTextW(nint hwnd, string text);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowW(string? className, string windowName);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);
}
