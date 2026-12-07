using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One party slot on the journey card. <see cref="Species"/> (national number, 0 unknown) lets the Home hero draw its sprite.</summary>
public sealed record JourneyCardMon(string Name, int Level, bool Shiny, int Species = 0);

/// <summary>One milestone chip on the journey card: <see cref="Text"/> is "Hall of Fame" or "Hall of Fame - 1 Oct 2026".</summary>
public sealed record JourneyCardMilestone(string Text, bool Unlocked);

/// <summary>Task V15-3: everything a journey card says about one game, as plain text, so the window code only draws it and a
/// test or the verb can check it without a picture. Built from the journal's totals, the milestones and the newest save.</summary>
public sealed record JourneyCardModel(
    string Title,
    string Subtitle,
    IReadOnlyList<(string Label, string Value)> Stats,
    IReadOnlyList<JourneyCardMon> Party,
    IReadOnlyList<JourneyCardMilestone> Milestones,
    string Footer,
    string FileName);

public static class JourneyCard
{
    public const int MaxParty = 6;

    /// <summary>Builds the card text. <paramref name="party"/> is the newest save's party (empty when there is no save yet).</summary>
    public static JourneyCardModel From(
        string title, string systemLabel, JournalGameTotals? totals, string? trainer, IReadOnlyList<JourneyCardMilestone> milestones,
        IReadOnlyList<JourneyCardMon> party, DateTimeOffset now)
    {
        var offset = now.Offset;
        var sub = new List<string> { systemLabel };
        if (totals is { IsHack: true })
        {
            sub.Add(totals.BaseTitle is { Length: > 0 } b ? "ROM hack of " + b : "ROM hack");
        }

        if (!string.IsNullOrWhiteSpace(trainer))
        {
            sub.Add("Trainer " + trainer);
        }

        var stats = new List<(string, string)>();
        var played = totals is null || (totals.Played == TimeSpan.Zero && !totals.HasSessionHistory) ? "Not played yet" : JournalPage.Duration(totals.Played);
        stats.Add(("Time played", played));
        stats.Add(("Sessions", totals is { HasSessionHistory: true } ? totals.Sessions.ToString(CultureInfo.InvariantCulture) : "-"));
        stats.Add(("Badges", totals?.Badges is { } n ? n.ToString(CultureInfo.InvariantCulture) : "-"));
        stats.Add(("First played", totals?.FirstPlayed is { } f ? Date(f, offset) : "-"));
        stats.Add(("Last played", totals?.LastPlayed is { } l ? Date(l, offset) : "-"));
        stats.Add(("Hall of Fame", totals?.HallOfFame is { } h ? Date(h, offset) : "not yet"));

        return new JourneyCardModel(
            title, string.Join(" · ", sub), stats, [.. party.Take(MaxParty)], milestones,
            "Made with Tallgrass · " + Date(now, offset), FileName(title, now));
    }

    /// <summary>The card for one library game, read from the journal, milestones and newest save. Reads only; nothing is written.</summary>
    public static (JourneyCardModel Model, byte[]? Picture) ForEntry(string libraryRoot, LibraryEntry entry, DateTimeOffset now, Action<string>? log = null)
    {
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        var key = new MilestoneStore(libraryRoot).KeyFor(romPath);
        var totals = JournalService.Load(libraryRoot, now, log).Games.FirstOrDefault(g => g.GameId == key);
        var milestones = MilestoneService.Refresh(libraryRoot, entry.System, romPath, log: log);
        var summary = SaveSummaryReader.ReadLibrarySave(entry.System, romPath);
        var model = From(entry.Title, entry.System.DisplayName(), totals, summary?.TrainerName, MilestoneChips(milestones, now.Offset),
            PartyFromGame(entry.System, romPath), now);
        return (model, Picture(entry, romPath, ContinueCard.PrinterOn(libraryRoot, log)));
    }

    /// <summary>One chip per catalogue milestone, in catalogue order, unlocked ones with their date.</summary>
    public static IReadOnlyList<JourneyCardMilestone> MilestoneChips(MilestoneState state, TimeSpan offset) =>
        [.. MilestoneView.Rows(state).Select(r => new JourneyCardMilestone(
            r.Date is { } d && d > DateTimeOffset.MinValue ? r.Title + " - " + Date(d, offset) : r.Title, r.Unlocked))];

    /// <summary>The newest save's party as name and level (empty for no save, 3DS, or a save PKHeX cannot read).</summary>
    public static IReadOnlyList<JourneyCardMon> PartyFromSave(SaveFile sav)
    {
        var strings = GameInfo.Strings;
        return [.. sav.PartyData.Where(p => p.Species != 0).Take(MaxParty).Select(p => new JourneyCardMon(
            p.Species < strings.specieslist.Length ? strings.specieslist[p.Species] : "#" + p.Species,
            p.CurrentLevel,
            p.IsShiny,
            p.Species))];
    }

    public static IReadOnlyList<JourneyCardMon> PartyFromGame(GameSystem system, string romPath)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return [];
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        try
        {
            if (File.Exists(savePath) && SaveUtil.TryGetSaveFile(File.ReadAllBytes(savePath), out var sav) && sav is not null)
            {
                return PartyFromSave(sav);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // a save that cannot be read leaves the party row empty; the card still draws
        }

        return [];
    }

    /// <summary>The picture for the card's left box: the resume frame the game wrote on quit (or the quick-state one); for a DS or 3DS
    /// game never played, its own banner icon. Null when the library has none (the card then draws a plain panel).</summary>
    public static byte[]? Picture(LibraryEntry entry, string romPath, bool printerOn = false) =>
        ResumeFrame(romPath, entry.System, printerOn) ?? IconPicture(entry, romPath);

