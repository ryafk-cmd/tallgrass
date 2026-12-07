using System.Runtime.InteropServices;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-21: the A/B switches for the play loop, <c>--qos on|off</c> (default off) and
/// <c>--display-sync on|off</c> (default off; "on" is refused until the display-sync loop exists).</summary>
internal static class PlaySwitches
{
    public const string QosFlag = "--qos";
    public const string DisplaySyncFlag = "--display-sync";
    public const string DisplaySyncNotBuilt = "--display-sync on is not built yet (V200-21 part 2); run without it or with --display-sync off";

    /// <summary>The <c>--qos</c> value; false when absent. Throws <see cref="ArgumentException"/> on a bad value, and
    /// when <c>--display-sync on</c> is asked for (not built yet: refused, never ignored).</summary>
    public static bool ParseQos(string[] args)
    {
        if (OnOff(args, DisplaySyncFlag) == true)
        {
            throw new ArgumentException(DisplaySyncNotBuilt);
        }

        return OnOff(args, QosFlag) ?? false;
    }

    private static bool? OnOff(string[] args, string flag)
    {
        var i = Array.IndexOf(args, flag);
        if (i < 0)
        {
            return null;
        }

        return i + 1 < args.Length ? args[i + 1] switch
        {
            "on" => true,
            "off" => false,
            _ => throw new ArgumentException($"{flag} needs on or off"),
        } : throw new ArgumentException($"{flag} needs on or off");
    }
}

/// <summary>Task V200-21: the OS calls PlayQos makes, behind a seam so tests never change the real machine.</summary>
internal interface IPlayQosApi
{
    /// <summary>timeBeginPeriod(1); true when it succeeded.</summary>
    bool BeginTimerPeriod();

    /// <summary>timeEndPeriod(1), only after a successful <see cref="BeginTimerPeriod"/>.</summary>
    void EndTimerPeriod();

    /// <summary>Opt this process out of power throttling (execution speed and timer-resolution ignoring).</summary>
    bool OptOutOfPowerThrottling();

    /// <summary>Hand power throttling back to Windows (the default).</summary>
    void RestorePowerThrottling();

    /// <summary>Raise the calling thread one priority step; true when it succeeded.</summary>
    bool RaiseThreadPriority();

    /// <summary>Put the calling thread's priority back to what it was before <see cref="RaiseThreadPriority"/>.</summary>
    void RestoreThreadPriority();
}

/// <summary>
/// Task V200-21 (B6): Windows "quality of service" for the play loop, per process, all undone on Dispose: a 1 ms timer
/// period (timeBeginPeriod), no power throttling (SetProcessInformation ProcessPowerThrottling) and the loop thread one
/// priority step up (AboveNormal). One step up, not MMCSS "Games": MMCSS can lift a thread into the real-time priority
/// band, where a busy core thread could starve SDL's audio thread and the rest of the PC; one step is the smallest change
/// that still wins ties against normal-priority work, needs no extra DLL and is undone by setting it back. A call that
/// fails is skipped (play goes on) and the report says which calls succeeded. Create and Dispose on the loop thread.
/// </summary>
internal sealed class PlayQos : IDisposable
{
    private readonly IPlayQosApi api;
    private bool undone;

    private PlayQos(IPlayQosApi api)
    {
        this.api = api;
        TimerPeriod = Try(api.BeginTimerPeriod);
        PowerThrottlingOff = Try(api.OptOutOfPowerThrottling);
        ThreadPriorityRaised = Try(api.RaiseThreadPriority);
    }

    public bool TimerPeriod { get; }

    public bool PowerThrottlingOff { get; }

    public bool ThreadPriorityRaised { get; }

    /// <summary>Applies everything through <paramref name="api"/> (the real Windows calls when null).</summary>
    public static PlayQos Apply(IPlayQosApi? api = null) => new(api ?? new WindowsPlayQosApi());

    /// <summary>"timer 1 ms ok, power throttling off ok, loop thread above normal FAILED" style summary.</summary>
    public string Summary =>
        $"timer 1 ms {Ok(TimerPeriod)}, power throttling off {Ok(PowerThrottlingOff)}, loop thread above normal {Ok(ThreadPriorityRaised)}";

    /// <summary>The play-report.txt line.</summary>
    public string ReportLine => "play qos: on; " + Summary;

    /// <summary>Undoes only what succeeded, newest first; safe to call twice.</summary>
    public void Dispose()
    {
        if (undone)
        {
            return;
        }

        undone = true;
        if (ThreadPriorityRaised)
        {
            Try(() => { api.RestoreThreadPriority(); return true; });
        }

        if (PowerThrottlingOff)
        {
            Try(() => { api.RestorePowerThrottling(); return true; });
        }

        if (TimerPeriod)
        {
            Try(() => { api.EndTimerPeriod(); return true; });
        }
    }

    private static string Ok(bool done) => done ? "ok" : "FAILED";

    private static bool Try(Func<bool> call)
    {
        try
        {
            return call();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or System.Threading.ThreadStateException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}

/// <summary>Task V200-21: the real Windows calls for <see cref="PlayQos"/>; every call is false off Windows.</summary>
internal sealed partial class WindowsPlayQosApi : IPlayQosApi
{
    private const int ProcessPowerThrottling = 4;              // PROCESS_INFORMATION_CLASS
    private const uint PowerThrottlingCurrentVersion = 1;
    private const uint ExecutionSpeed = 0x1;                   // PROCESS_POWER_THROTTLING_EXECUTION_SPEED
    private const uint IgnoreTimerResolution = 0x4;            // PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION
    private ThreadPriority? oldPriority;

    public bool BeginTimerPeriod() => OperatingSystem.IsWindows() && timeBeginPeriod(1) == 0;

    public void EndTimerPeriod() => _ = timeEndPeriod(1); // nothing to do if it fails: the period ends with the process

    // ControlMask names the policies this process sets itself; StateMask 0 = throttling off for them.
    public bool OptOutOfPowerThrottling() => OperatingSystem.IsWindows() && SetThrottling(ExecutionSpeed | IgnoreTimerResolution);

    // ControlMask 0 = Windows decides again (the default every process starts with).
    public void RestorePowerThrottling() => SetThrottling(0);

    public bool RaiseThreadPriority()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var thread = Thread.CurrentThread;
        var before = thread.Priority;
        if (before == ThreadPriority.Highest)
        {
            return false;
        }

        thread.Priority = before + 1;
        oldPriority = before;
        return thread.Priority == before + 1;
    }

    public void RestoreThreadPriority()
    {
        if (oldPriority is { } p)
        {
            Thread.CurrentThread.Priority = p;
            oldPriority = null;
        }
    }

    private static unsafe bool SetThrottling(uint controlMask)
    {
        var state = new PowerThrottlingState { Version = PowerThrottlingCurrentVersion, ControlMask = controlMask, StateMask = 0 };
        return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, &state, (uint)sizeof(PowerThrottlingState));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [LibraryImport("winmm.dll")]
    private static partial uint timeBeginPeriod(uint period);

    [LibraryImport("winmm.dll")]
    private static partial uint timeEndPeriod(uint period);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetProcessInformation(nint process, int informationClass, void* information, uint size);
}
