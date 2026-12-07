using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-17 step 3: the pad folder browser's model on a scratch folder tree (never the real disk): places, enter, up,
/// "Use this folder", hidden and unreadable folders.</summary>
public sealed class FolderBrowserTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-v200-17-browser-").FullName;

    public void Dispose()
    {
        foreach (var dir in Directory.EnumerateDirectories(_root, "*", SearchOption.AllDirectories))
        {
            new DirectoryInfo(dir).Attributes = FileAttributes.Directory;
        }

        Directory.Delete(_root, recursive: true);
    }

    private FolderBrowser Open()
    {
        var games = Directory.CreateDirectory(Path.Combine(_root, "Games")).FullName;
        Directory.CreateDirectory(Path.Combine(games, "GBA"));
        Directory.CreateDirectory(Path.Combine(games, "gb"));
        Directory.CreateDirectory(Path.Combine(games, "DS", "Hacks"));
        var hidden = Directory.CreateDirectory(Path.Combine(games, "secret"));
        hidden.Attributes |= FileAttributes.Hidden;
        var other = Directory.CreateDirectory(Path.Combine(_root, "Other")).FullName;
        return FolderBrowser.Open([new FolderRow("Games", games), new FolderRow("Other", other)]);
    }

    [Fact]
    public void StartsOnThePlacesAndEntersAFolderWithUseThisFolderFirstThenItsSubFoldersByName()
    {
        var browser = Open();
        Assert.Null(browser.Folder);
        Assert.Equal(["Games", "Other"], browser.Rows.Select(r => r.Name));
        Assert.Null(browser.Choice); // the places list has nothing to choose

        var games = browser.Enter();
        Assert.Equal(Path.Combine(_root, "Games"), games.Folder);
        Assert.Equal([FolderBrowser.UseThisFolder, "DS", "gb", "GBA"], games.Rows.Select(r => r.Name)); // hidden "secret" left out
        Assert.Equal(games.Folder, games.Choice); // "Use this folder" is picked first

        var ds = games.Move(1).Enter();
        Assert.Equal([FolderBrowser.UseThisFolder, "Hacks"], ds.Rows.Select(r => r.Name));
        Assert.Equal(Path.Combine(_root, "Games", "DS", "Hacks"), ds.Move(1).Enter().Choice);
        Assert.Same(games, games.Enter()); // Enter on "Use this folder" changes nothing; the caller takes Choice
    }

    [Fact]
    public void MovesStopAtTheEndsAndUpReturnsToTheFolderItCameFrom()
    {
        var games = Open().Enter();
        Assert.Equal(0, games.Move(-5).Index);
        Assert.Equal(3, games.Move(99).Index);

        var up = games.Move(2).Enter().Up(); // into gb, then back up
        Assert.Equal(Path.Combine(_root, "Games"), up.Folder);
        Assert.Equal("gb", up.Selected!.Name);

        var places = up.Up(); // a place's root goes back to the places list, on that place
        Assert.Null(places.Folder);
        Assert.Equal("Games", places.Selected!.Name);
        Assert.Same(places, places.Up());
    }

    [Fact]
    public void AFolderThatCannotBeReadIsNotEnteredAndSaysWhy()
    {
        var games = Open().Enter();
        var gone = games.Move(3); // GBA
        Directory.Delete(Path.Combine(_root, "Games", "GBA"));
        var after = gone.Enter();
        Assert.Equal(games.Folder, after.Folder);
        Assert.Contains("can't open GBA", after.Problem);
        Assert.Equal("", after.Move(-1).Problem); // the next move clears it
    }
}
