using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-6: Collection > Screenshots. The pause menu's Screenshot PNGs as tiles grouped by game, newest first. Clicking a tile
/// (or A on a pad) opens its menu: Set as cover, Open folder, Delete (Recycle Bin, asked once). Manual only; nothing is fetched.</summary>
internal sealed class ScreenshotsView : StackPanel
{
    private const int TileWidth = 176;
    private const int TileHeight = 112;

    private readonly string _libraryRoot;
    private readonly Func<IReadOnlyList<LibraryEntry>> _entries;
    private readonly Action<string> _openFolder;
    private readonly Func<string, bool> _recycle;
    private readonly Func<LibraryEntry, string, bool> _setCover;
    private readonly StackPanel _body = new() { Spacing = 16 };
    private readonly TextBlock _summary;
    private readonly TextBlock _status = Ui.Small("");
    private string? _confirming;

    /// <summary>V200-14 step 2.3: the game's page opens this page on that game's pictures only (null: every game).</summary>
    private readonly LibraryEntry? _only;

    public ScreenshotsView(string libraryRoot, Func<IReadOnlyList<LibraryEntry>> entries, Action<string> openFolder,
        Func<string, bool> recycle, Func<LibraryEntry, string, bool> setCover, LibraryEntry? only = null)
    {
        _libraryRoot = libraryRoot;
        _entries = entries;
        _openFolder = openFolder;
        _recycle = recycle;
        _setCover = setCover;
        _only = only;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Screenshots", only is null
            ? "Pictures you took from the pause menu, by game, newest first."
            : $"Pictures you took of {only.Title} from the pause menu, newest first."));
        _summary = Ui.Hint("");
        var folder = Ui.CompactButton("Open folder");
        folder.Name = "ScreenshotsOpenFolderButton";
        folder.HorizontalAlignment = HorizontalAlignment.Left;
        folder.Click += (_, _) => _openFolder(ScreenshotsFolder.Path(_libraryRoot));
        // V166-3: 8 more than the page's 8 px rhythm, so the button sits clear of the header's subtitle.
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(0, 8, 0, 0) };
        bar.Children.Add(folder);
        bar.Children.Add(_summary);
        _summary.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(bar);
        _status.IsVisible = false;
        _status.TextWrapping = TextWrapping.Wrap;
        Children.Add(_status);
        Children.Add(_body);
        Refresh();
    }

    /// <summary>How many pictures the page shows.</summary>
    internal int Count { get; private set; }

    /// <summary>The one game the page shows (null: every game).</summary>
    internal LibraryEntry? OnlyGame => _only;

    /// <summary>How many game groups the page shows.</summary>
    internal int GroupCount { get; private set; }

    /// <summary>The last status line (cover set, deleted, refused).</summary>
    internal string Status => _status.Text ?? "";

    internal void Refresh()
    {
        _body.Children.Clear();
        var groups = ScreenshotGallery.Load(_libraryRoot);
        if (_only is { } only)
        {
            groups = [.. groups.Where(g => ScreenshotGallery.EntriesFor(g.Game, [only]).Count > 0)];
        }

        Count = groups.Sum(g => g.Pictures.Count);
        GroupCount = groups.Count;
        _summary.Text = Count == 0 ? "" : ScreenshotGallery.Summary(groups);
        if (groups.Count == 0)
        {
            _body.Children.Add(Ui.EmptyPreview("Image", "No screenshots yet",
                "Open a game and choose Screenshot in the pause menu. Each picture is a PNG in the Screenshots folder of your library.",
                "Each picture will show", ["A tile with the picture", "Its game as a heading", "Set as cover, Open folder, Delete"],
                "Go to Home", Ui.GoToPage(AppPage.Home), card: false));
            return;
        }

        foreach (var group in groups)
        {
            _body.Children.Add(Group(group));
        }
    }

    /// <summary>Test seam: asks to delete a picture (the same step a tile's menu takes).</summary>
    internal void AskDelete(string path)
    {
        _confirming = path;
        Refresh();
        ShowConfirm(path);
    }

    /// <summary>Test seam: confirms the pending delete.</summary>
    internal void ConfirmDelete()
    {
        if (_confirming is not { } path)
        {
            return;
        }

        _confirming = null;
        var gone = ScreenshotGallery.Delete(_libraryRoot, path, _recycle);
        Refresh();
        Say(gone ? "Sent to the Recycle Bin." : "That picture could not be sent to the Recycle Bin, so it was kept.");
    }

    private void Say(string text)
    {
        _status.Text = text;
        _status.IsVisible = text.Length > 0;
    }

    private void ShowConfirm(string path)
    {
        Say($"Send {Path.GetFileName(path)} to the Recycle Bin? Choose Delete on it again to confirm.");
    }

    private StackPanel Group(GalleryGroup group)
    {
        var section = new StackPanel { Spacing = 8 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        head.Children.Add(Ui.H3(group.Game));
        var count = Ui.Small(ScreenshotGallery.Count(group.Pictures.Count, "picture"));
        count.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(count);
        section.Children.Add(head);
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var picture in group.Pictures)
        {
            wrap.Children.Add(Tile(group, picture));
        }

        section.Children.Add(wrap);
        return section;
    }

    private Button Tile(GalleryGroup group, GalleryPicture picture)
    {
        var tile = new Button
        {
            Content = Thumbnail(picture.Path),
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(0),
            Name = "ScreenshotTile",
        };
        tile.Classes.Add("ghost");
        tile.Bind(Button.CornerRadiusProperty, tile.GetResourceObservable("TgRadiusCard"));
        Avalonia.Automation.AutomationProperties.SetName(tile, $"{group.Game} screenshot, {picture.When:d MMM yyyy HH:mm}");
        // Placed under the tile: a pad or Enter press has no pointer position for the default placement to use.
        var menu = new ContextMenu { ItemsSource = Items(group, picture), Placement = PlacementMode.Bottom, PlacementTarget = tile };
        tile.ContextMenu = menu;
        tile.Click += (_, _) => menu.Open(tile);
        return tile;
    }

    private List<Control> Items(GalleryGroup group, GalleryPicture picture)
    {
        var owners = ScreenshotGallery.EntriesFor(group.Game, _entries());
        var cover = new MenuItem { Header = "Set as cover", Name = "ScreenshotSetCoverItem", IsEnabled = owners.Count > 0 };
        if (owners.Count == 0)
        {
            ToolTip.SetTip(cover, $"No game in your library is called {group.Game}.");
        }

        cover.Click += (_, _) =>
        {
            var ok = owners.Count > 0 && owners.All(e => _setCover(e, picture.Path));
            Say(ok ? $"This picture is now the cover of {group.Game}." : "That picture could not be used as a cover, so nothing changed.");
        };
        var open = new MenuItem { Header = "Open folder", Name = "ScreenshotOpenFolderItem" };
        open.Click += (_, _) => _openFolder(ScreenshotsFolder.Path(_libraryRoot));
        var delete = new MenuItem
        {
            Header = _confirming == picture.Path ? "Delete: click again to confirm" : "Delete (Recycle Bin)",
            Name = "ScreenshotDeleteItem",
        };
        delete.Click += (_, _) =>
        {
            if (_confirming == picture.Path)
            {
                ConfirmDelete();
            }
            else
            {
                AskDelete(picture.Path);
            }
        };
        return [cover, open, delete];
    }

    private static Control Thumbnail(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var image = new Image
            {
                Source = Bitmap.DecodeToWidth(stream, TileWidth * 2, BitmapInterpolationMode.MediumQuality),
                Width = TileWidth,
                Height = TileHeight,
                Stretch = Stretch.Uniform,
            };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.MediumQuality);
            var frame = new Border { Child = image, ClipToBounds = true, Width = TileWidth, Height = TileHeight };
            frame.Bind(Border.CornerRadiusProperty, frame.GetResourceObservable("TgRadiusCard"));
            return frame;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            AppDiagnostics.Log.Error("a screenshot could not be shown", ex);
            return new TextBlock { Text = "(picture could not be shown)", Width = TileWidth, Height = TileHeight, TextWrapping = TextWrapping.Wrap };
        }
    }
}
