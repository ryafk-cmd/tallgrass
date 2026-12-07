using System.Globalization;
using System.Net;
using System.Text;

namespace Tallgrass.Core;

/// <summary>What the printable sheet export did: a sentence for the page, and the file when it worked.</summary>
public sealed record DexSheetResult(bool Ok, string Message, string? File = null);

/// <summary>
/// Task V143-3: the printable Living Dex sheet (Comfort, dex-sheet). One self-contained HTML page with a tick box per species, grouped by
/// generation: held now = ticked, caught but not held = "caught", on the want list = "WANT". Written to <library>\Exports beside the
/// have and want files, opened in the player's own browser and printed from there. No script, no font or picture from the internet;
/// marks are letters and borders, not colour, so a black and white printer keeps them.
/// </summary>
public static class DexSheet
{
    public static string Html(DexScopeReport national, WantList want, DateTimeOffset now)
    {
        var html = new StringBuilder();
        var date = now.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        html.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>Living Dex sheet, ").Append(date).Append("</title>\n")
            .Append("<style>\n").Append(Css).Append("</style>\n</head>\n<body>\n")
            .Append("<h1>Living Dex sheet</h1>\n<p class=\"meta\">").Append(date).Append(" · held ").Append(Count(national.Owned))
            .Append(" of ").Append(Count(national.Scope.Total)).Append(" · on the want list ").Append(Count(want.Species.Count)).Append("</p>\n")
            .Append("<p class=\"legend\"><span class=\"box\">&#10003;</span> held now · <span class=\"box\"></span> not held · ")
            .Append("<span class=\"tag\">caught</span> caught once, not held now · <span class=\"tag want\">WANT</span> on your want list</p>\n")
            .Append("<p class=\"hint\">Press Ctrl+P to print. Made by Tallgrass from your saves and the Vault; nothing was uploaded.</p>\n");

        var rows = national.Rows.ToDictionary(r => r.Species);
        foreach (var scope in LivingDex.Scopes.Where(s => s.Name != "National"))
        {
            var part = Enumerable.Range(scope.First, scope.Total).Select(s => rows.GetValueOrDefault(s)).OfType<DexRow>().ToList();
            html.Append("<section>\n<h2>").Append(WebUtility.HtmlEncode(scope.Name)).Append(" <span class=\"count\">held ")
                .Append(Count(part.Count(r => r.State == DexState.Owned))).Append(" of ").Append(Count(scope.Total)).Append("</span></h2>\n<ol>\n");
            foreach (var row in part)
            {
                var held = row.State == DexState.Owned;
                html.Append("<li><span class=\"box\">").Append(held ? "&#10003;" : "").Append("</span><span class=\"num\">")
                    .Append(row.Species.ToString("000", CultureInfo.InvariantCulture)).Append("</span>")
                    .Append(WebUtility.HtmlEncode(row.Name));
                if (row.State == DexState.CaughtGone)
                {
                    html.Append(" <span class=\"tag\">caught</span>");
                }

                if (want.Contains(row.Species))
                {
                    html.Append(" <span class=\"tag want\">WANT</span>");
                }

                html.Append("</li>\n");
            }

            html.Append("</ol>\n</section>\n");
        }

        return html.Append("</body>\n</html>\n").ToString();
    }

    /// <summary>"Living Dex sheet 2026-10-15 0300.html"; a "(2)" suffix when that name is taken.</summary>
    public static string FileName(DateTimeOffset now, Func<string, bool> taken)
    {
        var stem = "Living Dex sheet " + now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
        var name = stem + ".html";
        for (var n = 2; taken(name); n++)
        {
            name = $"{stem} ({n}).html";
        }

        return name;
    }

    public static DexSheetResult Export(string libraryRoot, DexScopeReport national, WantList want, DateTimeOffset now)
    {
        string? path = null;
        try
        {
            var folder = CollectionExport.Folder(libraryRoot);
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, FileName(now, n => File.Exists(Path.Combine(folder, n))));
            AtomicFile.WriteAllText(path, Html(national, want, now));
            return new(true, $"Saved {Path.GetFileName(path)} in the library's Exports folder. Open it in your browser and print it.", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A failed final move leaves the temp file; a stray .tmp in Exports would look like a broken export.
            if (path is not null)
            {
                try { File.Delete(path + ".tmp"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            return new(false, $"The sheet could not be written ({ex.Message}). Check that the library folder is not read-only and has free space, then try again.");
        }
    }

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    // Screen: a readable page. Print: A4, 8 pt, five columns, a generation heading never left alone at the foot of a page.
    // 649 species print on two A4 sheets at this line height (V143-3 print check; 1.35 spilled 16 rows onto a third).
    private const string Css = """
        body { font-family: "Segoe UI", Arial, sans-serif; color: #111; background: #fff; margin: 24px auto; max-width: 1100px; padding: 0 16px; font-size: 13px; }
        h1 { font-size: 22px; margin: 0 0 4px; }
        h2 { font-size: 15px; margin: 20px 0 6px; padding-bottom: 2px; border-bottom: 1.5px solid #111; break-after: avoid; }
        .meta, .legend, .hint { margin: 2px 0; }
        .hint { color: #555; }
        .count { font-weight: normal; font-size: 12px; }
        ol { list-style: none; margin: 0; padding: 0; columns: 5; column-gap: 16px; }
        li { break-inside: avoid; line-height: 1.5; }
        .box { display: inline-block; width: 1em; height: 1em; line-height: 1em; border: 1px solid #111; text-align: center; vertical-align: -0.15em; margin-right: 4px; font-weight: bold; }
        .num { display: inline-block; min-width: 2em; margin-right: 4px; color: #444; font-variant-numeric: tabular-nums; }
        .tag { font-size: 0.8em; border: 1px solid #777; border-radius: 3px; padding: 0 2px; }
        .tag.want { border-color: #111; font-weight: bold; }
        @page { size: A4; margin: 9mm; }
        @media print {
          body { margin: 0; max-width: none; padding: 0; font-size: 8pt; }
          h1 { font-size: 13pt; }
          h2 { font-size: 10pt; margin: 8pt 0 3pt; }
          .count { font-size: 8pt; }
          .hint { display: none; }
          li { line-height: 1.28; }
        }

        """;
}
