using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V122-4: the Link Table, a strip above the Link Room's seat cards: two cartridges joined by a cable, and the two traded Pokemon
/// crossing it. What it shows comes from <see cref="LinkTableModel"/> (Core, tested without a window); this class only draws it. The cross plays
/// once the link window has closed and the saves are read (a trade cannot be seen live), over <see cref="LinkTableModel.CrossLength"/>, and is
/// skipped (Done at once) when <see cref="PageFade.IsOn"/> is false: Reduce Motion, or Windows animations off.</summary>
internal sealed class LinkTableStrip : Border
{
    private const double LaneHeight = 48;
    private const int FrameMs = 16;
    private readonly TextBlock _leftTitle = Ui.Text("Pick a game", "strong");
    private readonly TextBlock _rightTitle = Ui.Text("Pick a game", "strong");
    private readonly TextBlock _leftKind = Ui.Hint("");
    private readonly TextBlock _rightKind = Ui.Hint("");
    private readonly Border _leftWash = new();
    private readonly Border _rightWash = new();
    private readonly Border _cable = new();
    private readonly TextBlock _caption = Ui.Hint("");
    private readonly Border _leftPill;
    private readonly Border _rightPill;
    private readonly TextBlock _leftPillText = Ui.Text("", "crossmontext");
    private readonly TextBlock _rightPillText = Ui.Text("", "crossmontext");
    private readonly Grid _lane;
    private readonly TranslateTransform _leftMove = new();
    private readonly TranslateTransform _rightMove = new();
    private DispatcherTimer? _timer;
    private System.Diagnostics.Stopwatch? _clock;
    private IReadOnlyList<LinkTrade> _trades = [];
    private string _pair = "";
    private LinkTableModel _model = LinkTableModel.Waiting(false);

    internal LinkTableStrip()
    {
        Classes.Add("card");
        Avalonia.Automation.AutomationProperties.SetName(this, "Link Table");

        _leftPill = new Border { Child = _leftPillText, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _leftMove };
        _rightPill = new Border { Child = _rightPillText, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _rightMove };
        _leftPill.Classes.Add("crossmon");
        _rightPill.Classes.Add("crossmon");
        Grid.SetRow(_rightPill, 1);
        _lane = new Grid { RowDefinitions = new RowDefinitions($"{LaneHeight},{LaneHeight}"), Children = { _leftPill, _rightPill } };
        _lane.SizeChanged += (_, _) => Place(_model.Progress);
        _leftPill.SizeChanged += (_, _) => Place(_model.Progress);
        _rightPill.SizeChanged += (_, _) => Place(_model.Progress);

        _cable.Classes.Add("cable");
        var link = Ui.Icon("LinkSimple", 32);
        link.HorizontalAlignment = HorizontalAlignment.Center;
        // V146-1: the top margin (= gap 8 + cable 4) balances the cable under the icon, so the icon sits on the cartridges' centre line (was ~6 px high).
        var middle = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto"), VerticalAlignment = VerticalAlignment.Center, RowSpacing = 8, Margin = new Thickness(0, 12, 0, 0), Children = { link, _cable } };
        link.Name = "LinkTableIcon";
        Grid.SetRow(_cable, 1);

        var cartridges = new Grid { ColumnDefinitions = new ColumnDefinitions("*,224,*"), ColumnSpacing = 16 }; // V130-5: the same columns as the seat cards below (LinkRoomView.BuildTable), so cartridge and picker share edges
        var left = Cartridge(_leftTitle, _leftKind, _leftWash);
        var right = Cartridge(_rightTitle, _rightKind, _rightWash);
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(right, 2);
        cartridges.Children.Add(left);
        cartridges.Children.Add(middle);
        cartridges.Children.Add(right);

        Child = new StackPanel { Spacing = 12, Children = { cartridges, _lane, _caption } };
        Show();
    }

    /// <summary>What the strip draws now (test seam).</summary>
    internal LinkTableModel Model => _model;

    internal string PillText(bool left) => (left ? _leftPillText : _rightPillText).Text ?? "";

    internal bool PillsVisible => _leftPill.IsVisible;

    /// <summary>The two travel lanes take room only while a trade is crossing (V128-2).</summary>
    internal bool LaneVisible => _lane.IsVisible;

    internal string LeftHeading => _leftTitle.Text ?? "";

    internal string LeftDetail => _leftKind.Text ?? "";

