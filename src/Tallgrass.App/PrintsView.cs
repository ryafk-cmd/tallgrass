using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V18-2: the Printed pictures page. Thumbnails of what the Game Boy Printer saved (newest first), Open folder, and a
/// Delete that asks first. Reads the Prints folder only; nothing of any game is touched.</summary>
internal sealed class PrintsView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly Action<string> _openFolder;
    private readonly StackPanel _list = new() { Spacing = 12 };
    private string? _confirming;

    public PrintsView(string libraryRoot, Action<string> openFolder)
    {
        _libraryRoot = libraryRoot;
        _openFolder = openFolder;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Printed pictures",
            "What a Game Boy or Game Boy Color game printed while the Game Boy Printer was on (pause menu). Each picture is a PNG in the Prints folder of your library."));
        var folder = Ui.CompactButton("Open folder");
        folder.Name = "PrintsOpenFolderButton";
        folder.HorizontalAlignment = HorizontalAlignment.Left;
        folder.Click += (_, _) => _openFolder(PrintsFolder.Path(_libraryRoot));
        // LF3-1c: one PageSection (h3, the folder button, the list at the shared 8 px rhythm).
        Children.Add(Ui.PageSection("Your pictures", folder, _list));
        Refresh();
    }

    /// <summary>How many pictures the page shows.</summary>
    internal int Count { get; private set; }

    internal void Refresh()
    {
        _list.Children.Clear();
        var pictures = PrintsFolder.List(_libraryRoot);
        Count = pictures.Count;
        if (pictures.Count == 0)
        {
            // LF3-3: a preview of a printed picture's row (thumbnail, name, Open folder) and one step: open a Game Boy game.
            _list.Children.Add(Ui.EmptyPreview("Printer", "No pictures yet", "Open a Game Boy game, turn on Game Boy Printer in the pause menu, restart the game and print something (a Pokédex entry in Yellow, for example).",
                "Each picture will show", ["A thumbnail of the print", "Its name", "Delete, if you no longer want it"],
                "Go to Home", Ui.GoToPage(AppPage.Home), card: false));
            return;
        }

        foreach (var path in pictures)
        {
            _list.Children.Add(Row(path));
        }
    }

    private StackPanel Row(string path)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(Thumbnail(path));
        var side = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        side.Children.Add(Ui.Strong(Path.GetFileNameWithoutExtension(path)));
        if (_confirming == path)
        {
            side.Children.Add(Ui.Small("Delete this picture? It cannot be undone."));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var yes = Ui.CompactButton("Yes, delete");
            yes.Name = "PrintsConfirmDeleteButton";
            yes.Click += (_, _) =>
            {
                try
                {
                    PrintsFolder.Delete(_libraryRoot, path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    AppDiagnostics.Log.Error("could not delete a printed picture", ex);
                }

                _confirming = null;
                Refresh();
            };
            var no = Ui.CompactButton("Keep it");
            no.Name = "PrintsKeepButton";
            no.Click += (_, _) =>
            {
                _confirming = null;
                Refresh();
            };
            buttons.Children.Add(yes);
            buttons.Children.Add(no);
            side.Children.Add(buttons);
        }
        else
        {
            var delete = Ui.CompactButton("Delete");
            delete.Name = "PrintsDeleteButton";
            delete.HorizontalAlignment = HorizontalAlignment.Left;
            delete.Click += (_, _) =>
            {
                _confirming = path;
                Refresh();
            };
            side.Children.Add(delete);
        }

        row.Children.Add(side);
        return row;
    }

    private static Control Thumbnail(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var image = new Image
            {
                Source = new Bitmap(stream),
                Width = 160,
                Stretch = Stretch.Uniform,
                [Avalonia.Automation.AutomationProperties.NameProperty] = "Printed picture " + Path.GetFileNameWithoutExtension(path),
            };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            // LF3-1c: the picture sits in a rounded frame that clips it.
            var frame = new Border { Child = image, ClipToBounds = true, Width = 160 };
            frame.Bind(Border.CornerRadiusProperty, frame.GetResourceObservable("TgRadiusCard"));
            return frame;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("a printed picture could not be shown", ex);
            return new TextBlock { Text = "(picture could not be shown)", Width = 160, TextWrapping = TextWrapping.Wrap };
        }
    }
}
