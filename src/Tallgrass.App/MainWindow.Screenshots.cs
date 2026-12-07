namespace Tallgrass.App;

/// <summary>Task V119-6: the Collection > Screenshots page.</summary>
public partial class MainWindow
{
    private ScreenshotsView? _screenshotsView;

    internal ScreenshotsView? ScreenshotsPage => _screenshotsView;

    /// <summary>Test seam: sends a file to the Recycle Bin. Tests replace it so nothing real is binned.</summary>
    internal Func<string, bool> RecycleFile { get; set; } = Tallgrass.Platform.Windows.RecycleBin.Send;

    /// <summary>Recycles a screenshot; when a living cover came from it, the cover grid takes the next newest picture straight away.</summary>
    private bool RecycleScreenshot(string path)
    {
        var gone = RecycleFile(path);
        if (gone)
        {
            foreach (var entry in AllEntries())
            {
                _coverGrid?.ReloadPicture(entry);
            }
        }

        return gone;
    }

    private void OpenScreenshots(Tallgrass.Core.LibraryEntry? only = null)
    {
        ScreenshotsPanel.Children.Clear();
        _screenshotsView = new ScreenshotsView(_libraryRoot, AllEntries, path => OpenFolder(path), path => RecycleScreenshot(path),
            (entry, picture) => SetCover(entry, picture, showGamePage: false), only);
        ScreenshotsPanel.Children.Add(_screenshotsView);
    }
}
