using System.Runtime.InteropServices;

namespace Tallgrass.Core;

/// <summary>Task V1-12: asks a libretro core for its own name and version (retro_get_system_info) so the diagnostics text can
/// say which mGBA build is running. The library is loaded only long enough to read the two strings; no game or video setup.</summary>
public static unsafe class CoreInfo
{
    /// <summary>"mGBA 0.11-dev" style text, or null when the file cannot be loaded as a libretro core here.</summary>
    public static string? Describe(string corePath)
    {
        nint library = 0;
        try
        {
            library = NativeLibrary.Load(corePath);
            if (!NativeLibrary.TryGetExport(library, "retro_get_system_info", out var export))
            {
                return null;
            }

            // struct retro_system_info { const char* library_name; const char* library_version; ... } (32 bytes; 64 is plenty).
            var info = stackalloc nint[8];
            ((delegate* unmanaged[Cdecl]<nint*, void>)export)(info);
            var name = Marshal.PtrToStringUTF8(info[0]);
            var version = Marshal.PtrToStringUTF8(info[1]);
            return string.IsNullOrWhiteSpace(name) ? null : $"{name} {version}".Trim();
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or ArgumentException)
        {
            return null;
        }
        finally
        {
            if (library != 0)
            {
                NativeLibrary.Free(library);
            }
        }
    }
}
