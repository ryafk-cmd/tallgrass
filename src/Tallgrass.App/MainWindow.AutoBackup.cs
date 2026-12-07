using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V135-1: the automatic local library backup. Settings > Library picks how often, how many to keep and the folder; the
/// work is <see cref="ScheduledBackup.RunIfDue"/> (which reuses the whole-library backup), run at start in the background and at close.</summary>
public partial class MainWindow
{
    private int _autoBackupRunning;

    /// <summary>Test-only: the clock the automatic backup uses.</summary>
    internal Func<DateTimeOffset> AutoBackupNow { get; set; } = () => DateTimeOffset.Now;

    /// <summary>Task V200-24 (A5): backups are on by default (every 3 days). The headless test host sets this false so its windows keep
    /// today's Off unless a test picks an interval (<see cref="AppPrefs.AutoBackupChosen"/>); the app itself never changes it.</summary>
    internal static bool AutoBackupDefaultOn { get; set; } = true;

    /// <summary>Test-only: true while the start-up backup runs in the background.</summary>
    internal bool AutoBackupRunningForTest => Volatile.Read(ref _autoBackupRunning) == 1;

    /// <summary>The backup interval in effect: the prefs' days, or 0 in the test host for a player who never picked one.</summary>
    private static int BackupDays(AppPrefs prefs) =>
        !AutoBackupDefaultOn && !prefs.AutoBackupChosen ? 0 : ScheduledBackup.NormaliseDays(prefs.AutoBackupDays);

    /// <summary>Task V200-24 (A5): at start, once, a player who never picked an interval gets the default on (an older prefs file holds an
    /// explicit Off). Skipped in the test host (<see cref="AutoBackupDefaultOn"/>), so test libraries keep their prefs files as written.</summary>
    private void UpgradeAutoBackupDefault()
    {
        if (!AutoBackupDefaultOn)
        {
            return;
        }

        try
        {
            Prefs.Apply(s => s.UpgradeAutoBackupDefault());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the automatic backup default could not be checked", ex);
        }
    }

    internal void InitAutoBackup()
    {
        AutoBackupDaysCombo.ItemsSource = ScheduledBackup.DayChoices.Select(ScheduledBackup.DayLabel).ToList();
        AutoBackupKeepCombo.ItemsSource = ScheduledBackup.KeepChoices.Select(ScheduledBackup.KeepLabel).ToList();
        AutoBackupDaysCombo.SelectionChanged += (_, _) =>
        {
            if (!_settingsLoading && AutoBackupDaysCombo.SelectedIndex >= 0)
            {
                var days = ScheduledBackup.DayChoices[AutoBackupDaysCombo.SelectedIndex];
                SaveSetting(() => Prefs.Apply(s => s.SetAutoBackupDays(days)));
                RefreshAutoBackupText(ReadPrefs());
            }
        };
        AutoBackupKeepCombo.SelectionChanged += (_, _) =>
        {
            if (!_settingsLoading && AutoBackupKeepCombo.SelectedIndex >= 0)
            {
                var keep = ScheduledBackup.KeepChoices[AutoBackupKeepCombo.SelectedIndex];
                SaveSetting(() => Prefs.Apply(s => s.SetAutoBackupKeep(keep)));
            }
        };
    }

    internal void LoadAutoBackupSetting(AppPrefs prefs)
    {
        AutoBackupDaysCombo.SelectedIndex = Math.Max(0, ScheduledBackup.DayChoices.ToList().IndexOf(BackupDays(prefs)));
        AutoBackupKeepCombo.SelectedIndex = Math.Max(0, ScheduledBackup.KeepChoices.ToList().IndexOf(ScheduledBackup.NormaliseKeep(prefs.AutoBackupKeep)));
        RefreshAutoBackupText(prefs);
    }

    private void RefreshAutoBackupText(AppPrefs prefs)
    {
        var folder = ScheduledBackup.FolderFor(prefs, _libraryRoot);
        AutoBackupFolderText.Text = string.IsNullOrWhiteSpace(prefs.AutoBackupFolder)
            ? $"Folder: the \"{ScheduledBackup.DefaultFolderName}\" folder next to your library."
            : "Folder: " + folder;
        AutoBackupDefaultButton.IsEnabled = !string.IsNullOrWhiteSpace(prefs.AutoBackupFolder);
        AutoBackupStatusText.Text = BackupDays(prefs) <= 0 ? ""
            : WholeLibraryBackup.Refusal(_libraryRoot, folder) is { } why ? RefusalPrefix + why // review follow-up 4: stays said here
            : ScheduledBackup.LastLine(folder, AutoBackupNow());
        AutoBackupStatusText.IsVisible = AutoBackupStatusText.Text.Length > 0;
    }

