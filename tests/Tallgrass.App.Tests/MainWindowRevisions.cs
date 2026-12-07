using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V182-2 (2b): a game's versions share one tile and the Game page picks among them (Comfort); Classic keeps a tile
/// each and no picker. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowRevisionsTests : HeadlessTestBase
{
    /// <summary>A library of two Crystal dumps (the original and Rev 1) as stand-in files; the manifest decides what the app shows.</summary>
    private static string NewLibraryWithTwoCrystals()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-v182-").FullName;
        var libraryDir = Path.Combine(dir, "library");
        Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoyColor"));
        var entries = new List<LibraryEntry>();
        foreach (var (title, file, sha) in new[]
        {
            ("Pokémon Crystal Version", "Pokemon - Crystal Version (USA).zip", "A1"),
            ("Pokémon Crystal Version (Rev 1)", "Pokemon - Crystal Version (USA, Europe) (Rev 1).zip", "B2"),
        })
        {
            var relative = Path.Combine("GameBoyColor", Path.ChangeExtension(file, ".gbc"));
            File.WriteAllBytes(Path.Combine(libraryDir, relative), new byte[0x8000]);
            entries.Add(new LibraryEntry(GameSystem.GameBoyColor, title, "BYTE", "USA", 2, relative, sha, DateTimeOffset.UtcNow, file));
        }

        VersionedJson.Write(Path.Combine(libraryDir, "library.json"), entries);
        return libraryDir;
    }

    private static ComboBox? RevisionPicker(MainWindow window) =>
        window.GetVisualDescendants().OfType<ComboBox>().SingleOrDefault(c => c.Name == "GameRevisionPicker");

    [Fact]
    public async Task ComfortShowsOneTileOfTwoVersionsAndTheGamePagePicksBetweenThem()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithTwoCrystals();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var tile = Assert.Single(window.CoverGrid!.CardViews);
            Assert.Equal("2 versions", tile.Card.VariantLabel);
            Assert.Contains("(Rev 1)", tile.Card.Entry.Title, StringComparison.Ordinal); // neither played: the highest revision is the face

            window.SelectCard(0);
            var picker = RevisionPicker(window);
            Assert.NotNull(picker);
            Assert.Equal(["Original · not played yet", "Rev 1 · not played yet"], picker.ItemsSource!.Cast<string>());
            Assert.Equal(1, picker.SelectedIndex);
            Assert.Equal(tile.Card.Entry, window.GamePageEntry);

            picker.SelectedIndex = 0;
            Assert.Equal("Pokémon Crystal Version", window.GamePageEntry?.Title);
            var after = RevisionPicker(window);
            Assert.NotNull(after);
            Assert.Equal(0, after.SelectedIndex);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Pokémon Crystal Version");
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Each version keeps its own save.");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicAlsoShowsOneTileOfTwoVersionsWithThePicker()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithTwoCrystals();
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            // V200-6: version grouping is always on, so a Classic player gets one tile and the Game page picker too.
            var tile = Assert.Single(window.CoverGrid!.CardViews);
            Assert.Equal("2 versions", tile.Card.VariantLabel);
            window.SelectCard(0);
            Assert.NotNull(RevisionPicker(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RemovingOneVersionLeavesAPlainTileAndNoPicker()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithTwoCrystals();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.ConfirmRemove = (_, _) => Task.FromResult(true);
            window.SelectCard(0);
            await window.RemoveGameAsync(window.GamePageEntry!);

            var tile = Assert.Single(window.CoverGrid!.CardViews);
            Assert.Equal("", tile.Card.VariantLabel);
            Assert.Null(tile.Card.Versions);
            Assert.Equal("Pokémon Crystal Version", tile.Card.Entry.Title);
            window.SelectCard(0);
            Assert.Null(RevisionPicker(window));
            window.Close();
            return 0;
        }, CancellationToken.None);
    }
}