    /// <summary>Just the resume frame (auto-save, else quick-save thumbnail); null when the game never wrote one. With the printer on, a
    /// Game Boy game's states are the gambatte ones (task V17-8 L3).</summary>
    public static byte[]? ResumeFrame(string romPath, GameSystem system, bool printerOn = false)
    {
        try
        {
            return ResumeFramePath(romPath, system, printerOn) is { } thumb ? File.ReadAllBytes(thumb) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>V200-4: where <see cref="ResumeFrame"/> reads from (auto-save thumbnail, else quick-save); null when neither exists.</summary>
    public static string? ResumeFramePath(string romPath, GameSystem system, bool printerOn = false)
    {
        try
        {
            var folder = LibrarySavePaths.StatesFolderFor(romPath, system, printerOn);
            var thumb = SaveStateManager.ThumbnailPath(folder, SaveStateManager.AutoSlot);
            if (!File.Exists(thumb))
            {
                thumb = SaveStateManager.ThumbnailPath(folder, SaveStateManager.QuickSlot);
            }

            return File.Exists(thumb) ? thumb : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A DS or 3DS game's own banner icon (small, square); null for every other system or an unreadable dump.</summary>
    public static byte[]? IconPicture(LibraryEntry entry, string romPath)
    {
        try
        {
            return entry.System switch
            {
                GameSystem.NintendoDS => NdsBanner.TryComposeCoverPng(romPath),
                GameSystem.Nintendo3DS => ThreeDsCover.TryComposePng(romPath),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Task LF2-3: a DS or 3DS game's icon at its native size (32x32 or 48x48), no upscale and no border, as PNG bytes, for the
    /// app's system art card to scale by a whole number; null for every other system or an unreadable dump.</summary>
    public static byte[]? NativeIcon(LibraryEntry entry, string romPath)
    {
        try
        {
            return entry.System switch
            {
                GameSystem.NintendoDS => NdsBanner.TryIconPng(romPath),
                GameSystem.Nintendo3DS => ThreeDsCover.TryIconPng(romPath),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Task LF2-3: a real picture of the game big enough to fill a hero or a backdrop: the player's own cover, else the resume
    /// frame, else the captured title picture. Never the banner icon (stretched, it is a blurry block); null when there is none.</summary>
    public static byte[]? Capture(string libraryRoot, LibraryEntry entry, bool printerOn = false)
    {
        try
        {
            if (CustomCover.Exists(libraryRoot, entry))
            {
                return File.ReadAllBytes(CustomCover.PathFor(libraryRoot, entry));
            }

            if (LivingCover.Showing(libraryRoot, entry) is { } living)
            {
                return File.ReadAllBytes(living);
            }

            if (ResumeFrame(Path.Combine(libraryRoot, entry.LibraryFileName), entry.System, printerOn) is { } frame)
            {
                return frame;
            }

            var title = TitlePictureCache.PathFor(libraryRoot, entry);
            return File.Exists(title) ? File.ReadAllBytes(title) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>"Journey - Pokemon Crystal - 2026-10-01.png": no characters Windows refuses in a file name.</summary>
    public static string FileName(string title, DateTimeOffset now)
    {
        var clean = new string([.. title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)]);
        clean = string.Join(' ', clean.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return $"Journey - {(clean.Length == 0 ? "game" : clean)} - {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.png";
    }

    /// <summary>The default folder offered when the user is asked where to save cards: Pictures\Tallgrass.</summary>
    public static string DefaultFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrEmpty(pictures))
        {
            pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        }

        return Path.Combine(pictures, "Tallgrass");
    }

    private static string Date(DateTimeOffset t, TimeSpan offset) => t.ToOffset(offset).ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>A rectangle on the card canvas, in pixels.</summary>
public readonly record struct CardRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool Overlaps(CardRect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
}

/// <summary>Task V15-3: where everything sits on the 1200 x 690 card. Fixed boxes (not measured text) so the card looks the same
/// on every PC and a test can check that nothing overlaps or leaves the canvas.</summary>
public static class JourneyCardLayout
{
    public const double Width = 1200;
    public const double Height = 690;
    public const double Margin = 40;
    public const double Gap = 12;

    public static CardRect Title => new(Margin, 28, Width - 2 * Margin, 52);

    public static CardRect Subtitle => new(Margin, 84, Width - 2 * Margin, 28);

    public static CardRect Picture => new(Margin, 128, 480, 320);

    public const int StatRows = 6;

    public static CardRect Stat(int index) => new(Margin + 480 + 40, 128 + index * (320.0 / StatRows), Width - Margin - (Margin + 480 + 40), 320.0 / StatRows - 4);

    public static CardRect PartyLabel => new(Margin, 456, 400, 22);

    private static double CellWidth => (Width - 2 * Margin - (JourneyCard.MaxParty - 1) * Gap) / JourneyCard.MaxParty;

    public static CardRect PartyCell(int index) => new(Margin + index * (CellWidth + Gap), 482, CellWidth, 70);

    public static CardRect MilestoneLabel => new(Margin, 566, 400, 22);

    public static CardRect MilestoneChip(int index) => new(Margin + index * (CellWidth + Gap), 592, CellWidth, 50);

    public static CardRect Footer => new(Margin, 652, Width - 2 * Margin, 24);

    /// <summary>Every box on the card, for the overlap and bounds checks.</summary>
    public static IEnumerable<CardRect> All()
    {
        yield return Title;
        yield return Subtitle;
        yield return Picture;
        for (var i = 0; i < StatRows; i++)
        {
            yield return Stat(i);
        }

        yield return PartyLabel;
        yield return MilestoneLabel;
        for (var i = 0; i < JourneyCard.MaxParty; i++)
        {
            yield return PartyCell(i);
            yield return MilestoneChip(i);
        }

        yield return Footer;
    }
}
