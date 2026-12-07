using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V143-3: the printable Living Dex sheet (one HTML page, grouped by generation, have and want marked, written atomically).</summary>
public sealed class DexSheetTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 15, 3, 0, 0, TimeSpan.FromHours(11));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-sheet-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static DexScopeReport National()
    {
        var input = new LivingDexInput(
            [new DexHolding(25, false, true, "POKEMON RED"), new DexHolding(4, false, true, "Vault"), new DexHolding(122, false, true, "Vault")],
            [new DexCaught("POKEMON RED", new HashSet<int> { 1, 4, 25 })]);
        return LivingDex.National(LivingDex.Build(input));
    }

    private static WantList Wants(params int[] species)
    {
        var want = WantList.Empty;
        foreach (var s in species)
        {
            want.Add(s);
        }

        return want;
    }

    [Fact]
    public void EverySpeciesHasOneTickBoxUnderItsGeneration()
    {
        var html = DexSheet.Html(National(), WantList.Empty, T0);

        Assert.Equal(649, Count(html, "<li>"));
        Assert.Equal(5, Count(html, "<section>"));
        string[] headings = ["Gen 1 (Kanto)", "Gen 2 (Johto)", "Gen 3 (Hoenn)", "Gen 4 (Sinnoh)", "Gen 5 (Unova)"];
        var at = headings.Select(h => html.IndexOf("<h2>" + h, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, at);
        Assert.Equal(at.Order(), at);
        // The last of each generation sits before the next heading, the first after its own.
        Assert.True(html.IndexOf(">151</span>Mew<", StringComparison.Ordinal) < at[1]);
        Assert.True(html.IndexOf(">152</span>Chikorita<", StringComparison.Ordinal) > at[1]);
        Assert.Contains(">649</span>Genesect</li>", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Gen 1 (Kanto) <span class=\"count\">held 3 of 151</span></h2>", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Gen 2 (Johto) <span class=\"count\">held 0 of 100</span></h2>", html, StringComparison.Ordinal);
        Assert.Contains("15 Oct 2026 · held 3 of 649 · on the want list 0", html, StringComparison.Ordinal);
    }

    [Fact]
    public void HeldIsTickedCaughtAndWantAreMarkedInWords()
    {
        var html = DexSheet.Html(National(), Wants(150, 25), T0);

        Assert.Contains("<li><span class=\"box\">&#10003;</span><span class=\"num\">025</span>Pikachu <span class=\"tag want\">WANT</span></li>", html, StringComparison.Ordinal);
        Assert.Contains("<li><span class=\"box\">&#10003;</span><span class=\"num\">004</span>Charmander</li>", html, StringComparison.Ordinal);
        Assert.Contains("<li><span class=\"box\"></span><span class=\"num\">001</span>Bulbasaur <span class=\"tag\">caught</span></li>", html, StringComparison.Ordinal);
        Assert.Contains("<li><span class=\"box\"></span><span class=\"num\">150</span>Mewtwo <span class=\"tag want\">WANT</span></li>", html, StringComparison.Ordinal);
        Assert.Contains("<li><span class=\"box\"></span><span class=\"num\">007</span>Squirtle</li>", html, StringComparison.Ordinal);
        Assert.Equal(3, Count(html, "<span class=\"box\">&#10003;</span><span"));
        Assert.Contains("on the want list 2", html, StringComparison.Ordinal);
    }

    [Fact]
    public void NamesAreEscapedAndThePageNeedsNothingFromOutside()
    {
        var html = DexSheet.Html(National(), WantList.Empty, T0);

        Assert.Contains("<meta charset=\"utf-8\">", html, StringComparison.Ordinal);
        Assert.Contains(">083</span>" + System.Net.WebUtility.HtmlEncode(SpeciesFinder.NameOf(83)) + "</li>", html, StringComparison.Ordinal);
        Assert.Contains(">122</span>Mr. Mime</li>", html, StringComparison.Ordinal);
        Assert.Contains("@media print", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("url(", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExportWritesTheSheetBesideTheOtherExportsNeverOverwrites()
    {
        var first = DexSheet.Export(root, National(), Wants(150), T0);
        var second = DexSheet.Export(root, National(), Wants(150), T0);

        Assert.True(first.Ok, first.Message);
        var folder = CollectionExport.Folder(root);
        Assert.Equal(Path.Combine(folder, "Living Dex sheet 2026-10-15 0300.html"), first.File);
        Assert.Equal(Path.Combine(folder, "Living Dex sheet 2026-10-15 0300 (2).html"), second.File);
        Assert.Equal("Saved Living Dex sheet 2026-10-15 0300.html in the library's Exports folder. Open it in your browser and print it.", first.Message);
        Assert.Equal(DexSheet.Html(National(), Wants(150), T0), File.ReadAllText(first.File!));
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Fact]
    public void AnEmptyLibraryStillGetsABlankSheet()
    {
        var empty = LivingDex.National(LivingDex.Build(new LivingDexInput([], [])));
        var result = DexSheet.Export(root, empty, WantList.Empty, T0);

        Assert.True(result.Ok, result.Message);
        var html = File.ReadAllText(result.File!);
        Assert.Equal(649, Count(html, "<li><span class=\"box\"></span>"));
    }

    [Fact]
    public void AFailedWriteSaysSoAndLeavesNoFile()
    {
        var folder = CollectionExport.Folder(root);
        // A directory squatting on the sheet's name makes the final move fail after the temp file is written.
        Directory.CreateDirectory(Path.Combine(folder, "Living Dex sheet 2026-10-15 0300.html"));
        var result = DexSheet.Export(root, National(), WantList.Empty, T0);

        Assert.False(result.Ok);
        Assert.Null(result.File);
        Assert.StartsWith("The sheet could not be written (", result.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder));
    }

    private static int Count(string text, string part)
    {
        var n = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
        {
            n++;
        }

        return n;
    }
}
