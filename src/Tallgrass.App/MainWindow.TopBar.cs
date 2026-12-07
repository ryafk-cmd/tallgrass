using Avalonia.Controls;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V115-11a (D-07): the right side of the top bar, search, the profile chip and the clock. Search is the library filter
/// (feature `library`) and the chip is a second way into Profiles (feature `profiles`, home Tools), so no new feature is declared.</summary>
public partial class MainWindow
{
    private DispatcherTimer? _clockTimer;

    /// <summary>Narrower than this the clock goes and the search box shrinks; narrower than <see cref="BarNarrow"/> the chip goes too.</summary>
    private const double BarCompact = 960, BarNarrow = 760, BarTight = 820;

    internal void InitTopBar()
    {
        ProfileChip.Click += (_, _) => Navigate(AppPage.Profiles);
        UpdateClock();
        _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) => CrashNet.Safe(UpdateClock));
        _clockTimer.Start();
        Closed += (_, _) => _clockTimer?.Stop();
        SizeChanged += (_, e) =>
        {
            FitTopBar(e.NewSize.Width);
            FitGamePage(e.NewSize);
        };
        // V115-S2: the bar is the title bar. Only the empty part of it drags the window; the buttons, search and chip stay clicks.
        TitleBar.MarkDragArea(TitleDrag);
        TitleBar.DimWhenInactive(this, TitleBarRow);
        TitleBar.HideDrawnTitle(this);
        RefreshProfileChip();
    }

    private string? _clockOverride;

    private void UpdateClock() => ClockText.Text = _clockOverride ?? DateTime.Now.ToString("t", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Visual-regression pictures must not change with the time of day: pins the clock text.</summary>
    internal void FreezeClockForTest(string text)
    {
        _clockOverride = text;
        UpdateClock();
    }

    /// <summary>The chip shows the active profile (the default one is called "Default" until renamed); it is hidden when profiles are off.</summary>
    private void RefreshProfileChip()
    {
        if (ActiveProfiles is not { } store)
        {
            ProfileChip.IsVisible = false;
            return;
        }

        var active = store.List().FirstOrDefault(p => p.IsActive);
        var name = string.IsNullOrWhiteSpace(active?.Name) ? "Default" : active.Name;
        ProfileName.Text = name;
        ProfileInitial.Text = name[..1].ToUpperInvariant();
        ProfileChip.IsVisible = Bounds.Width == 0 || Bounds.Width >= BarNarrow;
    }

    /// <summary>The page column's width token (the bar and the pages share it).</summary>
    private double MaxColumnWidth => this.TryFindResource("TgContentMaxWidth", ActualThemeVariant, out var v) && v is double d ? d : 1280;

    private void FitTopBar(double width)
    {
        ClockText.IsVisible = width >= BarCompact;
        SearchBox.Width = width >= BarCompact ? 200 : width >= BarTight ? 140 : 112; // V124-3: 84 clipped "Search" to "Sear" beside the icon
        // "Search games" clipped to "Search gam" at 140 wide (V116-4 D5): the short word fits every narrower width.
        SearchBox.PlaceholderText = width >= BarCompact ? "Search games" : "Search";
        // Under BarTight the name goes (the mark stays) so the four hubs and the search still fit left of the caption buttons.
        BrandName.IsVisible = width >= BarTight;
        TopBar.Margin = new Avalonia.Thickness(width >= BarTight ? 24 : 16, 0);
        ProfileChip.IsVisible = ActiveProfiles is not null && width >= BarNarrow;
        // The system caption buttons sit over the bar's right edge: on a narrow window the bar's right side gives way to them.
        // LF2-2: from 1200 up the column gets a 16 px extra margin each side (40 px gutters); under it the 24 px page padding stays.
        var extra = width >= GutterBreakpoint ? GutterExtra : 0;
        var side = new Avalonia.Thickness(extra, 0);
        TitleContent.Margin = side;
        BackHost.Margin = new Avalonia.Thickness(extra, 8, extra, 0);
        PageHost.Margin = side;
        TitleContent.Padding = new Avalonia.Thickness(0, 0, TitleBar.RightClearance(width, MaxColumnWidth + 2 * extra, 24 + extra), 0);
    }

    private double GutterBreakpoint => ThemeDouble("TgGutterBreakpoint", 1200);
    private double GutterExtra => ThemeDouble("TgGutterExtra", 16);

    private double ThemeDouble(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is double d ? d : fallback;

    /// <summary>Typing in the top-bar search from another page takes the player to the library, where the filter shows.</summary>
    internal void SearchFromAnyPage()
    {
        if (_page != AppPage.Home && !string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            Navigate(AppPage.Home);
        }
    }
}
