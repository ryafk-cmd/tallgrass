using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-19 F2: shown at start-up instead of the main window when the moved library's folder is not there (its drive is
/// unplugged or it was renamed). Nothing is created or rewritten until the player acts: Retry (once the drive is back) or Choose folder
/// (the library's new place, or an empty folder to start again) restart Tallgrass on it; Close leaves everything as it was.
/// <see cref="StartAgain"/> says whether Tallgrass should start again.</summary>
internal sealed class MissingLibraryWindow : Window
{
    internal const string HeadingText = "Library drive not found";

    internal const string FolderHeadingText = "Library folder not found";

    internal const string NotALibraryHeadingText = "No library in that folder";

    internal const string PointerHeadingText = "Library location could not be read";

    private readonly string _missing;
    private readonly string _appHome;
    private readonly MissingLibraryKind _kind;
    private readonly TextBlock _status;
    private readonly Button _startNew;
    private string? _emptyChosen;

    /// <summary>Test seam: the folder picked by Choose folder (null = cancelled). Null shows the Windows folder picker.</summary>
    internal Func<Task<string?>>? FolderPicker { get; set; }

    internal MissingLibraryWindow(string missing, string appHome)
        : this(new MissingLibraryInfo(missing, MissingLibraryKind.Gone), appHome)
    {
    }

    internal MissingLibraryWindow(MissingLibraryInfo info, string appHome)
    {
        var missing = info.Folder;
        _missing = missing;
        _appHome = appHome;
        _kind = info.Kind;
        var root = Path.GetPathRoot(missing) ?? "";
        // V200-19 G1: a network root whose server is down must not hold the window up.
        var driveThere = root.Length > 0 && LibraryLocation.Bounded(Directory.Exists, LibraryLocation.StartCheckLimit)(root);
        var heading = Heading = info.Kind switch
        {
            MissingLibraryKind.PointerUnreadable => PointerHeadingText,
            MissingLibraryKind.NotALibrary => NotALibraryHeadingText,
            _ => driveThere ? FolderHeadingText : HeadingText,
        };
        // DialogShell.Style blanks Title, so the heading keeps its own copy (as RemoveGameWindow, S1024).
        Title = heading;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 520);
        // V200-19 LF4 G5: this is the only window (no main window behind it), so it carries the app's name on its bar and taskbar button;
        // the screen reader keeps the heading (DialogShell.Style moved it to the automation name).
        Title = AppTitle;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; // no owner: this is the only window

        var drive = root.Length > 0 ? root.TrimEnd('\\') : missing;
        // V200-19 LF D9: a bare drive reads "drive C", so no sentence shows "C::" or "C:,".
        if (drive.Length == 2 && drive[1] == ':')
        {
            drive = "drive " + drive[0];
        }

        var text = new StackPanel { Spacing = 8 };
        var line = Ui.Text(info.Kind switch
        {
            MissingLibraryKind.PointerUnreadable =>
                "Tallgrass keeps the place of your library in a small file, and that file could not be read just now (another program may be using it). Tallgrass has not changed or removed anything.",
            MissingLibraryKind.NotALibrary =>
                $"The library folder is on {drive}, but it holds no Tallgrass library now: it may be a different drive with the same letter, or the folder was emptied. Tallgrass has not changed or removed anything.",
            _ when driveThere => $"Your library folder is no longer on {drive}. It may have been moved or renamed. Tallgrass has not changed or removed anything.",
            _ => $"Your library is on {drive}, which is not connected, so Tallgrass cannot open it. Tallgrass has not changed or removed anything.",
        });
        line.Name = "MissingLibraryMessage";
        var where = PathLine(info.Kind == MissingLibraryKind.PointerUnreadable ? "File:" : "Library folder:", missing);
        var how = Ui.Hint(info.Kind == MissingLibraryKind.PointerUnreadable
            ? "Press Retry in a moment, or choose the folder where the library is."
            : "Plug the drive in and press Retry, or choose the folder where the library is now.");
        _status = Ui.Error("");
        _status.Name = "MissingLibraryStatus";
        _status.IsVisible = false;
        foreach (var t in new[] { line, how, _status })
        {
            t.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        }

        // V200-19 G1: an empty folder starts a new library only after this second, explicit press.
        _startNew = DialogShell.Ghost("Start a new library there", isCancel: false);
        _startNew.Name = "MissingLibraryStartNewButton";
        _startNew.IsVisible = false;
        _startNew.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        _startNew.Click += (_, _) => StartNew();
        text.Children.AddRange([line, where, how, _status, _startNew]);

