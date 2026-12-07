using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-16: the 3-screen first run (FirstRunView) laid over the window for a new install only (AppPrefs.FirstRunPending).</summary>
public partial class MainWindow
{
    /// <summary>The first run on show, or null.</summary>
    internal FirstRunView? FirstRun { get; private set; }

    /// <summary>The library's game count when the running import started (screen 2's live count adds to it).</summary>
    private int _firstRunCountBefore;

    /// <summary>Shows the first run when the start-up upgrade marked this library as a new install.</summary>
    private void ShowFirstRunIfDue()
    {
        if (ReadPrefs().FirstRunPending)
        {
            ShowFirstRun();
        }
    }

    internal void ShowFirstRun()
    {
        if (FirstRun is not null)
        {
            return;
        }

        FirstRun = new FirstRunView(this);
        FirstRunHost.Content = FirstRun;
        FirstRunHost.IsVisible = true;
        MainRoot.IsEnabled = false; // Tab, arrows and the pad stay on the first run, not on the page under it
        AppDiagnostics.Log.Info("first run: shown");
    }

    /// <summary>Ends the first run (finished, or skipped from any screen): it never comes back, and Home shows the library.</summary>
    internal void EndFirstRun(bool skipped)
    {
        if (FirstRun is not { } view)
        {
            return;
        }

        AppDiagnostics.Log.Info($"first run: {(skipped ? "skipped at" : "finished after")} screen {view.Step} with {view.GamesFound} games");
        FirstRun = null;
        FirstRunHost.Content = null;
        FirstRunHost.IsVisible = false;
        MainRoot.IsEnabled = true;
        SaveSetting(() => Prefs.Apply(s => s.FinishFirstRun()));
        Navigate(AppPage.Home);
        Home.BuildHomeCards();
    }

    /// <summary>Screen 2's primary: the same folder pick and import as "Add folder" (V200-15), so the toast, Stop and the report all apply.</summary>
    internal void ChooseFirstRunFolder() => OnAddFolderClick(null, new Avalonia.Interactivity.RoutedEventArgs());

    private void FirstRunImportStarting() => _firstRunCountBefore = _tileManifest.Count;
}
