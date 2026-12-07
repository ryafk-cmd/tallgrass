using System.Diagnostics;
using System.Globalization;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

/// <summary>Options for <see cref="LinkPlaySession"/> (the Player's --link-play verb).</summary>
internal sealed record LinkPlayOptions(
    string RomA,
    string RomB,
    IReadOnlyList<string> CoreDirs,
    string OutDir,
    int Scale,
    double? Seconds,
    string? ScriptA,
    string? ScriptB,
    bool Unpaced,
    bool Couch = false);

/// <summary>Task V16-2: two of the player's games joined by Tallgrass's link cable, in one window side by side (route
/// from <see cref="LinkRoute"/>, V16-1's pick). Game Boy / Color: one SameBoy core runs both Game Boys on its own cable.
/// Game Boy Advance: two gpSP cores (separately named DLL copies, so they share nothing) run in lockstep, LinkPair
/// carrying their packets. Each game's save loads from and flushes to its own library .sav through BatterySaveManager
/// (AtomicFile writes), every second while it changes and at the end; no save state is read or written (a state taken
/// mid-link would resume into a dead cable). Input: the keyboard plays the game Tab picks (left first); pad 1 plays the
/// left game, pad 2 the right. Closing the window ends the link. Checks drive each side with a script (see LinkScript).</summary>
internal sealed unsafe class LinkPlaySession : IDisposable
{
    private readonly LinkPlayOptions options;
    private readonly List<string> report = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Side[] sides = new Side[2];
    private LinkPlan plan = null!;
    private LibretroCore? dualCore;       // Game Boy: one core, both games
    private LinkPair? pair;               // GBA: two cores and the cable between them
    private nint window;
    private nint renderer;
    private bool quit;
    private int keyboardSide;
    private bool couchRefusalReported;
    private string? couchRefusedReason;
    private CouchPlan? couchPlan;
    private int? couchClaimant;
    private bool couchClaimWaiting;
    private bool titleClaimWaiting;
    private int titlePads = -1;
    private string titleMissing = "";
    // Task V116-3: what the couch overlay draws this frame: a P1/P2 badge per half of the window, and a banner when couch mode waits.
    private List<CouchBadge> seatBadges = [];
    private string? seatBanner;
    private readonly CouchPadSlots couchSlots = new();
    private HashSet<int> couchMissing = [];
    private long frames;
    private double fps;
    private int? failedSide;
    private readonly LinkSaveWrites saveWrites = new();
    private readonly Dictionary<string, HashSet<int>> barriers = [];

    private LinkPlaySession(LinkPlayOptions options) => this.options = options;

    /// <summary>Why the last run failed (for --show-errors), or its final line.</summary>
    public static string LastResult { get; private set; } = "";

    public static int Run(LinkPlayOptions options)
    {
        using var session = new LinkPlaySession(options);
        return session.Run();
    }

    /// <summary>Frees the cores (also done at the end of Run; LibretroCore.Dispose is safe twice).</summary>
    public void Dispose()
    {
        foreach (var side in sides.Where(s => s?.Core is not null && s.Core != dualCore))
        {
            side.Core.Dispose();
        }

        dualCore?.Dispose();
    }

    private sealed class Side(int index, string rom, RomInfo info)
    {
        public int Index { get; } = index;

        public string Tag => Index == 0 ? "A" : "B";

        public string Rom { get; } = rom;

        public RomInfo Info { get; } = info;

        public LiveMap? Map { get; } = LiveMap.For(info);

        public LibretroCore Core { get; set; } = null!;

        public BatterySaveManager? Save { get; set; }

        public LinkScript? Script { get; set; }

        public nint Texture { get; set; }

        public (uint W, uint H, int Format) TextureShape { get; set; }

        public IDisposable? Claim { get; set; }
    }

    /// <summary>One game's save RAM inside the shared SameBoy core (its own memory id).</summary>
    private sealed class SaveRamById(LibretroCore core, uint id) : ISaveRamCore
    {
        public byte[] GetSaveRam() => core.GetMemory(id);

        public void SetSaveRam(byte[] data) => core.SetMemory(id, data);
    }

    /// <summary>A gpSP core as one end of the cable (also the Wi-Fi cable's end, WireLinkPlaySession).</summary>
    internal sealed class CoreEnd(LibretroCore core) : ILinkCore
    {
        public Action<int, byte[], ushort>? Send { get => core.NetSend; set => core.NetSend = value; }

