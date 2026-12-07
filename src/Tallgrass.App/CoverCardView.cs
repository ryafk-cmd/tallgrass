using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>One library cover tile (task V115-7; boards Main and HubGame): a picture box on top and a footer below it with the short name
/// (two lines at most) and a row with the console chip and the "saved ..." line. The picture is never cropped: it sits uniformly in the box
/// over a darkened, blurred copy of itself; a DS or 3DS resume picture holds both screens stacked, so only the top screen is shown. Picture
/// order (V200-10): the player's own art, else the designed Tallgrass cover (<see cref="Theme.DesignedCover"/>) holding the usable title
/// capture or resume frame, else the designed cover with its motif. The size comes from <see cref="CoverTilePanel"/>
/// (it sets <see cref="PictureHeight"/> and measures the tile at the column width). <see cref="Reload"/> is what a PictureReady event calls.</summary>
internal sealed class CoverCardView : Button
{
    private readonly string _libraryRoot;
    private readonly Grid _art = new();
    private readonly bool _pinned;
    private readonly string? _readiness;
    private TextBlock? _name;

    public CoverCardView(string libraryRoot, LibraryCard card, int index, bool pinned = false, string? readiness = null)
    {
        _libraryRoot = libraryRoot;
        Card = card;
        Name = "LibraryCard" + index;
        Margin = new Thickness(0);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Classes.Add("cover");
        AutomationProperties.SetName(this, card.Entry.Title);
        _pinned = pinned;
        _readiness = readiness;
        IsPinned = pinned;
        ReadyText = readiness;
        NameText = card.ShortName;
        ConsoleText = card.ConsoleLabel;
        SavedText = card.SavedLine;
        Picture = CoverPicture.Loading;
        _art.ClipToBounds = true;
        EffectiveViewportChanged += OnEffectiveViewportChanged;
    }

    private Func<LibraryEntry, string?>? _readinessOf;
    private Func<LibraryEntry, ContextMenu?>? _menuOf;

    /// <summary>V200-4: the Ready badge (file checks per game) and the right-click menu are asked for only when the face is built, so a
    /// card that never comes near the screen costs neither.</summary>
    internal void AskWhenShown(Func<LibraryEntry, string?>? readinessOf, Func<LibraryEntry, ContextMenu?>? menuOf)
    {
        _readinessOf = readinessOf;
        _menuOf = menuOf;
    }

