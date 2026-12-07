using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V111-7: the Event gallery page on the Vault tests' scratch library. Its two games are Game Boy dumps with real SAV1 saves,
/// shown to the page as DS games so the picker lists them; a Gen 1 save has no Mystery Gift slots, so every add is refused with its
/// reason and the save stays byte for byte as it was. The proven Gen 4 and Gen 5 adds are in Core's EventGalleryTests. Part of
/// MainWindowTests.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class EventGalleryViewTests : HeadlessTestBase
{
    private static EventGalleryView NewEventGallery(string library, bool asDs = true, Func<bool>? running = null)
    {
        var games = new LibraryImporter(library).ReadManifest()
            .Select(e => asDs ? e with { System = GameSystem.NintendoDS, Generation = 4 } : e)
            .ToList();
        return new EventGalleryView(library, games, running, Gen1);
    }

    [Fact]
    public async Task TheEventGalleryListsCardsPerGenerationAndSaysWhyOthersHaveNone()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();

            var view = NewEventGallery(library);

            Assert.Equal(2, view.GameTitles.Count);
            Assert.NotEmpty(view.CardLines); // opens on the first game's generation (Gen 4)
            view.SetGeneration(1);
            Assert.Empty(view.CardLines);
            Assert.Contains("ships no event cards", view.NoteText);
            view.SetGeneration(9);
            Assert.Contains("cannot add them", view.NoteText);
            view.SetGeneration(5);
            Assert.NotEmpty(view.CardLines);
            var first = view.CardLines[0];
            view.SetFilter("zzzz");
            Assert.Empty(view.CardLines);
            view.SetFilter("");
            Assert.Equal(first, view.CardLines[0]);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ACardASaveCannotTakeShowsItsReasonInlineAndChangesNothing()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
            var view = NewEventGallery(library);

            Assert.Equal("Pick an event to see whether your game can take it.", view.ReasonText);
            view.SelectCard(0);
            Assert.Contains("has no Mystery Gift slots", view.ReasonText);
            Assert.False(view.CanAdd);
            view.AddSelected();
            Assert.Contains("has no Mystery Gift slots", view.StatusText);
            Assert.Equal(before, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheEventGalleryRefusesWhileTheGameIsOpenAndWithoutADsGame()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();

            var open = NewEventGallery(library, running: () => true);
            open.SelectCard(0);
            Assert.Contains("open", open.ReasonText, StringComparison.OrdinalIgnoreCase);
            Assert.False(open.CanAdd);

            var none = NewEventGallery(library, asDs: false);
            Assert.Empty(none.GameTitles);
            Assert.Contains("No Nintendo DS game", string.Join(" ", none.AllTexts));
            Assert.NotEmpty(none.CardLines); // still browsable
            none.SelectCard(0);
            Assert.Contains("Pick one of your games", none.ReasonText);
            Assert.False(none.CanAdd);
        }, CancellationToken.None);
    }

    /// <summary>V148-2: Blue's save swapped for a copy of the Platinum fixture whose received flag is set (through PKHeX) for one
    /// listed card (PKHeX cannot write a blank Platinum save). Null when test-games/ is absent (a clean checkout).</summary>
    private static (EventGalleryView On, EventGalleryView Off, EventCard Card)? ReceivedGalleries(bool unlocked = false)
    {
        var fixture = Path.Combine(RepoRootDir(), "test-games", "fixtures", "platinum-d1-4.sav");
        if (!File.Exists(fixture))
        {
            return null;
        }

        var (library, _, blue) = Scratch();
        var sav = new PKHeX.Core.SAV4Pt(File.ReadAllBytes(fixture)) { IsMysteryGiftUnlocked = unlocked };
        var card = EventGallery.List(4).Take(40).First(c => c.CardId is > 0 and < 2047);
        ((PKHeX.Core.IMysteryGiftFlags)sav.Mystery).SetMysteryGiftReceivedFlag(card.CardId, true);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blue), sav.Write().ToArray());
        var games = new LibraryImporter(library).ReadManifest().Select(e => e with { System = GameSystem.NintendoDS, Generation = 4 }).ToList();
        return (new EventGalleryView(library, games, null, b => new PKHeX.Core.SAV4Pt(b), received: true),
            new EventGalleryView(library, games, null, b => new PKHeX.Core.SAV4Pt(b)), card);
    }

    [Fact]
    public async Task TheEventGalleryMarksTheEventsTheSaveAlreadyReceived()
    {
        await Session.Dispatch(() =>
        {
            if (ReceivedGalleries() is not (var view, _, var card))
            {
                return;
            }

            Assert.Contains("BLUE", view.GameTitles[0], StringComparison.OrdinalIgnoreCase);
            var marked = view.CardLines.Select((line, i) => (line, i)).Where(x => x.line.StartsWith("Received · ", StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(marked);
            Assert.Contains(marked, x => x.line == "Received · " + card.Text);
            // A card id is shared by the event's language versions: each listed version is marked, the summary counts the event once.
            Assert.True(marked.Count <= EventGallery.List(4).Count(c => c.CardId == card.CardId));
            Assert.Contains("has received 1 of these events", view.SummaryLine);
            Assert.DoesNotContain(view.CardLines, l => l.StartsWith("In your save", StringComparison.Ordinal));

            view.SelectCard(marked[0].i);
            Assert.Contains($"already received event #{card.CardId}", view.ReasonText);

            view.SetGeneration(5);
            Assert.DoesNotContain(view.CardLines, l => l.StartsWith("Received", StringComparison.Ordinal));
            Assert.Contains("is a Gen 4 game", view.SummaryLine);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WithClassicPlayStyleTheEventGalleryShowsNoMarks()
    {
        await Session.Dispatch(() =>
        {
            if (ReceivedGalleries() is not (_, var view, var card))
            {
                return;
            }

            Assert.Equal("", view.SummaryLine);
            Assert.DoesNotContain(view.CardLines, l => l.StartsWith("Received", StringComparison.Ordinal));
            Assert.Contains(card.Text, view.CardLines);
            view.SelectCard(view.CardLines.ToList().IndexOf(card.Text));
            Assert.DoesNotContain("already received", view.ReasonText);
        }, CancellationToken.None);
    }

    private static readonly int[] EventGalleryPictureWidths = [1100, 1280];

    private static readonly string[] EventGalleryPictureStates = ["marks", "classic"];

    /// <summary>V148-2 pictures (when TALLGRASS_PICS names a folder): the gallery with one event received and one added to a gift
    /// slot, the received card picked, and the same save in Classic (no marks); Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task EventGalleryPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(() =>
        {
            foreach (var (variant, theme) in new[] { (Avalonia.Styling.ThemeVariant.Dark, "dark"), (Avalonia.Styling.ThemeVariant.Light, "light") })
            {
                foreach (var width in EventGalleryPictureWidths)
                {
                    foreach (var state in EventGalleryPictureStates)
                    {
                        if (ReceivedGalleries(unlocked: true) is not (var on, var off, var card))
                        {
                            return;
                        }

                        var view = state == "marks" ? on : off;
                        if (state == "marks")
                        {
                            view.SelectCard(view.CardLines.ToList().FindIndex(l => !l.StartsWith("Received", StringComparison.Ordinal)));
                            view.AddSelected();
                        }

                        view.SelectCard(view.CardLines.ToList().FindIndex(l => l.EndsWith(card.Text, StringComparison.Ordinal)));
                        var window = new Avalonia.Controls.Window
                        {
                            Width = width, Height = 900, RequestedThemeVariant = variant,
                            Content = new Avalonia.Controls.ScrollViewer { Content = view, Padding = new Avalonia.Thickness(24) },
                        };
                        window.Show();
                        SaveQaFrame(window, Path.Combine(folder, $"gallery-{state}-{theme}-{width}.png"));
                        window.Close();
                    }
                }
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AThreeDsGameIsNotOfferedBecauseItsSaveIsNotTheBatteryFile()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var games = new LibraryImporter(library).ReadManifest()
                .Select(e => e with { System = GameSystem.Nintendo3DS, Generation = 7 })
                .ToList();

            var view = new EventGalleryView(library, games, null, Gen1);

            Assert.Empty(view.GameTitles);
            Assert.Contains("No Nintendo DS game", string.Join(" ", view.AllTexts));
        }, CancellationToken.None);
    }
}