        public Action? Poll { get => core.NetPoll; set => core.NetPoll = value; }

        public void StartSession(ushort clientId) => core.NetStartSession(clientId);

        public bool ClientConnected(ushort clientId) => core.NetClientConnected(clientId);

        public void Deliver(byte[] data, ushort fromClient) => core.NetDeliver(data, fromClient);

        public void RunFrame() => core.Run();

        public void StopSession() => core.NetStopSession();
    }

    private int Run()
    {
        Directory.CreateDirectory(options.OutDir);
        report.Add($"Tallgrass link session (task V16-2) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        try
        {
            return RunChecked();
        }
        finally
        {
            foreach (var side in sides.Where(s => s is not null))
            {
                side.Claim?.Dispose();
            }

            File.WriteAllLines(Path.Combine(options.OutDir, "link-report.txt"), report);
        }
    }

    private int Finish(string result, int code)
    {
        LastResult = result;
        report.Add("RESULT: " + result);
        return code;
    }

    private int RunChecked()
    {
        foreach (var (rom, i) in new[] { (options.RomA, 0), (options.RomB, 1) })
        {
            if (!File.Exists(rom))
            {
                return Finish($"FAILED: game not found: {rom}", 2);
            }

            sides[i] = new Side(i, rom, RomInfo.Identify(rom));
            report.Add($"game {sides[i].Tag}: {Path.GetFileName(rom)} ({sides[i].Info.System}; live map {sides[i].Map?.Id ?? "none"})");
        }

        plan = LinkRoute.For(sides[0].Info.System, sides[1].Info.System);
        if (plan.Refusal is { } refusal)
        {
            return Finish("FAILED: " + refusal, 2);
        }

        if (plan.Kind == LinkKind.DsLocalWireless)
        {
            return Finish("FAILED: two DS games link as two game windows (--link-session starts them), not in one --link-play window", 2);
        }

        if (string.Equals(Path.GetFullPath(options.RomA), Path.GetFullPath(options.RomB), StringComparison.OrdinalIgnoreCase))
        {
            return Finish("FAILED: pick two different games (one save can't be on both ends of the cable)", 2);
        }

        if (LinkRoom.SharesSave(options.RomA, options.RomB))
        {
            return Finish("FAILED: the two games share one save file (one save can't be on both ends of the cable)", 2);
        }

        foreach (var side in sides)
        {
            side.Claim = PlayerInstance.TryClaim(side.Rom);
            if (side.Claim is null)
            {
                return Finish($"FAILED: {Path.GetFileNameWithoutExtension(side.Rom)} is already open in a game window", 2);
            }
        }

        var corePath = options.CoreDirs.Select(d => Path.Combine(d, plan.CoreFileName!)).FirstOrDefault(File.Exists);
        if (corePath is null)
        {
            return Finish($"FAILED: the {plan.CoreFileName} core the link needs was not found next to Tallgrass (in a dev checkout run tools\\win\\get-cores.ps1)", 2);
        }

        report.Add($"route: {plan.Kind} ({plan.CoreFileName})");
        if (!Sdl3.SDL_Init(Sdl3.InitVideo | Sdl3.InitGamepad))
        {
            return Finish("FAILED: SDL_Init: " + Sdl3.GetError(), 1);
        }

        try
        {
            return plan.Kind == LinkKind.GameBoyDual ? RunGameBoy(corePath) : RunGba(corePath);
        }
        finally
        {
            pair?.Stop();
            foreach (var side in sides)
            {
                if (side.Texture != 0)
                {
                    Sdl3.SDL_DestroyTexture(side.Texture);
                }

                if (dualCore is null)
                {
                    side.Core?.Dispose();
                }
            }

            dualCore?.Dispose();
            if (plan.Kind == LinkKind.GbaNetpacket)
            {
                // The unpacked game copy has no use after the session (V16-6 L1); the cached core DLLs stay.
                foreach (var tag in new[] { "A", "B" })
                {
                    try
                    {
                        File.Delete(Path.Combine(LinkScratch.Folder(), "gba", tag, "game.gba"));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // a locked copy is cleared at the next session's start
                    }
                }
            }

            if (renderer != 0)
            {
                Sdl3.SDL_DestroyRenderer(renderer);
            }

            if (window != 0)
            {
                Sdl3.SDL_DestroyWindow(window);
            }

            Sdl3.SDL_Quit();
        }
    }

    internal static string Scratch(string kind, string tag)
    {
        var dir = Path.Combine(LinkScratch.Folder(), kind, tag); // plain ASCII: gpSP takes the game path as an ANSI string (V16-6 L10)
        Directory.CreateDirectory(dir);
        return dir;
    }

    private int RunGameBoy(string corePath)
    {
        var core = dualCore = new LibretroCore();
        foreach (var (key, value) in LinkRoute.CoreOptions(LinkKind.GameBoyDual))
        {
            core.Variables[key] = value;
        }

        var scratch = Scratch("gb", "dual");
        foreach (var stale in Directory.EnumerateFiles(scratch))
        {
            File.Delete(stale); // only the library's own saves load (no leftovers from an earlier session)
        }

        core.Load(corePath, scratch);
        var games = new List<(string, byte[])>();
        foreach (var side in sides)
        {
            if (RomFile.Read(side.Rom) is not { } bytes)
            {
                return Finish($"FAILED: no Game Boy game in {side.Rom}", 2);
            }

            games.Add((Path.ChangeExtension(side.Rom, side.Info.System == GameSystem.GameBoyColor ? ".gbc" : ".gb"), bytes));
        }

        if (!core.LoadGameSpecial(LinkRoute.GameBoyLink2P, games))
        {
            return Finish("FAILED: SameBoy could not load the two games together", 1);
        }

        uint[] ids = [LinkRoute.GameBoy1SaveRam, LinkRoute.GameBoy2SaveRam];
        foreach (var side in sides)
        {
            side.Core = core;
            side.Save = new BatterySaveManager(new SaveRamById(core, ids[side.Index]), LibrarySavePaths.BatterySavePath(side.Rom));
        }

        // Gen 2's clock (.rtc) stays with the normal player: SameBoy's RTC block is not mGBA's format, so it is neither
        // loaded nor written here (the game keeps its own clock state in the save).
        report.Add("clock: Game Boy clock files are not used in a link session");
        return Loop();
    }

    private int RunGba(string corePath)
    {
        var ends = new ILinkCore[2];
        foreach (var side in sides)
        {
            // A separately named copy of the DLL loads as its own module, so the two cores share no globals (V16-1).
            var scratch = Scratch("gba", side.Tag);
            var copy = Path.Combine(scratch, $"gpsp-{side.Tag}_libretro.dll");
            if (!File.Exists(copy) || new FileInfo(copy).Length != new FileInfo(corePath).Length || File.GetLastWriteTimeUtc(copy) != File.GetLastWriteTimeUtc(corePath))
            {
                File.Copy(corePath, copy, overwrite: true);
                File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(corePath));
            }

            var core = side.Core = new LibretroCore();
            foreach (var (key, value) in LinkRoute.CoreOptions(LinkKind.GbaNetpacket))
            {
                core.Variables[key] = value;
            }

            core.Load(copy, scratch);
            if (RomFile.Read(side.Rom) is not { } bytes)
            {
                return Finish($"FAILED: no Game Boy Advance game in {side.Rom}", 2);
            }

            // gpSP reads the game from disk (need_fullpath), so a zipped game is unpacked into the scratch folder. No save
            // file may linger there from an earlier session: the library's .sav (or none) is the only save that loads.
            foreach (var stale in Directory.EnumerateFiles(scratch).Where(f => !f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                File.Delete(stale);
            }

            var romFile = Path.Combine(scratch, "game.gba");
            File.WriteAllBytes(romFile, bytes);
            if (!core.LoadGame(romFile, bytes))
            {
                return Finish($"FAILED: gpSP could not load {Path.GetFileName(side.Rom)}", 1);
            }

            if (!core.HasNetpacket)
            {
                return Finish("FAILED: this gpSP build has no link cable (netpacket interface)", 1);
            }

            side.Save = new BatterySaveManager(core, LibrarySavePaths.BatterySavePath(side.Rom));
            ends[side.Index] = new CoreEnd(core);
        }

        pair = new LinkPair(ends[0], ends[1]);
        pair.Start();
        report.Add("cable: game A hosts (client 0), game B joins (client 1)");
        return Loop();
    }

    private int Loop()
    {
        foreach (var side in sides)
        {
            report.Add($"save {side.Tag}: {(side.Save!.LoadIfPresent() ? "loaded" : "none yet")} ({Path.GetFileName(LibrarySavePaths.BatterySavePath(side.Rom))})");
        }

        foreach (var (path, side) in new[] { (options.ScriptA, sides[0]), (options.ScriptB, sides[1]) })
        {
            if (path is not null)
            {
                side.Script = new LinkScript(File.ReadAllText(path));
            }
        }

        var av = (dualCore ?? sides[0].Core).GetSystemAvInfo();
        fps = av.Timing.Fps;
        var (frameW, frameH) = dualCore is not null ? ((int)av.Geometry.BaseWidth, (int)av.Geometry.BaseHeight) : ((int)av.Geometry.BaseWidth * 2, (int)av.Geometry.BaseHeight);
        report.Add(string.Create(CultureInfo.InvariantCulture, $"core av: {frameW}x{frameH} fps={fps:F4} sample rate={av.Timing.SampleRate}"));
        var scale = options.Scale > 0 ? options.Scale : 3;
        if (options.Scale <= 0 && Sdl3.SDL_GetDisplayUsableBounds(Sdl3.SDL_GetPrimaryDisplay(), out var usable))
        {
            scale = StartWindow.Scale(scale, s => (frameW * s, frameH * s), usable.W, usable.H);
        }

        if (!Sdl3.SDL_CreateWindowAndRenderer(Title(), frameW * scale, frameH * scale, Sdl3.WindowResizable, out window, out renderer))
        {
            return Finish("FAILED: SDL_CreateWindowAndRenderer: " + Sdl3.GetError(), 1);
        }

        Sdl3.SDL_SetRenderVSync(renderer, 0);
        using var audio = AudioFallback.TryOpen(() => new SdlAudioOutput((int)Math.Round(av.Timing.SampleRate), fps, clock), new DiagnosticsLog(LogPaths.DefaultFolder, "player").Warn);
        if (audio is not null)
        {
            (dualCore ?? sides[0].Core).AudioSink = audio.Write; // GBA: the left game's sound
        }

        using var input = new PlayerInput(new ControllerProfileStore(LibraryPaths.RootFor(sides[0].Rom)), sides[0].Info.System);
        var pacer = options.Unpaced ? null : new FramePacer(fps);
        var nextSaveTick = clock.Elapsed + TimeSpan.FromSeconds(1);
        var scripted = sides.All(s => s.Script is not null);
        while (!quit)
        {
            var due = pacer?.FramesDueNow() ?? 1;
            for (var i = 0; i < due && !quit && failedSide is null; i++)
            {
                PumpEvents(input);
                Step(input, audio);
            }

            if (failedSide is not null)
            {
                break;
            }

            if (pacer is null ? frames % 4 == 0 : due > 0)
            {
                Render();
            }
            else if (pacer is not null)
            {
                Sdl3.SDL_DelayPrecise(1_000_000);
            }

            if (clock.Elapsed >= nextSaveTick)
            {
                nextSaveTick = clock.Elapsed + TimeSpan.FromSeconds(1);
                foreach (var side in sides.Where(s => s.Index != failedSide))
                {
                    TrySave(side, "while playing", s => s.Save!.Tick());
                }
            }

            if ((options.Seconds is { } seconds && clock.Elapsed.TotalSeconds >= seconds) || (scripted && sides.All(s => s.Script!.Done)))
            {
                quit = true;
            }
        }

        foreach (var side in sides)
        {
            report.Add($"final {side.Tag}: {Peek(side)}");
        }

        if (pair is not null)
        {
            var stats = pair.Stats;
            report.Add($"cable: {stats.Packets} packets ({stats.Bytes} bytes; A sent {stats.PacketsFromHost}, B sent {stats.PacketsFromGuest}), at most {stats.MaxLatencyFrames} frame late, last traffic at frame {stats.LastTrafficFrame}");
            pair.Stop();
        }

        foreach (var side in sides)
        {
            // A side whose core failed is not flushed: its last good save (flushed while it ran) stays on disk.
            // Each side's flush is its own try (V16-6 L3): one side's write error never skips the other side's save.
            var saved = false;
            if (side.Index != failedSide)
            {
                TrySave(side, "at the end", s => saved = s.Save!.FlushNow());
            }

            report.Add($"save {side.Tag}: {(side.Index == failedSide ? "not written (this side failed)" : saveWrites.HasFailed(side.Index) ? "write failed (see above)" : saved ? "written at the end" : "unchanged at the end")}");
        }

        report.Add(string.Create(CultureInfo.InvariantCulture, $"frames: {frames} in {clock.Elapsed.TotalSeconds:F1} s ({(options.Unpaced ? "unpaced check" : "paced")})"));
        if (failedSide is { } failed)
        {
            return Finish($"FAILED: game {sides[failed].Tag} stopped; the link ended", 3);
        }

        return saveWrites.FailedSides.Count > 0
            ? Finish($"FAILED: the save of game {string.Join(" and ", saveWrites.FailedSides.Select(i => sides[i].Tag))} could not be written; the backup taken before the session is in its save history", 4)
            : Finish("OK", 0);
    }

    /// <summary>Runs one side's save write on its own: an I/O failure is reported (once per side) and the session carries on, then ends
    /// with a non-zero exit so the page says so.</summary>
    private void TrySave(Side side, string when, Action<Side> write)
    {
        if (saveWrites.Try(side.Index, () => write(side)) is { } error)
        {
            report.Add($"save {side.Tag}: write failed {when}: {error}");
        }
    }

    private string Title() =>
        $"Tallgrass Link Room - {Path.GetFileNameWithoutExtension(sides[0].Rom)} + {Path.GetFileNameWithoutExtension(sides[1].Rom)} - " +
        (options.Couch ? CouchTitle() :$"keyboard plays the {(keyboardSide == 0 ? "left" : "right")} game (Tab switches)");

    private string CouchTitle() =>
        couchClaimWaiting ? "couch mode: Player 1, press a button on your controller or the keyboard"
        : couchPlan is { } p ? $"couch mode: {CouchAssignment.Describe(p, 0, titlePads, couchMissing)} (left), {CouchAssignment.Describe(p, 1, titlePads, couchMissing)} (right)"
        : couchRefusedReason is { } why ? $"couch mode off ({why}); keyboard plays the {(keyboardSide == 0 ? "left" : "right")} game (Tab switches)"
        : "couch mode: Player 1 left, Player 2 right";

    private void PumpEvents(PlayerInput input)
    {
        while (Sdl3.SDL_PollEvent(out var e))
        {
            if (e.Type is Sdl3.EventQuit or Sdl3.EventWindowCloseRequested)
            {
                quit = true;
                continue;
            }

            if (e.Type == Sdl3.EventKeyDown && e.KeyRepeat == 0 && e.KeyScancode == ScancodeTab)
            {
                keyboardSide = 1 - keyboardSide;
                Sdl3.SDL_SetWindowTitle(window, Title());
                continue;
            }

            input.Handle(e);
        }
    }

    private const int ScancodeTab = 43;

    /// <summary>Couch mode's assignment for this frame (task V113-5). The first workable plan is kept for the whole session, so a pad
    /// unplugged later leaves its seat empty ("controller missing" in the title) instead of ending the link. With one pad and the
    /// keyboard the plan waits for the first button press, which claims Player 1 (<see cref="CouchAssignment.Claim"/>).</summary>
    private CouchPlan? CouchPlanNow(HashSet<JoypadButton> keys, List<HashSet<JoypadButton>> pads)
    {
        couchClaimWaiting = false;
        if (!options.Couch)
        {
            return null;
        }

        if (couchPlan is not null)
        {
            return couchPlan;
        }

        if (CouchAssignment.NeedsClaim(pads.Count, true, couchClaimant) && CouchAssignment.Supports(plan.Kind))
        {
            couchClaimant = CouchAssignment.Claim(pads[0].Count > 0, keys.Count > 0);
            if (couchClaimant is null)
            {
                couchClaimWaiting = true;
                return null;
            }

            report.Add($"couch: Player 1 is the {(couchClaimant == 0 ? "controller" : "keyboard")}");
        }

        var made = CouchAssignment.Plan(plan.Kind, pads.Count, keyboardAvailable: true, couchClaimant);
        if (made.Ok)
        {
            couchPlan = made;
        }

        return made;
    }

    /// <summary>Task V116-3: the seat badges and the empty/waiting banner for this frame, from the same plan that hands out the buttons.</summary>
    private void UpdateSeatOverlay(PlayerInput input, CouchPlan? couch)
    {
        var slotNames = couchSlots.Slots.Select(id => id is { } known ? input.PadName(known) : null).ToList();
        seatBanner = null;
        if (couchClaimWaiting)
        {
            seatBadges = [];
            seatBanner = "Player 1: press a button on your controller or the keyboard";
        }
        else if (couch is { Ok: true })
        {
            seatBadges = CouchAssignment.Badges(couch, slotNames, couchMissing);
        }
        else if (couch is not null)
        {
            var view = CouchAssignment.Seats(plan.Kind, slotNames.OfType<string>().ToList());
            seatBadges = [.. view.Badges];
            seatBanner = view.EmptyTitle;
        }
    }

    private void Step(PlayerInput input, SdlAudioOutput? audio)
    {
        var (keys, pads) = input.SampleEach();
        if (options.Couch)
        {
            // Seats follow the device: an unplugged pad leaves its slot empty instead of sliding the other pad into it (v1.13 S2).
            (pads, couchMissing) = couchSlots.Arrange(input.PadIds(), pads);
        }

        var couch = CouchPlanNow(keys, pads);
        if (couch is { Ok: false } && !couchRefusalReported)
        {
            couchRefusalReported = true;
            couchRefusedReason = couch.Refusal;
            Sdl3.SDL_SetWindowTitle(window, Title());
            report.Add($"couch: {couch.Refusal} (the keyboard plays the game Tab picks instead)");
        }

        if (options.Couch)
        {
            UpdateSeatOverlay(input, couch);
        }

        var missingKey = string.Join(",", couchMissing.Order());
        if (options.Couch && (couchClaimWaiting, pads.Count, missingKey) != (titleClaimWaiting, titlePads, titleMissing))
        {
            (titleClaimWaiting, titlePads, titleMissing) = (couchClaimWaiting, pads.Count, missingKey);
            Sdl3.SDL_SetWindowTitle(window, Title());
        }

        foreach (var side in sides)
        {
            var held = new HashSet<JoypadButton>();
            if (side.Script is { } script)
            {
                foreach (var request in script.Step(held))
                {
                    Handle(side, request);
                }
            }
            else if (couchClaimWaiting)
            {
                // One controller and the keyboard: nobody has pressed yet, so no game gets a button (the press only claims a seat).
            }
            else if (couch is { Ok: true })
            {
                held.UnionWith(CouchAssignment.Held(couch.Seat(side.Index), keys, pads));
            }
            else
            {
                if (keyboardSide == side.Index)
                {
                    held.UnionWith(keys);
                }

                if (side.Index < pads.Count)
                {
                    held.UnionWith(pads[side.Index]);
                }
            }

            foreach (var button in Enum.GetValues<JoypadButton>())
            {
                if (dualCore is not null)
                {
                    dualCore.SetButton(side.Index, button, held.Contains(button));
                }
                else
                {
                    side.Core.SetButton(button, held.Contains(button));
                }
            }
        }

        try
        {
            if (pair is not null)
            {
                pair.StepFrame();
            }
            else
            {
                dualCore!.Run();
            }
        }
        catch (LinkSideFailedException ex)
        {
            failedSide = ex.Side;
            report.Add($"link: {ex.Message}");
            return;
        }

        audio?.OnVideoFrame(fps);
        frames++;
    }

    private void Handle(Side side, string request)
    {
        var parts = request.Split(':');
        switch (parts[0])
        {
            case "snap":
                Snap(side, parts[1]);
                report.Add($"{side.Tag} f{frames} snap {parts[1]}");
                break;
            case "peek":
                report.Add($"{side.Tag} f{frames} peek {parts[1]}: {Peek(side)}");
                break;
            case "sync":
                if (!barriers.TryGetValue(parts[1], out var at))
                {
                    barriers[parts[1]] = at = [];
                }

                if (at.Add(side.Index))
                {
                    report.Add($"{side.Tag} f{frames} at barrier {parts[1]}");
                }

                if (at.Count == 2)
                {
                    side.Script!.Release();
                }

                break;
        }
    }

    /// <summary>The live reader's view of a side (V14-1a): SameBoy's link has no memory map, so its work RAM is read out
    /// of the dual save state (BESS); a gpSP side reads through its own memory map.</summary>
    private string Peek(Side side)
    {
        if (side.Map is not { } map)
        {
            return "no live map for this game";
        }

        IReadOnlyGameMemory memory;
        if (dualCore is not null)
        {
            if (BessState.FlatWram(dualCore.Serialize(), side.Index) is not { } wram)
            {
                return "work RAM not found in the save state";
            }

            memory = new ByteArrayGameMemory(0xC000, wram);
        }
        else
        {
            memory = LibretroGameMemory.For(side.Core, side.Info.System);
        }

        var buffer = new byte[Math.Max(1, map.MapNumberSize)];
        var raw = map.MapNumber.Address is { } address && memory.TryRead(address, buffer) ? buffer[0] : -1;
        // Gen 1 (Red/Blue/Yellow): wYCoord and wXCoord sit 3 and 4 bytes after wCurMap.
        var where = new byte[5];
        var at = map.Generation == 1 && map.MapNumber.Address is { } mapAt && memory.TryRead(mapAt, where) ? $" at ({where[4]},{where[3]})" : "";
        // Gen 2 (V16-4c): wYCoord and wXCoord follow wMapNumber directly (pokecrystal wMapGroup, wMapNumber, wYCoord, wXCoord).
        if (map.Generation == 2 && map.MapNumber.Address is { } crystalAt && memory.TryRead(crystalAt, where))
        {
            at = $" at ({where[2]},{where[1]})";
        }
        var live = LiveGameReader.Read(memory, map);
        // Task V16-5: a Gen 3 link battle is told from the overworld by gMain.callback2 (LiveEncounterReader), so a check can wait for it.
        var battle = LiveEncounterReader.Read(memory, map) is { } encounter ? $" battle={(encounter.InBattle ? "yes" : "no")}" : "";
        return live is null
            ? $"map byte={raw}{at} (party unreadable yet)"
            : $"map={live.MapGroup}:{live.MapNumber} ({MapNames.For(live) ?? "unnamed"}){at} party={live.Party.Count} badges={live.BadgeCount}{battle}";
    }

    private void Snap(Side side, string name)
    {
        var core = dualCore ?? side.Core;
        if (core.LastFrameWidth == 0)
        {
            return;
        }

        var png = FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat);
        File.WriteAllBytes(Path.Combine(options.OutDir, $"{side.Tag}-{name}.png"), png);
    }