    private void OnAutoBackupChooseClick(object? sender, RoutedEventArgs e) => CrashNet.SafeAsync(async () =>
    {
        var folder = await PickBackupFolderAsync();
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        if (WholeLibraryBackup.Refusal(_libraryRoot, folder) is { } why)
        {
            AutoBackupStatusText.Text = why; // a refused folder is never saved
            AutoBackupStatusText.IsVisible = true;
            return;
        }

        SaveSetting(() => Prefs.Apply(s => s.SetAutoBackupFolder(folder)));
        RefreshAutoBackupText(ReadPrefs());
    });

    private void OnAutoBackupDefaultClick(object? sender, RoutedEventArgs e)
    {
        SaveSetting(() => Prefs.Apply(s => s.SetAutoBackupFolder("")));
        RefreshAutoBackupText(ReadPrefs());
    }

    /// <summary>Start of the app: one backup off the UI thread when it is due. Silent unless it fails or makes a backup.</summary>
    private void AutoBackupInBackground()
    {
        AppPrefs prefs;
        try
        {
            prefs = ReadPrefs();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            return;
        }

        if (BackupDays(prefs) == 0 || Interlocked.Exchange(ref _autoBackupRunning, 1) == 1)
        {
            return;
        }

        var gameRunning = GameOpenCheck();
        var now = AutoBackupNow();
        _ = Task.Run(() =>
        {
            try
            {
                var r = ScheduledBackup.RunIfDue(_libraryRoot, prefs, now, gameRunning);
                Dispatcher.UIThread.Post(() => AfterAutoBackup(r));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppDiagnostics.Log.Error("automatic backup failed", ex);
            }
            finally
            {
                Volatile.Write(ref _autoBackupRunning, 0);
            }
        });
    }

    /// <summary>Closing the window: a due backup is made first. Returns false (and says why) while the start-up backup is still running.</summary>
    private bool AutoBackupOnClose()
    {
        if (Volatile.Read(ref _autoBackupRunning) == 1)
        {
            ShowStatus("An automatic backup is still running; close again when it has finished.");
            return false;
        }

        try
        {
            var prefs = ReadPrefs();
            if (BackupDays(prefs) > 0)
            {
                AfterAutoBackup(ScheduledBackup.RunIfDue(_libraryRoot, prefs, AutoBackupNow(), GameOpenCheck()));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("automatic backup failed", ex);
        }

        return true;
    }

    private void AfterAutoBackup(ScheduledBackupResult r)
    {
        if (r.Ran)
        {
            AppDiagnostics.Log.Info($"automatic backup: ok={r.Ok} pruned={r.Pruned} {r.Message}");
        }

        if (!r.Ok && (r.Ran || FirstRefusalForThisLibrary()))
        {
            ShowStatus(RefusalPrefix + r.Message);
        }
        else if (r.Ran && r.Ok)
        {
            RememberRefusalShown(""); // a working backup: a later refusal is news again
        }

        RefreshAutoBackupText(ReadPrefs());
    }

    private const string RefusalPrefix = "Automatic backup: ";

    /// <summary>Review follow-up 4: a refusal (the backup never ran, e.g. a library in a cloud-sync folder) is the same at every start, so it
    /// is shown once per library path (remembered in prefs); Settings > Library keeps saying it. A backup that ran and failed always shows.</summary>
    private bool FirstRefusalForThisLibrary()
    {
        if (string.Equals(ReadPrefs().AutoBackupRefusalShownFor, _libraryRoot, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        RememberRefusalShown(_libraryRoot);
        return true;
    }

    private void RememberRefusalShown(string libraryRoot)
    {
        try
        {
            if (!string.Equals(ReadPrefs().AutoBackupRefusalShownFor, libraryRoot, StringComparison.OrdinalIgnoreCase))
            {
                Prefs.Apply(s => s.SetAutoBackupRefusalShownFor(libraryRoot));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the automatic backup note could not be remembered", ex);
        }
    }
}
