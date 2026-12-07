namespace Tallgrass.App;

/// <summary>Task V127-3: the Couch tournament page (V127-2 is the bracket). V200-14 step 2.6: it lives inside the Link Room ("Set up a
/// tournament"); a Comfort feature, so with its Extra off the Link Room has no button and Navigate sends a stale link elsewhere. The page
/// is <see cref="TournamentView"/>.</summary>
public partial class MainWindow
{
    private TournamentView? _tournamentView;

    internal TournamentView? TournamentPage => _tournamentView;

    private void OpenTournament()
    {
        TournamentPanel.Children.Clear();
        _tournamentView = new TournamentView(_libraryRoot, () => Navigate(AppPage.LinkRoom));
        TournamentPanel.Children.Add(_tournamentView);
    }
}
