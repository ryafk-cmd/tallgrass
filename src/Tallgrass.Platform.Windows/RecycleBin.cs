using System.Runtime.InteropServices;

namespace Tallgrass.Platform.Windows;

/// <summary>Task V119-6: sends a file to the Windows Recycle Bin, so a delete in the app can be undone from Explorer.</summary>
public static class RecycleBin
{
    private const uint FoDelete = 0x3;
    private const ushort FofSilent = 0x4;
    private const ushort FofNoConfirmation = 0x10;
    private const ushort FofAllowUndo = 0x40;
    private const ushort FofNoErrorUi = 0x400;
    private const ushort FofWantNukeWarning = 0x4000;

    /// <summary>True when the file went to the bin. False (and the file stays) when this is not Windows, the file is missing or Windows
    /// refused. A drive that cannot take a bin (USB, network, bin switched off) would delete for good, so the shell is told to ask
    /// first (FOF_WANTNUKEWARNING); a "no" there leaves the file where it is.</summary>
    public static bool Send(string path) => Send(path, confirmPermanent: true);

    /// <summary>Internal overload allowing tests to disable permanent-delete confirmation prompts (<c>FOF_NOCONFIRMATION</c> without
    /// <c>FOF_WANTNUKEWARNING</c>) so automated runs never hang on a modal Windows shell dialog when the Recycle Bin is set to delete immediately.</summary>
    internal static bool Send(string path, bool confirmPermanent)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return false;
        }

        try
        {
            var flags = confirmPermanent
                ? (ushort)(FofAllowUndo | FofWantNukeWarning | FofSilent | FofNoErrorUi)
                : (ushort)(FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi);
            var op = new ShFileOpStruct
            {
                Func = FoDelete,
                From = Path.GetFullPath(path) + "\0\0",
                Flags = flags,
            };
            return SHFileOperationW(ref op) == 0 && !op.AnyOperationsAborted && !File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOpStruct op);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr Hwnd;
        public uint Func;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string From;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool AnyOperationsAborted;
        public IntPtr NameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? ProgressTitle;
    }
}
