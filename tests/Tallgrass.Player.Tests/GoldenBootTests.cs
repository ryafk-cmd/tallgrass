using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-27 B7: melonDS DS keeps Wi-Fi settings in "melonDS DS/wfcsettings.bin" under the core's system folder. A Player
/// session's file must never reach a golden run: golden boot's DS entries use their own per-run folder, emptied before the core loads.</summary>
public class GoldenBootTests
{
    [Fact]
    public void GoldenIgnoresStaleWfcSettings()
    {
        var play = Path.Combine(TempScratch.Shared("play"), "0123456789ABCDEF", "melonDS DS");
        Directory.CreateDirectory(play);
        var junk = Path.Combine(play, "wfcsettings.bin");
        File.WriteAllBytes(junk, Enumerable.Repeat((byte)0xA5, 64).ToArray());
        try
        {
            foreach (var kind in new[] { "golden-boot-ds", "golden-boot-ds-continue" })
            {
                var golden = TempScratch.ForRun(kind);
                Assert.False(golden.StartsWith(TempScratch.Shared("play"), StringComparison.OrdinalIgnoreCase), golden);
                Assert.False(File.Exists(Path.Combine(golden, "melonDS DS", "wfcsettings.bin")));
            }

            // Both DS entries delete their folder before the core loads (GoldenBoot.RunDs, RunDsContinue).
            var source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Tallgrass.Player", "GoldenBoot.cs"));
            foreach (var kind in new[] { "\"golden-boot-ds\"", "\"golden-boot-ds-continue\"" })
            {
                var at = source.IndexOf("TempScratch.ForRun(" + kind + ")", StringComparison.Ordinal);
                Assert.True(at > 0, kind);
                var load = source.IndexOf("core.Load(dsCore, scratch)", at, StringComparison.Ordinal);
                var delete = source.IndexOf("Directory.Delete(scratch, recursive: true)", at, StringComparison.Ordinal);
                Assert.InRange(delete, at, load);
            }
        }
        finally
        {
            File.Delete(junk);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Tallgrass.sln not found");
    }
}
