using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.TvViewSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-6c2: one library cover card, on hand-built rows. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class CoverCardViewTests : HeadlessTestBase
{
    private static byte[] TinyPng() => PngWriter.Write([200, 30, 30, 30, 200, 30, 30, 30, 200, 90, 90, 90], 2, 2);

    [Fact]
    public async Task ACoverCardShowsNameChipAndSavedLineOnAWashWhenNoPictureExists()
    {
        await Session.Dispatch(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "tallgrass-cover-none-" + Guid.NewGuid().ToString("N"));
            var entry = TvGame(GameSystem.GameBoyAdvance, "Pokémon Emerald Version");
            var view = new CoverCardView(root, CoverCardFor(entry), 3);

            Assert.Equal("LibraryCard3", view.Name);
            Assert.Equal("Emerald", view.NameText);
            Assert.Equal("GBA", view.ConsoleText);
            Assert.Equal("saved 2 h ago", view.SavedText);
            Assert.Equal(CoverPicture.Loading, view.Picture); // V200-4: nothing decoded until the card is near the visible grid
            LoadCovers([view]);
            Assert.Equal(CoverPicture.Designed, view.Picture);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF5 R1: on the owner's 125 % screen every width is a multiple of 0.8 DIP, which a double cannot hold exactly, so the
    /// row's own (rounded) width can come out a hair under the sum of its parts. Diamond's "DS · not played yet" then lost its saved part
    /// with 12 px to spare. A part that fits to within float noise shows.</summary>
    [Fact]
    public async Task ATileLineThatFitsAtTheOwnersScaleKeepsEveryPart()
    {
        await Session.Dispatch(() =>
        {
            const double scale = 1.25;
            var dropped = new List<string>();
            for (var kindPx = 10; kindPx < 60; kindPx++)
            {
                for (var savedPx = 60; savedPx < 220; savedPx++)
                {
                    var kind = new Border { Width = kindPx / scale, Height = 10, UseLayoutRounding = false };
                    var saved = new Border { Width = savedPx / scale, Height = 10, UseLayoutRounding = false };
                    var row = new FitRowPanel { UseLayoutRounding = false, Children = { kind, saved } };
                    row.Measure(Avalonia.Size.Infinity);
                    var sum = kind.Width + saved.Width;
                    foreach (var width in new[] { Math.Round(sum * scale) / scale, Math.Ceiling(sum * scale) / scale })
                    {
                        row.Arrange(new Avalonia.Rect(0, 0, width, 10));
                        if (!kind.IsVisible || !saved.IsVisible)
                        {
                            dropped.Add($"{kindPx}+{savedPx} px in {width:R}");
                        }
                    }
                }
            }

            Assert.True(dropped.Count == 0, $"{dropped.Count} lines lost a part that fits, e.g. {string.Join(", ", dropped.Take(3))}");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static readonly bool[] PinnedOrNot = [true, false];

    /// <summary>V200-19 LF4 G3: a tile's status line shows each part whole or not at all, on every shelf: HeartGold's pinned line read
    /// "not played y..." under a 158 px cover. Narrow, the saved time steps aside; wide, it shows whole.</summary>
    [Fact]
    public async Task ATileStatusLineShowsWholeOrNotAtAllPinnedOrNot()
    {
        await Session.Dispatch(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "tallgrass-cover-line-" + Guid.NewGuid().ToString("N"));
            foreach (var (system, title) in new[] { (GameSystem.NintendoDS, "Pokémon HeartGold Version"), (GameSystem.GameBoyAdvance, "Pokémon Emerald Version") })
            {
                foreach (var pinned in PinnedOrNot)
                {
                    foreach (var (width, shows) in new[] { (100.0, false), (400.0, true) })
                    {
                        var view = new CoverCardView(root, CoverCardFor(TvGame(system, title)), 0, pinned, readiness: "Ready");
                        var host = new Window { Width = width, Height = 400, Content = view };
                        host.Show();
                        view.EnsureContent();
                        host.UpdateLayout();
                        host.UpdateLayout();
                        var meta = view.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "CoverMeta");
                        var saved = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CoverSaved");
                        Assert.Equal(shows, saved.IsVisible);
                        Assert.Equal(" · " + view.SavedText, saved.Text); // V200-19 LF5 H3b: one separator, as between the other parts
                        foreach (var text in meta.GetVisualChildren().OfType<TextBlock>().Where(t => t.IsVisible))
                        {
                            Assert.Equal(Avalonia.Media.TextTrimming.None, text.TextTrimming);
                            var right = Avalonia.VisualExtensions.TranslatePoint(text,new Avalonia.Point(text.Bounds.Width, 0), meta)!.Value.X;
                            Assert.True(right <= meta.Bounds.Width + 0.5 && text.Bounds.Width + 0.5 >= text.DesiredSize.Width - text.Margin.Left - text.Margin.Right,
                                $"{title} pinned {pinned} at {width}: \"{text.Text}\" is cut");
                        }

                        host.Close();
                    }
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ACoverCardPrefersTheTitlePictureThenTheResumeThumbnailAndReloadsWhenOneAppears()
    {
        await Session.Dispatch(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "tallgrass-cover-pic-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var entry = TvGame(GameSystem.GameBoyAdvance, "Pokémon FireRed Version");
                var view = new CoverCardView(root, CoverCardFor(entry), 0);
                LoadCovers([view]);
                Assert.Equal(CoverPicture.Designed, view.Picture);

                var thumb = SaveStateManager.ThumbnailPath(LibrarySavePaths.SaveStateFolder(Path.Combine(root, entry.LibraryFileName)), SaveStateManager.AutoSlot);
                Directory.CreateDirectory(Path.GetDirectoryName(thumb)!);
                File.WriteAllBytes(thumb, TinyPng());
                LoadCovers([view]);
                Assert.Equal(CoverPicture.Resume, view.Picture);

                var title = TitlePictureCache.PathFor(root, entry);
                Directory.CreateDirectory(Path.GetDirectoryName(title)!);
                File.WriteAllBytes(title, TinyPng());
                LoadCovers([view]);
                Assert.Equal(CoverPicture.Title, view.Picture);
            }
            finally
            {
                Directory.Delete(root, true);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLibraryDecodesCoversOffTheUiThreadAndOnlyNearTheVisibleRows()
    {
        await Session.Dispatch(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "tallgrass-cover-grid-" + Guid.NewGuid().ToString("N"), "library");
            FrameCheck.BuildLibrary(root, 120);
            try
            {
                CoverBitmaps.Clear();
                var window = new MainWindow(root, _ => { }) { Width = 1100, Height = 800 };
                var cards = window.CoverGrid!.CardViews;
                Assert.Equal(120, cards.Count);
                foreach (var card in cards)
                {
                    var title = TitlePictureCache.PathFor(root, card.Card.Entry);
                    Directory.CreateDirectory(Path.GetDirectoryName(title)!);
                    File.WriteAllBytes(title, TinyPng());
                }

                // V200-25b S6: the accent's UI-thread check itself is right here. It was bound to the dispatcher of whichever thread first
                // ran CoverGridView's static constructor: when CoverGridNavigationTests (no session, a pool thread) won that race, the
                // check said false on the UI thread and true on that pool thread, so :195 failed when the sampling task ran there.
                Assert.True(CoverAccent.IsUiThread!(), "the UI-thread check says false on the UI thread");
                var offUi = Task.Run(() => CoverAccent.IsUiThread!());
                while (!offUi.IsCompleted)
                {
                    Thread.Sleep(1); // polled: a blocking Wait could run the task inline on this UI thread
                }

                Assert.False(offUi.Result, "the UI-thread check says true on a pool thread");
                var decodes = CoverBitmaps.Decodes;
                var onUi = CoverBitmaps.UiThreadDecodes;
                var accentDecodes = CoverAccent.Decodes;
                var accentOnUi = CoverAccent.UiThreadDecodes;
                window.Show();
                window.LeaveLibraryForTrace();
                window.OpenLibraryForTrace(); // built again from another page, now with a title picture per game
                cards = window.CoverGrid!.CardViews;
                Assert.Equal(120, cards.Count);
                for (var i = 0; i < 5; i++)
                {
                    window.UpdateLayout();
                    WaitForCoverLoads(cards);
                }

                Assert.True(window.CoverGrid!.AccentsSampling.Wait(TimeSpan.FromSeconds(15)), "the accents were not sampled");
                Dispatcher.UIThread.RunJobs();
                var shown = cards.Count(c => c.Picture == CoverPicture.Title);
                Assert.True(shown > 0, "no cover was shown on the open Library");
                Assert.True(shown < cards.Count, $"all {cards.Count} covers were decoded although most rows are far below the window");
                Assert.All(cards, c => Assert.True(c.Picture is CoverPicture.Title or CoverPicture.Loading, c.Picture.ToString()));
                Assert.True(CoverBitmaps.Decodes - decodes >= shown, "the covers were not decoded through CoverBitmaps");
                Assert.Equal(0, CoverBitmaps.UiThreadDecodes - onUi); // the proof: no cover decode ran on the UI thread
                // the accent of these unknown titles is sampled from every cover, all off the UI thread, and reaches the cards
                Assert.True(CoverAccent.Decodes - accentDecodes >= cards.Count, $"accent decodes {CoverAccent.Decodes - accentDecodes}");
                Assert.Equal(0, CoverAccent.UiThreadDecodes - accentOnUi);
                Assert.Contains(cards, c => c.Card.Accent != GameAccent.Default);
                // virtualised: only the rows near the window are built and in the visual tree
                var inTree = window.GetVisualDescendants().OfType<CoverCardView>().Count();
                Assert.True(inTree > 0 && inTree < cards.Count / 2, $"{inTree} of {cards.Count} cards in the visual tree");
                window.Close();
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(root)!, true);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ACoverIsDecodedAtMostTileWidthOnceAndServedFromTheCacheAfter()
    {
        await Session.Dispatch(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "tallgrass-cover-cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                CoverBitmaps.Clear();
                var wide = TvGame(GameSystem.GameBoyAdvance, "Pokémon Ruby Version");
                var small = TvGame(GameSystem.GameBoyAdvance, "Pokémon Sapphire Version") with { Sha256 = "AB" + wide.Sha256[2..] };
                Directory.CreateDirectory(Path.Combine(root, "Covers"));
                File.WriteAllBytes(CustomCover.PathFor(root, wide), PngWriter.Write(new byte[1200 * 300 * 3], 1200, 300));
                File.WriteAllBytes(TitlePictureCache.PathFor(root, small), PngWriter.Write(MainWindowSupport.Stripes(240 * 160 * 3), 240, 160));

                var big = Task.Run(() => CoverBitmaps.Resolve(root, wide)).GetAwaiter().GetResult();
                var native = Task.Run(() => CoverBitmaps.Resolve(root, small)).GetAwaiter().GetResult();
                Assert.Equal(CoverPicture.Custom, big.Kind);
                Assert.Equal(CoverBitmaps.DecodeWidth, big.Picture!.PixelSize.Width); // a large custom cover is decoded at tile width
                Assert.Equal(240, native.Picture!.PixelSize.Width); // a title capture keeps its own pixels (no resampled pixel art)
                Assert.NotNull(big.Backdrop);

                var decodes = CoverBitmaps.Decodes;
                var again = Task.Run(() => CoverBitmaps.Resolve(root, small)).GetAwaiter().GetResult();
                Assert.Same(native.Picture, again.Picture);
                Assert.Equal(decodes, CoverBitmaps.Decodes);

                File.WriteAllBytes(TitlePictureCache.PathFor(root, small), PngWriter.Write(MainWindowSupport.Stripes(256 * 192 * 3), 256, 192));
                File.SetLastWriteTimeUtc(TitlePictureCache.PathFor(root, small), DateTime.UtcNow.AddMinutes(1));
                var fresh = Task.Run(() => CoverBitmaps.Resolve(root, small)).GetAwaiter().GetResult();
                Assert.Equal(256, fresh.Picture!.PixelSize.Width); // a new capture is a new key: decoded again
            }
            finally
            {
                Directory.Delete(root, true);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of CoverCardViewTests that other test classes also use (imported with using static).</summary>
internal static class CoverCardViewSupport
{
    internal static LibraryCard CoverCardFor(LibraryEntry entry) =>
        LibraryCards.Build([entry], TvConsole.All, LibrarySort.Title, DateTimeOffset.Now, _ => DateTimeOffset.Now.AddHours(-2).AddMinutes(-5)).Single();

    /// <summary>V200-4: cover pictures load off the UI thread; pumps the dispatcher until these cards' running loads have been shown.
    /// V200-7: waits on each card's own load, not on the process-wide count, which a load left behind by an earlier test's
    /// window (its continuation never ran) held above zero for the rest of the run.</summary>
    internal static void WaitForCoverLoads(IReadOnlyCollection<CoverCardView> views)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        do
        {
            Dispatcher.UIThread.RunJobs();
            if (views.All(v => v.Loading.IsCompleted))
            {
                break;
            }

            Thread.Sleep(5);
        }
        while (DateTime.UtcNow < until);
        Dispatcher.UIThread.RunJobs();
        Assert.All(views, v => Assert.True(v.Loading.IsCompleted, "a cover load did not finish"));
    }

    /// <summary>V200-4: loads these cards' pictures now (a card off the visible grid loads only when it comes near it) and waits for them.</summary>
    internal static void LoadCovers(IEnumerable<CoverCardView> views)
    {
        foreach (var view in views)
        {
            view.Reload();
        }

        WaitForCoverLoads(views as IReadOnlyCollection<CoverCardView> ?? [.. views]);
    }
}
