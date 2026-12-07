using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V138-2: shows the Session summary card when the Player for a game exits (Settings > Play switch, off in Classic).
/// The session is the newest Journal session that began after the Player was started; no recorded session means no card.</summary>
public partial class MainWindow
{
    /// <summary>Builds the summary for the session that began at or after <paramref name="launched"/>, or null when none was recorded
    /// or the switch is off. Battle and catch counts are only trusted for GB/GBC/GBA games with the Battle recap switch on.</summary>
    internal static SessionSummary? SummaryForExit(string libraryRoot, LibraryEntry entry, DateTimeOffset launched, AppPrefs prefs)
    {
        if (!prefs.SessionSummaryOn)
        {
            return null;
        }

        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        JournalSession? session;
        try
        {
            var store = new JournalStore(libraryRoot);
            session = store.Read(store.KeyFor(romPath)).Sessions
                .Where(s => s.StartTime is { } start && start >= launched.AddSeconds(-2))
                .OrderBy(s => s.StartTime)
                .LastOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            AppDiagnostics.Log.Error("session summary: journal not readable", ex);
            return null;
        }

        if (session is null)
        {
            return null;
        }

        var liveReader = prefs.BattleRecapOn
            && entry.System is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance;
        return SessionSummary.Load(libraryRoot, romPath, session, liveReader);
    }

    /// <summary>The "game closed" action for one launch: the save sync (V15-8), then the summary card. The launch time is taken now.</summary>
    private Action ExitHandler(LibraryEntry entry)
    {
        var launched = DateTimeOffset.Now;
        return () =>
        {
            SyncInBackground();
            Dispatcher.UIThread.Post(() => TvPlayerEnded(entry)); // V200-17: back to Big Picture on the same cover
            ShowSessionSummaryAfterExit(entry, launched);
        };
    }

    /// <summary>Called from the Player's Exited event (a worker thread): reads the summary off the UI thread, then opens the card.</summary>
    private void ShowSessionSummaryAfterExit(LibraryEntry entry, DateTimeOffset launched)
    {
        try
        {
            var summary = SummaryForExit(_libraryRoot, entry, launched, ReadPrefs());
            if (summary is null)
            {
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    OpenSessionSummary(entry.Title, summary);
                }
                catch (Exception ex)
                {
                    AppDiagnostics.Log.Error("session summary window failed", ex);
                }
            });
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error("session summary failed", ex);
        }
    }

    internal void OpenSessionSummary(string gameTitle, SessionSummary summary)
    {
        var dialog = new SessionSummaryWindow(gameTitle, summary);
        AttachDialogPad(dialog);
        dialog.Show(this);
    }
}