        var retry = DialogShell.Primary("Retry");
        retry.Name = "MissingLibraryRetryButton";
        retry.Click += (_, _) => Retry();
        var choose = DialogShell.Ghost("Choose folder", isCancel: false);
        choose.Name = "MissingLibraryChooseButton";
        choose.Click += (_, _) => CrashNet.SafeAsync(ChooseAsync);
        var close = DialogShell.Ghost("Close");
        close.Name = "MissingLibraryCloseButton";
        close.Click += (_, _) => Close();

        Content = DialogShell.Build("Warning", heading, text, [retry, choose, close]);
    }

    internal const string AppTitle = "Tallgrass";

    /// <summary>V200-19 LF4 G5: "Library folder: C:\...\Library" on one line where it fits, else broken only after a path separator (text
    /// wrapping broke it after "C:"). Each piece is one unbroken text; the line's whole text is <see cref="FolderText"/>.</summary>
    private WrapPanel PathLine(string label, string path)
    {
        FolderText = label + " " + path;
        var panel = new WrapPanel { Name = "MissingLibraryFolder" };
        Avalonia.Automation.AutomationProperties.SetName(panel, FolderText);
        var head = Ui.Hint(label);
        head.Margin = new Avalonia.Thickness(0, 0, 4, 0);
        panel.Children.Add(head);
        var start = 0;
        for (var i = 0; i < path.Length; i++)
        {
            if (path[i] is '\\' or '/' || i == path.Length - 1)
            {
                var piece = Ui.Hint(path[start..(i + 1)]);
                piece.TextWrapping = Avalonia.Media.TextWrapping.NoWrap;
                piece.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis; // one name longer than the line
                panel.Children.Add(piece);
                start = i + 1;
            }
        }

        return panel;
    }

    /// <summary>The folder line's text: its label and the whole path.</summary>
    internal string FolderText { get; private set; } = "";

    /// <summary>True once Retry found the folder or a folder was chosen: Tallgrass starts again on it.</summary>
    internal bool StartAgain { get; private set; }

    /// <summary>The heading shown: the drive is not connected, or the drive is there but the folder is gone.</summary>
    internal string Heading { get; }

    internal string StatusText =>_status.IsVisible ? _status.Text ?? "" : "";

    /// <summary>Starts again when the folder is back; otherwise says it is still missing.</summary>
    internal void Retry()
    {
        var exists = LibraryLocation.Bounded(Directory.Exists, LibraryLocation.StartCheckLimit);
        var back = _kind == MissingLibraryKind.PointerUnreadable
            ? LibraryLocation.MissingMoved(_appHome, exists, LibraryLocation.Bounded(LibraryLocation.IsLibrary, LibraryLocation.StartCheckLimit)) is null
            : exists(_missing) && LibraryLocation.IsLibrary(_missing);
        if (back)
        {
            AppDiagnostics.Log.Info("missing library is back: " + _missing);
            StartAgain = true;
            Close();
            return;
        }

        ShowProblem("Still not found. Check the drive is plugged in and shows in File Explorer, then press Retry.");
    }

    /// <summary>Points Tallgrass at a picked library folder (or an empty one) and starts again; refuses any other folder.</summary>
    internal async Task ChooseAsync()
    {
        var folder = FolderPicker is not null ? await FolderPicker() : await PickAsync();
        if (folder is null)
        {
            return;
        }

        _emptyChosen = null;
        _startNew.IsVisible = false;
        if (LibraryLocation.ChosenFolderProblem(folder) is { } problem)
        {
            ShowProblem(problem);
            return;
        }

        if (!LibraryLocation.IsLibrary(folder))
        {
            // V200-19 G1: an empty folder means "start again", which leaves the old library behind: say so and wait for a yes.
            _emptyChosen = folder;
            ShowProblem($"That folder is empty. Tallgrass would start a new, empty library there and stop opening the one in {_missing} (it is not changed or removed).");
            _startNew.IsVisible = true;
            return;
        }

        Use(folder);
    }

    /// <summary>The second press for an empty folder: a new library starts there.</summary>
    internal void StartNew()
    {
        if (_emptyChosen is { } folder)
        {
            Use(folder);
        }
    }

    private void Use(string folder)
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            LibraryLocation.MarkAsLibrary(full);
            LibraryLocation.WritePointer(_appHome, full); // the old pointer is kept in library-location.previous.txt
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowProblem("Tallgrass could not save that choice (" + ex.Message.TrimEnd('.') + ").");
            return;
        }

        AppDiagnostics.Log.Info($"missing library {_missing}: now {folder}");
        StartAgain = true;
        Close();
    }

    private void ShowProblem(string text)
    {
        _status.Text = text;
        _status.IsVisible = true;
    }

    private async Task<string?> PickAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose the library folder",
                AllowMultiple = false,
            });
            return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Warn("folder picker failed: " + ex.Message);
            ShowProblem("The folder picker could not open.");
            return null;
        }
    }
}
