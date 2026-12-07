using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-8: Collection > Year in review. A scaled preview of the 1080 x 1920 card, two period chips (this year, last 30 days),
/// four switches for what the card shows and Save picture. Reads the journal once when the page opens (and again when the period changes);
/// switches only redraw. Nothing leaves the PC: the picture goes to a folder the player chooses.</summary>
internal sealed class YearView : StackPanel
{
    private const double PreviewWidth = 288;

    private readonly Func<YearPeriodKind, Task<YearInReviewModel>> _load;
    private readonly Func<byte[], string, Task<string>> _save;
    private readonly Image _preview = new() { Width = PreviewWidth, Height = PreviewWidth * YearCardRenderer.Height / YearCardRenderer.Width, Stretch = Stretch.Uniform };
    private readonly Border _previewFrame = new() { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _body;
    private readonly TextBlock _switchHint = Ui.Hint("Switch a block off and the preview redraws without it.");
    private readonly StackPanel _options = new() { Spacing = 12 };
    private readonly TextBlock _empty = Ui.Hint(YearInReview.EmptyText);
    private readonly TextBlock _reading = Ui.Hint("Reading your saves...");
    private readonly TextBlock _status = Ui.Small("");
    private readonly Button _saveButton = new() { Content = "Save picture...", Name = "YearSaveButton", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ToggleButton _yearChip = new() { Content = "", Name = "YearPeriodYear" };
    private readonly ToggleButton _monthChip = new() { Content = "Last 30 days", Name = "YearPeriodLast30" };
    private readonly ToggleSwitch _games = Switch("YearGames", "Hours per game");
    private readonly ToggleSwitch _milestones = Switch("YearMilestones", "Shinies, Nuzlockes and badges");
    private readonly ToggleSwitch _busiest = Switch("YearBusiest", "Busiest day");
    private readonly ToggleSwitch _totals = Switch("YearTotals", "Total hours");
    private YearPeriodKind _kind = YearPeriodKind.Year;
    private YearInReviewModel _model;
    private bool _building;
    private int _loadId;

    /// <summary>The loader reads every save through PKHeX, so the app hands it a background task; a loader that is already finished
    /// (the tests') updates the page in the same step.</summary>
    public YearView(Func<YearPeriodKind, Task<YearInReviewModel>> load, Func<byte[], string, Task<string>> save)
    {
        _load = load;
        _save = save;
        Spacing = 16;
        Children.Add(Ui.PageHeader("Year in review", "A picture of your play, made from the Journal. Nothing leaves this PC: you choose where it is saved."));

        _yearChip.Classes.Add("dexchip");
        _monthChip.Classes.Add("dexchip");
        foreach (var chip in new[] { _yearChip, _monthChip })
        {
            chip.Height = 40;
            chip.Padding = new Thickness(16, 0);
            chip.HorizontalContentAlignment = HorizontalAlignment.Center;
            chip.VerticalContentAlignment = VerticalAlignment.Center;
        }

        _yearChip.IsCheckedChanged += (_, _) => OnChip(_yearChip, YearPeriodKind.Year);
        _monthChip.IsCheckedChanged += (_, _) => OnChip(_monthChip, YearPeriodKind.Last30Days);
        _saveButton.Classes.Add("cta");
        _saveButton.Height = 40;
        _saveButton.Padding = new Thickness(24, 0);
        _saveButton.VerticalContentAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(_saveButton, "Save picture");
        _saveButton.Click += (_, _) => CrashNet.SafeAsync(SaveAsync);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        bar.Children.Add(_yearChip);
        bar.Children.Add(_monthChip);

        foreach (var box in new[] { _games, _milestones, _busiest, _totals })
        {
            box.IsCheckedChanged += (_, _) =>
            {
                if (!_building)
                {
                    Redraw();
                }
            };
            _options.Children.Add(box);
        }

        _status.TextWrapping = TextWrapping.Wrap;
        _status.IsVisible = false;
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.IsVisible = false;

        _previewFrame.Child = _preview;
        _previewFrame.Bind(Border.CornerRadiusProperty, _previewFrame.GetResourceObservable("TgRadiusCard"));
        var side = new StackPanel { Spacing = 12, MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Left };
        side.Children.Add(bar);
        side.Children.Add(Ui.WithMargin(Ui.H3("What goes on the card"), 0, 12, 0, 0));
        side.Children.Add(_switchHint);
        side.Children.Add(_options);
        side.Children.Add(_empty);
        side.Children.Add(_reading);
        side.Children.Add(Ui.WithMargin(_saveButton, 0, 12, 0, 0));
        side.Children.Add(_status);

        _body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 32 };
        _body.Children.Add(_previewFrame);
        Grid.SetColumn(side, 1);
        _body.Children.Add(side);
        Children.Add(_body);

        _model = YearInReview.Build([], _kind, DateTimeOffset.Now);
        _building = true;
        _yearChip.IsChecked = true;
        _building = false;
        _ = ReloadAsync(_kind);
    }

    /// <summary>The model the preview shows now.</summary>
    internal YearInReviewModel Model => _model;

    /// <summary>What the four switches say, as the card reads them.</summary>
    internal YearCardOptions Options => new(_games.IsChecked == true, _milestones.IsChecked == true, _busiest.IsChecked == true, _totals.IsChecked == true);

    internal YearPeriodKind Kind => _kind;

    /// <summary>The last status line (saved path, no folder chosen, failed).</summary>
    internal string Status => _status.Text ?? "";

    internal bool CanSave => _saveButton.IsEnabled;

    internal bool EmptyShown => _empty.IsVisible;

    /// <summary>Test seam: the switches by name (Games, Milestones, Busiest, Totals).</summary>
    internal void SetSwitch(string which, bool on)
    {
        var box = which switch { "Games" => _games, "Milestones" => _milestones, "Busiest" => _busiest, _ => _totals };
        box.IsChecked = on;
    }

    /// <summary>Test seam: the period chip's own choice.</summary>
    internal void ChoosePeriod(YearPeriodKind kind)
    {
        (kind == YearPeriodKind.Year ? _yearChip : _monthChip).IsChecked = true;
    }

    /// <summary>Test seam: the same step the Save picture button takes.</summary>
    internal Task SaveAsync() => SaveCoreAsync();

    // The label is the On/Off content, which sits beside the knob; Content would put it in a header above the switch.
    private static ToggleSwitch Switch(string name, string text) => new() { Name = name, IsChecked = true, OnContent = text, OffContent = text };

    private void OnChip(ToggleButton chip, YearPeriodKind kind)
    {
        if (_building)
        {
            return;
        }

        if (chip.IsChecked != true)
        {
            // A chip is a choice, not a switch: pressing the lit one keeps it lit.
            if (_kind == kind)
            {
                _building = true;
                chip.IsChecked = true;
                _building = false;
            }

            return;
        }

        _kind = kind;
        _building = true;
        (kind == YearPeriodKind.Year ? _monthChip : _yearChip).IsChecked = false;
        _building = false;
        _ = ReloadAsync(kind);
    }

    /// <summary>Loads the period off the UI thread; an answer that arrives after a newer request (or a failed load) is dropped.</summary>
    private async Task ReloadAsync(YearPeriodKind kind)
    {
        var id = ++_loadId;
        try
        {
            var task = _load(kind);
            if (!task.IsCompleted)
            {
                SetReading();
            }

            var model = await task;
            if (id != _loadId)
            {
                return;
            }

            _model = model;
            _reading.IsVisible = false;
            Redraw();
        }
        catch (Exception ex)
        {
            if (id == _loadId)
            {
                SetReading();
                _reading.Text = "Your saves could not be read, so there is no card yet.";
                AppDiagnostics.Log.Error("year in review load failed", ex);
            }
        }
    }

    private void SetReading()
    {
        _reading.Text = "Reading your saves...";
        _reading.IsVisible = true;
        _empty.IsVisible = false;
        _options.IsVisible = false;
        _switchHint.IsVisible = false;
        _previewFrame.IsVisible = false;
        _saveButton.IsEnabled = false;
    }

    private void Redraw()
    {
        _yearChip.Content = _model.End.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var empty = _model.IsEmpty;
        _empty.IsVisible = empty;
        _options.IsVisible = !empty;
        _previewFrame.IsVisible = !empty; // the empty card would repeat the sentence the side panel already says
        _switchHint.IsVisible = !empty;
        _body.ColumnSpacing = empty ? 0 : 32;
        _saveButton.IsEnabled = !empty;
        _preview.Source = Preview(YearCardRenderer.Render(_model, Options));
    }

    private static Bitmap Preview(byte[] png)
    {
        using var stream = new MemoryStream(png);
        return Bitmap.DecodeToWidth(stream, (int)PreviewWidth * 2, BitmapInterpolationMode.MediumQuality);
    }

    private async Task SaveCoreAsync()
    {
        if (_model.IsEmpty)
        {
            return;
        }

        try
        {
            var png = YearCardRenderer.Render(_model, Options);
            Say(await _save(png, YearInReview.FileName(_kind, DateTimeOffset.Now)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            AppDiagnostics.Log.Error("the year in review picture could not be saved", ex);
            Say($"The picture could not be saved ({ex.Message}).");
        }
    }

    private void Say(string text)
    {
        _status.Text = text;
        _status.IsVisible = text.Length > 0;
    }
}