    /// <summary>V131-4: a cartridge takes a wash of its game's own accent (the colour the library cover and the ambient backdrop already use), so two
    /// cartridges of the same console read as two different games without printing the names the pickers below carry.</summary>
    private static Border Cartridge(TextBlock title, TextBlock kind, Border wash)
    {
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        kind.TextWrapping = TextWrapping.NoWrap;
        wash.IsHitTestVisible = false;
        var text = new StackPanel { Spacing = 4, Margin = new Thickness(16, 12), Children = { title, kind } };
        var cart = new Border { Padding = new Thickness(0), ClipToBounds = true, Child = new Grid { Children = { wash, text } } };
        cart.Classes.Add("cartridge");
        return cart;
    }

    private static void Tint(Border wash, LibraryEntry? game) =>
        wash.Background = game is null ? null : HubLook.AmbientWashBrush(GameAccent.For(game.Title));

    /// <summary>Labels the two cartridges with console and generation (V130-2: the game names already sit in the pickers just below, so the strip does
    /// not repeat them). The titles are only the pair key: a different pair than last time resets the strip to Waiting; the same pair keeps whatever it shows.</summary>
    internal void SetGames(LibraryEntry? left, LibraryEntry? right)
    {
        _leftTitle.Text = left is null ? "Pick a game" : LibraryCards.ConsoleLabel(left.System);
        _rightTitle.Text = right is null ? "Pick a game" : LibraryCards.ConsoleLabel(right.System);
        _leftKind.Text = left is null ? " " : $"Generation {left.Generation}";
        _rightKind.Text = right is null ? " " : $"Generation {right.Generation}";
        Tint(_leftWash, left);
        Tint(_rightWash, right);
        var pair = $"{left?.Title}\n{right?.Title}";
        if (pair != _pair)
        {
            _pair = pair;
            Reset(false);
        }
    }

    /// <summary>Back to Waiting: nothing crosses (a session is about to start, is running, or the pair changed).</summary>
    internal void Reset(bool sessionRunning)
    {
        StopTimer();
        _trades = [];
        _model = LinkTableModel.Waiting(sessionRunning);
        Show();
    }

    /// <summary>A battle session finished: Done, nothing crossed.</summary>
    internal void ShowBattled()
    {
        StopTimer();
        _model = LinkTableModel.Battled();
        Show();
    }

    /// <summary>A trade session finished with these summaries: play the cross (or show Done at once when motion is off).</summary>
    internal void Play(IReadOnlyList<LinkTrade> trades)
    {
        StopTimer();
        _trades = trades;
        _model = LinkTableModel.After(trades, TimeSpan.Zero, PageFade.IsOn);
        Show();
        if (_model.State != LinkTableState.Trading)
        {
            return;
        }

        _clock = System.Diagnostics.Stopwatch.StartNew();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(FrameMs), DispatcherPriority.Render, (_, _) => CrashNet.Safe(() => Advance(_clock!.Elapsed)));
        _timer.Start();
    }

    /// <summary>Moves the cross to <paramref name="elapsed"/> into it (the timer's tick; tests call it directly).</summary>
    internal void Advance(TimeSpan elapsed)
    {
        _model = LinkTableModel.After(_trades, elapsed, PageFade.IsOn);
        Show();
        if (_model.State != LinkTableState.Trading)
        {
            StopTimer();
        }
    }

    private void StopTimer()
    {
        _timer?.Stop();
        _timer = null;
        _clock = null;
    }

    private void Show()
    {
        _caption.Text = _model.Caption;
        _cable.Classes.Set("live", _model.State == LinkTableState.Trading);
        var crossed = _model.LeftMon is not null && _model.RightMon is not null;
        _leftPill.IsVisible = crossed;
        _rightPill.IsVisible = crossed;
        _lane.IsVisible = crossed; // V128-2: the two empty 48 px lanes left a 96 px void under the cartridges whenever nothing was crossing
        _leftPillText.Text = _model.LeftMon ?? "";
        _rightPillText.Text = _model.RightMon ?? "";
        Place(_model.Progress);
        Avalonia.Automation.AutomationProperties.SetName(this, $"Link Table: {_model.Caption}");
    }

    /// <summary>The left Pokemon travels from the left edge to the right edge of the lane, the right one the other way, in their own rows so they pass
    /// without overlapping.</summary>
    private void Place(double progress)
    {
        _leftMove.X = progress * Math.Max(0, _lane.Bounds.Width - _leftPill.Bounds.Width);
        _rightMove.X = -progress * Math.Max(0, _lane.Bounds.Width - _rightPill.Bounds.Width);
    }
}
