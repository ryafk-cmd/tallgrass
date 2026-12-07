using System.Globalization;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Collects pass/fail checks and renders them as the plain-text self-test report.</summary>
public sealed class SelfTest
{
    private readonly List<(string Name, bool Passed, string Detail)> results = [];

    public int Failed => results.Count(r => !r.Passed);

    public int Passed => results.Count(r => r.Passed);

    public void Check(string name, Func<string> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        try
        {
            results.Add((name, true, check()));
        }
#pragma warning disable CA1031 // a self-test must record every failure, whatever its type
        catch (Exception ex)
#pragma warning restore CA1031
        {
            results.Add((name, false, ex.GetType().Name + ": " + ex.Message));
        }
    }

    public string Render(DateTimeOffset now)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Tallgrass self-test {now:yyyy-MM-dd HH:mm:ss zzz}");
        foreach (var (name, passed, detail) in results)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{(passed ? "PASS" : "FAIL")} {name}: {detail}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"RESULT {(Failed == 0 ? "PASSED" : "FAILED")} passed={Passed} failed={Failed}");
        return sb.ToString();
    }
}
