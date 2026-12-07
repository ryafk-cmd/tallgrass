using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V125-5: the first-run tour, the "New in this update" lines read from CHANGELOG.md, and the switch that turns both off.</summary>
public class IntroCardsTests
{
    private static string TempDir() => Directory.CreateTempSubdirectory("tallgrass-intro-").FullName;

    private const string Sample = """
        # Changelog

        Intro line.

        ## 1.25.0 (unreleased)

        - First change with `code` and **bold**. A second sentence that is dropped.
        - Second change.
          indented continuation that is not a bullet.
        - Third.

        ## 1.24.0 (Close-out)

        - Old one.
        """;

    [Fact]
    public void ChangelogBecomesPlainLinesPerVersion()
    {
        var notes = ChangelogNotes.Parse(Sample.Replace("\r", ""));
        Assert.Equal(["1.25.0", "1.24.0"], notes.Keys.OrderByDescending(k => k));
        Assert.Equal(["First change with code and bold.", "Second change.", "Third."], notes["1.25.0"]);
        Assert.Equal(["Old one."], notes["1.24.0"]);
    }

    [Fact]
    public void LongBulletsAreCutAtAWordAndAtMostFourLinesAreKept()
    {
        var longBullet = "- " + string.Join(' ', Enumerable.Repeat("word", 80));
        var text = "## 2.0.0\n" + string.Join('\n', Enumerable.Repeat(longBullet, 6));
        var lines = ChangelogNotes.Parse(text)["2.0.0"];
        Assert.Equal(ChangelogNotes.MaxLines, lines.Length);
        Assert.All(lines, l =>
        {
            Assert.True(l.Length <= ChangelogNotes.MaxLine);
            Assert.EndsWith("…", l);
        });
    }

    /// <summary>V145-6: a long note drops its "(...)" aside and ends at a clause with a full stop, never mid-word ("caught in, Poke...").</summary>
    [Fact]
    public void ALongNoteEndsAtAClauseNotMidWord()
    {
        var line = ChangelogNotes.Plain("Ball collection (Comfort features; Classic never shows it): a Collection page groups your Gen 3 and later Pokémon by the ball each one was caught in, Poke, Great, Ultra and Master Ball first, with each species' box icon. Game Boy Pokémon count as \"no ball\".");
        Assert.Equal("Ball collection: a Collection page groups your Gen 3 and later Pokémon by the ball each one was caught in, Poke, Great, Ultra and Master Ball first.", line);
        Assert.All(ChangelogNotes.Embedded().Values.SelectMany(v => v), l => Assert.True(l.Length <= ChangelogNotes.MaxLine, l));
    }

    [Fact]
    public void TheShippedChangelogIsEmbeddedAndHasNotesForTheCurrentVersion()
    {
        var notes = ChangelogNotes.Embedded();
        Assert.True(notes.Count > 10);
        Assert.True(notes.ContainsKey("1.24.0"));
        Assert.All(notes.Values.SelectMany(v => v), l => Assert.DoesNotContain('`', l));
    }

    [Fact]
    public void TourIsDueOnlyAfterTheFirstAnswerAndNeverForSomeoneWhoAlreadyHadAStyle()
    {
        var store = new AppPrefsStore(TempDir());
        Assert.True(store.Read().IntroCards);
        Assert.False(FirstRunTour.Due(store.Read())); // nothing answered yet: the question comes first

        store.Choose(PlayStyle.Classic, "");
        Assert.True(FirstRunTour.Due(store.Read()));

        store.FinishTour("1.25.0");
        Assert.False(FirstRunTour.Due(store.Read()));
        Assert.Equal("1.25.0", store.Read().LastSeenVersion);

        store.Choose(PlayStyle.Comfortable, "1.25.0"); // changing style later does not bring the tour back
        Assert.False(FirstRunTour.Due(store.Read()));
        store.ResetToClassic();
        Assert.False(FirstRunTour.Due(store.Read()));
    }

    [Fact]
    public void ChangingStyleBeforeFinishingTheTourKeepsItPending()
    {
        var store = new AppPrefsStore(TempDir());
        store.Choose(PlayStyle.Classic, "");
        store.Choose(PlayStyle.Helper, "");
        Assert.True(store.Read().TourPending);
        store.ResetToClassic();
        Assert.True(store.Read().TourPending);
    }

    [Fact]
    public void TurningIntroCardsOffHidesTourAndNewsButReopenStillWorksAndResetKeepsTheChoice()
    {
        var store = new AppPrefsStore(TempDir());
        var notes = new Dictionary<string, string[]> { ["1.25.0"] = ["A line."] };
        store.Choose(PlayStyle.Classic, "1.24.0");
        Assert.NotNull(WhatsNewCard.For(store.Read(), "1.25.0", notes));

        store.Update(p => p with { IntroCards = false });
        Assert.False(FirstRunTour.Due(store.Read()));
        Assert.Null(WhatsNewCard.For(store.Read(), "1.25.0", notes));
        Assert.NotNull(WhatsNewCard.Reopen("1.25.0", notes));
        Assert.Null(WhatsNewCard.Reopen("9.9.9", notes));

        store.ResetToClassic();
        store.Choose(PlayStyle.Comfortable, "1.24.0");
        Assert.False(store.Read().IntroCards);
        Assert.Equal(3, FirstRunTour.Steps.Count);
    }

    [Fact]
    public void AFileWrittenBeforeThisVersionKeepsIntroCardsOnAndNoTour()
    {
        var dir = TempDir();
        var store = new AppPrefsStore(dir);
        store.Choose(PlayStyle.Classic, "1.24.0");
        store.FinishTour("1.24.0");
        var path = Path.Combine(dir, "app-prefs.json");
        var older = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "\"(introCards|tourPending)\"\\s*:\\s*(true|false)\\s*,?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.DoesNotContain("tourPending", older, StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(path, older);
        var prefs = new AppPrefsStore(dir).Read();
        Assert.Equal(PlayStyle.Classic, prefs.Style);
        Assert.True(prefs.IntroCards);
        Assert.False(prefs.TourPending);
    }
}
