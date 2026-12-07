using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Tallgrass.App;

/// <summary>Task V17-5b: the short fade between pages. It follows the Windows "Show animations" setting, so it is off whenever
/// Windows animations are off. Tests switch it off (<see cref="Enabled"/>) so pictures and assertions never see a half-faded page.</summary>
internal static class PageFade
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    /// <summary>Null means "ask Windows"; tests and tools set true or false.</summary>
    internal static bool? Enabled { get; set; }

    /// <summary>How many fades have started (a fade transition hides the real value, so tests count starts and read the class).</summary>
    internal static int Started { get; private set; }

    /// <summary>Task V115-QA6: the Reduce Motion setting; wins over Windows and over <see cref="Enabled"/>.</summary>
    internal static bool ReduceMotion { get; set; }

    internal static bool IsOn => !ReduceMotion && (Enabled ?? WindowsAnimationsOn());

    /// <summary>Marks the host "fading" (transparent, see Theme/Tallgrass.axaml); the transition in the same theme fades it back in on the next dispatch.</summary>
    internal static void Play(Control host)
    {
        if (!IsOn)
        {
            host.Classes.Set("fading", false);
            return;
        }

        Started++;
        host.Classes.Set("fading", true);
        Dispatcher.UIThread.Post(() => host.Classes.Set("fading", false), DispatcherPriority.Background);
    }

    private static bool WindowsAnimationsOn()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            return SystemParametersInfo(SpiGetClientAreaAnimation, 0, out var on, 0) && on;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
}