    /// <summary>V200-4: builds the card's face (picture box, name, chips, saved line) the first time it is needed: when the virtualising
    /// <see cref="CoverTilePanel"/> brings the card near the screen, or when the card is attached anywhere else. A grid of 300 games builds
    /// only the faces of the rows on and near the screen.</summary>
    internal void EnsureContent()
    {
        if (_name is not null)
        {
            return;
        }

        var card = Card;
        var pinned = _pinned;
        var readiness = _readiness;
        if (_readinessOf is not null)
        {
            readiness = _readinessOf(card.Entry);
            ReadyText = readiness;
        }

        if (_menuOf is not null)
        {
            ContextMenu = _menuOf(card.Entry);
        }
        // V200-10 (look rule 2): the name and ONE metadata line sit under the cover on the ground; nothing is printed on the art.
        // The line reads "GBA · Hack · Ready" then the saved time (trimmed first); a pinned game leads it with a star.
        _name = Ui.Text(card.ShortName, "covername");
        var lead = new List<string> { card.ConsoleLabel };
        if (card.VariantLabel.Length > 0)
        {
            lead.Add(card.VariantLabel); // V115-8: tells twin dumps and hacks apart
        }

        if (readiness is not null)
        {
            lead.Add(readiness); // V119-2: "Ready" or the one plain reason the game cannot start
        }

        // V200-19 LF4 G3: each part of the line shows whole or not at all, decided on every arrange (a one-time check on SizeChanged left
        // HeartGold's "not played y..." cut on the Pinned shelf); the saved time steps aside first.
        var meta = new FitRowPanel { Name = "CoverMeta", HorizontalAlignment = HorizontalAlignment.Left };
        if (pinned)
        {
            // V119-2: the pin mark (display only; pin or unpin from the Game page or the right-click menu), now in the line, off the art.
            var mark = Ui.Icon("Star", 12, fill: true);
            mark.Bind(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, mark.GetResourceObservable("TgAccentBrush"));
            var star = new Border { Child = mark, Name = "PinStar", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
            AutomationProperties.SetName(star, "Pinned");
            meta.Children.Add(star);
        }

        var kind = Ui.Text(string.Join(" · ", lead), "coversaved");
        kind.Name = card.VariantLabel.Length > 0 ? "VariantChip" : "CoverKind";
        kind.TextTrimming = TextTrimming.None;
        meta.Children.Add(kind);
        // V200-19 LF5 H3b: the saved time joins the line with the same " · " as its other parts ("GB · not played yet", as "DS · Ready");
        // it was an 8 px gap with no dot. The dot is in the saved part, so it steps aside with it.
        var saved = Ui.Text(card.SavedLine.Length > 0 ? " · " + card.SavedLine : "", "coversaved");
        saved.Name = "CoverSaved";
        saved.TextTrimming = TextTrimming.None;
        meta.Children.Add(saved);
        // V200-19 LF D8: the saved time shows whole or not at all ("DS · Ready saved …" was cut under a 160 px cover); the tip keeps it.
        ToolTip.SetTip(meta, card.SavedLine.Length > 0 ? card.SavedLine : null);

        var text = new StackPanel { Spacing = 0 };
        text.Children.Add(_name);
        text.Children.Add(meta);
        var footer = new Border { Child = text };
        footer.Classes.Add("coverfooter");

        var column = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto") };
        // the cover itself: rounded and clipped (the art inside is whole, never cropped: see Show), the hover/focus ring over its edge
        var box = new Border { Child = _art, Name = "CoverBox" };
        box.Classes.Add("coverbox");
        CoverBox = box;
        var ring = new Border { IsHitTestVisible = false };
        ring.Classes.Add("coverring");
        var artHost = new Grid();
        artHost.Children.Add(box);
        artHost.Children.Add(ring);
        column.Children.Add(artHost);
        Grid.SetRow(footer, 1);
        column.Children.Add(footer);
        var clip = new Border { Child = column };
        clip.Classes.Add("coverface");
        Content = clip;
        // V200-4: the picture is found and decoded off the UI thread, and only once the card is near the visible part of the grid
        // (a card off screen holds the plain surface tile and no bitmap); Reload loads it now wherever the card is.
        if (_art.Children.Count == 0)
        {
            AddPlaceholder();
        }
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public LibraryCard Card { get; private set; }

    /// <summary>V200-18: the rounded cover box (null until the card's content is built); the tile-to-hero move starts from it.</summary>
    internal Control? CoverBox { get; private set; }

    /// <summary>V200-4: the accent sampled from the cover arrived (off the UI thread, after the cards were built): the card takes it
    /// (V200-10: the designed cover takes its colour from the game's type, so only the card record changes).</summary>
    internal void UseAccent(string hex)
    {
        if (hex != Card.Accent)
        {
            Card = Card with { Accent = hex };
        }
    }

    /// <summary>V200-4: the panel took this card off the screen: it lets go of its picture (kept in <see cref="CoverBitmaps"/>) and loads it
    /// again when it comes back.</summary>
    internal void Unrealised()
    {
        if (_requested)
        {
            _requested = false;
            _loadVersion++;
            AddPlaceholder();
        }
    }

    /// <summary>What the card shows in the picture box: the title capture, the resume thumbnail, the banner icon, or the accent art tile.</summary>
    public CoverPicture Picture { get; private set; }

    public string NameText { get; }

    public string ConsoleText { get; }

    public string SavedText { get; }

    /// <summary>V119-2: the Ready badge text on this card, or null when the badge is off.</summary>
    public string? ReadyText { get; private set; }

    public bool IsPinned { get; private set; }

    /// <summary>Height of the picture box; the tile panel sets it from the column width.</summary>
    public double PictureHeight
    {
        set => _art.Height = value;
    }

    /// <summary>V146-9: the name box's height after the last measure, without margin (the tile panel reads it per row).</summary>
    internal double NameHeight => _name is null ? 0 : _name.DesiredSize.Height - _name.Margin.Top - _name.Margin.Bottom;

    /// <summary>V146-9: the least height of the name box; the tile panel sets it to the row's tallest name so the chips line up in a row
    /// without a two-line hole in rows where no name wraps.</summary>
    internal double NameReserve
    {
        set
        {
            if (_name is not null)
            {
                _name.MinHeight = value;
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        EnsureContent();
        base.OnAttachedToVisualTree(e);
    }

    /// <summary>V200-4: cover loads started and not yet shown, over every card (the start-up check and the tests wait on it).</summary>
    internal static int PendingLoads => Volatile.Read(ref _pendingLoads);

    private static int _pendingLoads;
    private int _loadVersion;
    private bool _requested;

    /// <summary>The running load, for tests.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>Picks the picture again (the title capture may have just been written): found and decoded off the UI thread, then shown.
    /// The old picture stays until the new one is ready.</summary>
    public void Reload()
    {
        _requested = true;
        Loading = LoadAsync(++_loadVersion);
    }

    private async Task LoadAsync(int version)
    {
        Interlocked.Increment(ref _pendingLoads);
        try
        {
            var root = _libraryRoot;
            var entry = Card.Entry;
            var art = await Task.Run(() => CoverBitmaps.Resolve(root, entry));
            if (version == _loadVersion)
            {
                Show(art);
            }
        }
        finally
        {
            Interlocked.Decrement(ref _pendingLoads);
        }
    }

    /// <summary>V200-4: a card loads its picture when it comes within one screen of the visible part of the grid, and lets go of it when it
    /// is more than four screens away (the picture stays in <see cref="CoverBitmaps"/>, so coming back costs no decode).</summary>
    private void OnEffectiveViewportChanged(object? sender, Avalonia.Layout.EffectiveViewportChangedEventArgs e)
    {
        var view = e.EffectiveViewport;
        if (view.Width <= 0 || view.Height <= 0 || Bounds.Width <= 0)
        {
            return;
        }

        var self = new Rect(Bounds.Size);
        if (!_requested && view.Inflate(new Thickness(0, view.Height)).Intersects(self))
        {
            Reload();
        }
        else if (_requested && !view.Inflate(new Thickness(0, view.Height * 4)).Intersects(self))
        {
            _requested = false;
            _loadVersion++;
            AddPlaceholder();
        }
    }

    /// <summary>The plain surface tile (no initial, no wash) a card shows until its picture is decoded.</summary>
    private void AddPlaceholder()
    {
        ReleasePictures();
        _art.Children.Clear();
        var baseTile = new Border();
        baseTile.Classes.Add("coverart");
        _art.Children.Add(baseTile);
        Picture = CoverPicture.Loading;
    }

    private void Show(CoverArt art)
    {
        ReleasePictures();
        _art.Children.Clear();
        if (art.Kind == CoverPicture.Custom && art.Picture is { } own)
        {
            // V200-10: the player's own art, whole, on a blurred copy of itself; nothing is printed over it.
            AddPicture(own, art.Backdrop, art.VisibleHeight);
            Picture = CoverPicture.Custom;
            return;
        }

        // V200-10: everything else is the designed Tallgrass cover, with the capture (title or resume frame) in its window when there
        // is a usable one. No letter tiles and no blown-up 32 px icons.
        var capture = art.Kind is CoverPicture.Title or CoverPicture.Resume ? art.Picture : null;
        _art.Children.Add(new DesignedCover(Card.Entry, Card.ConsoleLabel, capture, capture is null ? null : art.Backdrop, art.VisibleHeight));
        Picture = capture is null ? CoverPicture.Designed : art.Kind;
    }

    /// <summary>V17-8b L6: lets go of the card's pictures. V200-4: the bitmaps belong to <see cref="CoverBitmaps"/> (shared, cached), so
    /// the card only drops its references; it never disposes one another card may be drawing.</summary>
    public void ReleasePictures()
    {
        foreach (var border in _art.Children.OfType<Border>())
        {
            border.Background = null;
        }

        foreach (var image in _art.Children.OfType<Image>())
        {
            image.Source = null;
        }
    }

    /// <summary>The picture, whole, over a darkened 16-pixel-wide smoothed copy of itself that fills the box; <paramref name="visibleHeight"/> is
    /// the share of the picture's height to show (0.5 = the top half).</summary>
    private void AddPicture(Bitmap bitmap, Bitmap? small, double visibleHeight)
    {
        var backdrop = new Border
        {
            Background = small is null
                ? HubLook.PictureFallbackBrush
                : new ImageBrush(small) { Stretch = Stretch.UniformToFill, SourceRect = new RelativeRect(0, 0, 1, visibleHeight, RelativeUnit.Relative) },
        };

        var dim = new Border { Background = HubLook.PictureDimBrush };
        var front = new Border
        {
            Background = new ImageBrush(bitmap)
            {
                Stretch = Stretch.Uniform,
                SourceRect = new RelativeRect(0, 0, 1, visibleHeight, RelativeUnit.Relative),
            },
        };
        _art.Children.Add(backdrop);
        _art.Children.Add(dim);
        _art.Children.Add(front);
    }

}

/// <summary>Where a library cover card's picture came from (Loading: not decoded yet, the plain surface tile shows).</summary>
internal enum CoverPicture
{
    /// <summary>V200-10: the player's own art, shown whole.</summary>
    Custom,

    /// <summary>The designed cover with the title capture (or living cover) in its window.</summary>
    Title,

    /// <summary>The designed cover with the resume frame in its window.</summary>
    Resume,

    /// <summary>V200-10: the designed cover with its drawn motif (no usable capture).</summary>
    Designed,
    Loading,
}