    private void Render()
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
        Sdl3.SDL_RenderClear(renderer);
        Sdl3.SDL_GetRenderOutputSize(renderer, out var ow, out var oh);
        if (dualCore is not null)
        {
            Draw(sides[0], dualCore, 0, 0, ow, oh);
        }
        else
        {
            Draw(sides[0], sides[0].Core, 0, 0, ow / 2, oh);
            Draw(sides[1], sides[1].Core, ow / 2, 0, ow - (ow / 2), oh);
        }

        DrawSeatOverlay(ow, oh);
        Sdl3.SDL_RenderPresent(renderer);
    }

    /// <summary>Task V116-3: "P1 <device>" at the top of each half and a banner along the bottom while couch mode waits for a controller.
    /// SDL's debug font is 8 px, drawn at scale 2 so it reads on a couch.</summary>
    private void DrawSeatOverlay(int ow, int oh)
    {
        if (!options.Couch || (seatBadges.Count == 0 && seatBanner is null))
        {
            return;
        }

        const float scale = 2f;
        Sdl3.SDL_SetRenderScale(renderer, scale, scale);
        var (w, h) = (ow / scale, oh / scale);
        for (var i = 0; i < seatBadges.Count && i < 2; i++)
        {
            var badge = seatBadges[i];
            var room = (int)(w / 2 - 12) / 8 - badge.Seat.Length - 3;
            var device = badge.Device.Length > room && room > 3 ? badge.Device[..(room - 3)] + "..." : badge.Device;
            var text = $" {badge.Seat}  {device} ";
            var rect = new Sdl3.FRect { X = i * (w / 2) + 4, Y = 4, W = text.Length * 8, H = 12 };
            Sdl3.SDL_SetRenderDrawColor(renderer, 16, 20, 28, 255);
            Sdl3.SDL_RenderFillRect(renderer, &rect);
            if (badge.Ready)
            {
                Sdl3.SDL_SetRenderDrawColor(renderer, 120, 220, 140, 255);
            }
            else
            {
                Sdl3.SDL_SetRenderDrawColor(renderer, 240, 170, 90, 255);
            }

            Sdl3.SDL_RenderDebugText(renderer, rect.X, rect.Y + 2, text);
        }

        if (seatBanner is { } banner)
        {
            var maxChars = (int)(w - 8) / 8;
            var line = banner.Length > maxChars ? banner[..maxChars] : banner;
            var strip = new Sdl3.FRect { X = (w - (line.Length * 8 + 8)) / 2, Y = h - 20, W = line.Length * 8 + 8, H = 16 };
            Sdl3.SDL_SetRenderDrawColor(renderer, 16, 20, 28, 255);
            Sdl3.SDL_RenderFillRect(renderer, &strip);
            Sdl3.SDL_SetRenderDrawColor(renderer, 255, 255, 255, 255);
            Sdl3.SDL_RenderDebugText(renderer, strip.X + 4, strip.Y + 4, line);
        }

        Sdl3.SDL_SetRenderScale(renderer, 1f, 1f);
    }

    /// <summary>Draws a core's last frame into the box (x, y, w, h), keeping its shape.</summary>
    private void Draw(Side owner, LibretroCore core, int x, int y, int w, int h)
    {
        var (fw, fh) = (core.LastFrameWidth, core.LastFrameHeight);
        if (fw == 0 || fh == 0)
        {
            return;
        }

        if (owner.Texture == 0 || owner.TextureShape != (fw, fh, core.PixelFormat))
        {
            if (owner.Texture != 0)
            {
                Sdl3.SDL_DestroyTexture(owner.Texture);
            }

            var format = core.PixelFormat switch
            {
                0 => Sdl3.PixelFormatXrgb1555,
                1 => Sdl3.PixelFormatXrgb8888,
                _ => Sdl3.PixelFormatRgb565,
            };
            owner.Texture = Sdl3.SDL_CreateTexture(renderer, format, Sdl3.TextureAccessStreaming, (int)fw, (int)fh);
            Sdl3.SDL_SetTextureScaleMode(owner.Texture, Sdl3.ScaleModeNearest);
            owner.TextureShape = (fw, fh, core.PixelFormat);
        }

        fixed (byte* pixels = core.LastFrameBytes())
        {
            Sdl3.SDL_UpdateTexture(owner.Texture, 0, pixels, (int)core.LastFramePitch);
        }

        var fit = Math.Min((float)w / fw, (float)h / fh);
        var dst = new Sdl3.FRect { W = fw * fit, H = fh * fit };
        dst.X = x + ((w - dst.W) / 2);
        dst.Y = y + ((h - dst.H) / 2);
        Sdl3.SDL_RenderTexture(renderer, owner.Texture, null, &dst);
    }
}

