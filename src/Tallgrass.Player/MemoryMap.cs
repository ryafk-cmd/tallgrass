using System.Globalization;
using System.Runtime.InteropServices;

namespace Tallgrass.Player;

/// <summary>Task V200-27c: the process's committed private memory per allocation (VirtualQuery over the address space), so a
/// startup memory figure can be split into the blocks a core allocated (a 128 MB ROM copy shows as one 128 MB allocation).
/// Windows only; elsewhere the snapshot is empty.</summary>
internal static partial class MemoryMap
{
    private const uint MemCommit = 0x1000;
    private const uint MemPrivate = 0x20000;

    /// <summary>Committed private bytes per allocation base.</summary>
    public static Dictionary<long, long> Snapshot()
    {
        var map = new Dictionary<long, long>();
        if (!OperatingSystem.IsWindows())
        {
            return map;
        }

        var size = (nuint)Marshal.SizeOf<MemoryBasicInformation>();
        nint address = 0;
        while (VirtualQuery(address, out var info, size) != 0)
        {
            if (info.State == MemCommit && info.Type == MemPrivate)
            {
                var key = (long)info.AllocationBase;
                map[key] = map.GetValueOrDefault(key) + (long)info.RegionSize;
            }

            var next = (long)info.BaseAddress + (long)info.RegionSize;
            if (next <= (long)address || info.RegionSize == 0)
            {
                break;
            }

            address = (nint)next;
        }

        return map;
    }

    /// <summary>MB each allocation added from <paramref name="before"/> to <paramref name="after"/> (new or grown by at least
    /// <paramref name="minMb"/>), largest first.</summary>
    public static IReadOnlyList<double> Grown(IReadOnlyDictionary<long, long> before, IReadOnlyDictionary<long, long> after, double minMb) =>
        [.. after.Select(a => (a.Value - before.GetValueOrDefault(a.Key)) / 1048576.0).Where(mb => mb >= minMb).OrderByDescending(mb => mb)];

    /// <summary>One INFO line part: "allocations of 4 MB or more added: 128.0, 128.0 MB (256.0 MB)".</summary>
    public static string Describe(IReadOnlyList<double> grown, double minMb) =>
        string.Create(CultureInfo.InvariantCulture,
            $"private allocations of {minMb:0} MB or more added: {(grown.Count == 0 ? "none" : string.Join(", ", grown.Select(mb => mb.ToString("0.0", CultureInfo.InvariantCulture))) + " MB")} ({grown.Sum():0.0} MB)");

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nuint VirtualQuery(nint address, out MemoryBasicInformation info, nuint length);
}
