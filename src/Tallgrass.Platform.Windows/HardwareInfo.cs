using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace Tallgrass.Platform.Windows;

/// <summary>Plain-text summary of the machine (CPU, GPU, RAM, OS) for test reports.</summary>
public static class HardwareInfo
{
    public static string Describe()
    {
        var sb = new StringBuilder();
        var ramGb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024.0 * 1024 * 1024);
        sb.AppendLine(CultureInfo.InvariantCulture, $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Runtime: .NET {Environment.Version}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Logical CPUs: {Environment.ProcessorCount}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"RAM: {ramGb:F1} GB");
        if (OperatingSystem.IsWindows())
        {
            AppendWindows(sb);
        }

        return sb.ToString();
    }

    [SupportedOSPlatform("windows")]
    private static void AppendWindows(StringBuilder sb)
    {
        var cpu = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string;
        sb.AppendLine(CultureInfo.InvariantCulture, $"CPU: {cpu?.Trim() ?? "unknown"}");
        var nt = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        sb.AppendLine(CultureInfo.InvariantCulture, $"Windows: {Registry.GetValue(nt, "ProductName", "?")} {Registry.GetValue(nt, "DisplayVersion", "")} build {Registry.GetValue(nt, "CurrentBuild", "?")}");

        // Display adapters: one subkey per adapter under the display device class.
        using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        if (cls is null)
        {
            return;
        }

        foreach (var name in cls.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
        {
            using var k = cls.OpenSubKey(name);
            if (k?.GetValue("DriverDesc") is string gpu)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"GPU: {gpu} (driver {k.GetValue("DriverVersion")})");
            }
        }
    }
}