/// <summary>Task V16-2: a check script for one side of a link session. Comma- or newline-separated steps:
/// wait:N | press:BTN[+BTN]:N | snap:name | peek:name | sync:name (wait until the other side reaches the same name).
/// Buttons are JoypadButton names (A, B, Start, Select, Up, Down, Left, Right, L, R).</summary>
internal sealed class LinkScript(string text)
{
    private readonly List<string[]> steps = text.Split([',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(s => s.Split(':')).ToList();
    private int index;
    private int remaining = -1;
    private bool released;

    public bool Done => index >= steps.Count;

    /// <summary>The other side reached the current sync step: move on.</summary>
    public void Release() => released = true;

    /// <summary>One frame: fills <paramref name="held"/> and returns the snap/peek/sync requests due now.</summary>
    public List<string> Step(HashSet<JoypadButton> held)
    {
        var requests = new List<string>();
        while (!Done)
        {
            var s = steps[index];
            switch (s[0])
            {
                case "wait":
                case "press":
                    if (remaining < 0)
                    {
                        remaining = int.Parse(s[^1], CultureInfo.InvariantCulture);
                    }

                    if (remaining == 0)
                    {
                        remaining = -1;
                        index++;
                        continue;
                    }

                    remaining--;
                    if (s[0] == "press")
                    {
                        foreach (var name in s[1].Split('+'))
                        {
                            held.Add(Enum.Parse<JoypadButton>(name, ignoreCase: true));
                        }
                    }

                    return requests;
                case "sync":
                    if (released)
                    {
                        released = false;
                        index++;
                        continue;
                    }

                    requests.Add("sync:" + s[1]);
                    return requests;
                default:
                    index++;
                    requests.Add(s[0] + ":" + (s.Length > 1 ? s[1] : ""));
                    continue;
            }
        }

        return requests;
    }
}
