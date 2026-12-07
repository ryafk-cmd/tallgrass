using System.Diagnostics;
using System.Globalization;
using System.Net;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

/// <summary>Options for <see cref="WireLinkPlaySession"/> (the Player's --wire-host / --wire-join verbs). A host passes
/// <paramref name="Bind"/>; a joiner passes <paramref name="Host"/> and <paramref name="Port"/>.</summary>
internal sealed record WireLinkPlayOptions(
    string Rom,
    int Generation,
    string Code,
    IPAddress? Bind,
    IPAddress? Host,
    int Port,
    IReadOnlyList<string> CoreDirs,
    string OutDir,
    double? Seconds = null,
    string? Script = null)
{
    public bool IsHost => Bind is not null;
}

/// <summary>Task V122-6: this PC's game of a Link Room session over home Wi-Fi, one gpSP core in one window, joined to the
/// other PC's core by <see cref="LinkWireCable"/>. The handshake runs here (plans/V122-6.md) and every step is told to the
/// App as one <see cref="LinkWireLines"/> line on stdout. The save loads before the handshake and is written every second
/// while linked and once at the end; once the link is lost the core stops (a trade cut half-way must not run on alone) and
/// the title says to close the window. The keyboard and the first controller play the game.</summary>
internal sealed class WireLinkPlaySession : IDisposable
{
    private readonly WireLinkPlayOptions options;
    private readonly List<string> report = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private LibretroCore? core;
    private BatterySaveManager? save;
    private LinkWireCable? cable;
    private LinkScript? script;
    private nint window;
    private nint renderer;
    private nint texture;
    private (uint W, uint H, int Format) textureShape;
    private bool quit;
    private string? lost;
    private long frames;
    private double fps;
    private string? saveError;

    private WireLinkPlaySession(WireLinkPlayOptions options) => this.options = options;

    /// <summary>The final line of the last run, for the log.</summary>
    public static string LastResult { get; private set; } = "";

    public static int Run(WireLinkPlayOptions options)
    {
        using var session = new WireLinkPlaySession(options);
        return session.Run();
    }

    /// <summary>Says goodbye on the wire, flushes the save (BatterySaveManager.Dispose) and frees the core, in that order.</summary>
    public void Dispose()
    {
        cable?.Dispose();
        save?.Dispose();
        core?.Dispose();
    }

    private int Run()
    {
        Directory.CreateDirectory(options.OutDir);
        report.Add($"Tallgrass Wi-Fi link (task V122-6) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}, {(options.IsHost ? "host" : "join")}");
        IDisposable? claim = null;
        try
        {
            claim = PlayerInstance.TryClaim(options.Rom);
            return claim is null
                ? Refuse(LinkWireProblem.Closed, $"{Path.GetFileNameWithoutExtension(options.Rom)} is already open in a game window. Close it first.")
                : RunClaimed();
        }
        finally
        {
            if (texture != 0)
            {
                Sdl3.SDL_DestroyTexture(texture);
            }

            if (renderer != 0)
            {
                Sdl3.SDL_DestroyRenderer(renderer);
            }

            if (window != 0)
            {
                Sdl3.SDL_DestroyWindow(window);
                Sdl3.SDL_Quit();
            }

            claim?.Dispose();
            File.WriteAllLines(Path.Combine(options.OutDir, $"wire-{(options.IsHost ? "host" : "join")}-report.txt"), report);
        }
    }

    private int RunClaimed()
    {
        var info = RomInfo.Identify(options.Rom);
        if (LinkWireGame.Refusal(info.System) is { } notYet)
        {
            return Refuse(LinkWireProblem.DifferentGame, notYet);
        }

        if (LoadGame() is { } failed)
        {
            return Refuse(LinkWireProblem.Closed, failed);
        }

        report.Add($"save: {(save!.LoadIfPresent() ? "loaded" : "none yet")} ({Path.GetFileName(LibrarySavePaths.BatterySavePath(options.Rom))})");
        var family = LinkWireGame.Family(info.System, options.Generation);
        LinkWireChannel channel;
        try
        {
            channel = Handshake(family).GetAwaiter().GetResult();
        }
        catch (LinkWireException ex)
        {
            return Refuse(ex.Problem, ex.Message);
        }

        cable = new LinkWireCable(new LinkPlaySession.CoreEnd(core!), channel, options.IsHost);
        try
        {
            cable.Start();
        }
        catch (InvalidOperationException ex)
        {
            Say(LinkWireLines.Lost("The game would not start the link: " + ex.Message));
            return Finish("FAILED: " + ex.Message, 1);
        }

        Say(LinkWireLines.Connected(channel.Peer.Address.ToString()));
        if (options.Script is { } path)
        {
            script = new LinkScript(File.ReadAllText(path));
        }

        return Loop();
    }

    /// <summary>Loads gpSP and the game from a scratch folder of its own (host and joiner differ, so two Players on one PC
    /// can check a session). Returns why it failed, or null.</summary>
    private string? LoadGame()
    {
        var corePath = options.CoreDirs.Select(d => Path.Combine(d, LinkRoute.GpspFileName)).FirstOrDefault(File.Exists);
        if (corePath is null)
        {
            return "The gpSP core the link needs was not found next to Tallgrass.";
        }

        var scratch = LinkPlaySession.Scratch("wire", options.IsHost ? "H" : "J");
        foreach (var stale in Directory.EnumerateFiles(scratch))
        {
            File.Delete(stale);
        }

        if (RomFile.Read(options.Rom) is not { } bytes)
        {
            return $"No Game Boy Advance game in {Path.GetFileName(options.Rom)}.";
        }

        core = new LibretroCore();
        foreach (var (key, value) in LinkRoute.CoreOptions(LinkKind.GbaNetpacket))
        {
            core.Variables[key] = value;
        }

        core.Load(corePath, scratch);
        var romFile = Path.Combine(scratch, "game.gba"); // plain ASCII: gpSP takes the game path as an ANSI string (V16-6 L10)
        File.WriteAllBytes(romFile, bytes);
        if (!core.LoadGame(romFile, bytes))
        {
            return $"gpSP could not load {Path.GetFileName(options.Rom)}.";
        }

        if (!core.HasNetpacket)
        {
            return "This gpSP build has no link cable.";
        }

        save = new BatterySaveManager(core, LibrarySavePaths.BatterySavePath(options.Rom));
        report.Add($"game: {Path.GetFileName(options.Rom)} in {scratch}");
        return null;
    }

    private async Task<LinkWireChannel> Handshake(string family)
    {
        if (options.Bind is { } bind)
        {
            using var server = new LinkWireServer(bind, options.Code, family);
            Say(LinkWireLines.Waiting(server.EndPoint));
            return await server.AcceptAsync().ConfigureAwait(false);
        }

        return await LinkWireClient.ConnectAsync(options.Host!, options.Port, options.Code, family).ConfigureAwait(false);
    }

    private int Loop()
    {
        var av = core!.GetSystemAvInfo();
        fps = av.Timing.Fps;
        var (frameW, frameH) = ((int)av.Geometry.BaseWidth, (int)av.Geometry.BaseHeight);
        if (!Sdl3.SDL_Init(Sdl3.InitVideo | Sdl3.InitGamepad))
        {
            Say(LinkWireLines.Lost("The game window could not open."));
            return Finish("FAILED: SDL_Init: " + Sdl3.GetError(), 1);
        }

        var scale = 3;
        if (Sdl3.SDL_GetDisplayUsableBounds(Sdl3.SDL_GetPrimaryDisplay(), out var usable))
        {
            scale = StartWindow.Scale(scale, s => (frameW * s, frameH * s), usable.W, usable.H);
        }

        if (!Sdl3.SDL_CreateWindowAndRenderer(Title(), frameW * scale, frameH * scale, Sdl3.WindowResizable, out window, out renderer))
        {
            Say(LinkWireLines.Lost("The game window could not open."));
            return Finish("FAILED: SDL_CreateWindowAndRenderer: " + Sdl3.GetError(), 1);
        }

        Sdl3.SDL_SetRenderVSync(renderer, 0);
        using var audio = AudioFallback.TryOpen(() => new SdlAudioOutput((int)Math.Round(av.Timing.SampleRate), fps, clock), new DiagnosticsLog(LogPaths.DefaultFolder, "player").Warn);
        if (audio is not null)
        {
            core.AudioSink = audio.Write;
        }

        using var input = new PlayerInput(new ControllerProfileStore(LibraryPaths.RootFor(options.Rom)), GameSystem.GameBoyAdvance);
        var pacer = new FramePacer(fps);
        var nextSaveTick = clock.Elapsed + TimeSpan.FromSeconds(1);
        while (!quit)
        {
            var due = pacer.FramesDueNow();
            for (var i = 0; i < due && !quit; i++)
            {
                PumpEvents(input);
                if (lost is null)
                {
                    Step(input, audio);
                }
            }

            if (due > 0)
            {
                Render();
            }
            else
            {
                Sdl3.SDL_DelayPrecise(1_000_000);
            }

            if (lost is null && clock.Elapsed >= nextSaveTick)
            {
                nextSaveTick = clock.Elapsed + TimeSpan.FromSeconds(1);
                TrySave(() => save!.Tick());
            }

            if ((options.Seconds is { } seconds && clock.Elapsed.TotalSeconds >= seconds) || script is { Done: true })
            {
                quit = true;
            }
        }

        TrySave(() => save!.FlushNow());
        report.Add(string.Create(CultureInfo.InvariantCulture, $"frames: {frames} in {clock.Elapsed.TotalSeconds:F1} s; link {(lost ?? "up to the end")}"));
        return saveError is { } error
            ? Finish($"FAILED: the save could not be written ({error}); the backup taken before the session is in its save history", 4)
            : Finish("OK", 0);
    }

    private void Step(PlayerInput input, SdlAudioOutput? audio)
    {
        var (keys, pads) = input.SampleEach();
        var held = new HashSet<JoypadButton>(keys);
        if (pads.Count > 0)
        {
            held.UnionWith(pads[0]);
        }

        if (script is not null)
        {
            held.Clear();
            foreach (var request in script.Step(held).Where(r => r.StartsWith("snap:", StringComparison.Ordinal)))
            {
                Snap(request["snap:".Length..]);
            }
        }

        foreach (var button in Enum.GetValues<JoypadButton>())
        {
            core!.SetButton(button, held.Contains(button));
        }

        cable!.StepFrame();
        audio?.OnVideoFrame(fps);
        frames++;
        if (cable.Lost is { } ex)
        {
            LoseLink(ex.Message);
        }
        else if (cable.PeerLeft)
        {
            LoseLink("The other PC ended the session.");
        }
    }

    private void LoseLink(string why)
    {
        lost = why;
        report.Add($"f{frames} link lost: {why}");
        Say(LinkWireLines.Lost(why));
        Sdl3.SDL_SetWindowTitle(window, Title());
    }

    private void TrySave(Func<bool> write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (saveError is null)
            {
                report.Add("save: write failed: " + ex.Message);
            }

            saveError = ex.Message;
        }
    }

    private string Title() => lost is null
        ? $"Tallgrass Link Room over Wi-Fi - {Path.GetFileNameWithoutExtension(options.Rom)}"
        : $"Tallgrass Link Room - {lost.TrimEnd('.')} - close the window to end";

    private void PumpEvents(PlayerInput input)
    {
        while (Sdl3.SDL_PollEvent(out var e))
        {
            if (e.Type is Sdl3.EventQuit or Sdl3.EventWindowCloseRequested)
            {
                quit = true;
                continue;
            }

            input.Handle(e);
        }
    }

    private void Snap(string name)
    {
        if (core!.LastFrameWidth == 0)
        {
            return;
        }

        var png = FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat);
        File.WriteAllBytes(Path.Combine(options.OutDir, $"{(options.IsHost ? "host" : "join")}-{name}.png"), png);
        report.Add($"f{frames} snap {name}");
    }

    private unsafe void Render()
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
        Sdl3.SDL_RenderClear(renderer);
        Sdl3.SDL_GetRenderOutputSize(renderer, out var ow, out var oh);
        var (fw, fh) = (core!.LastFrameWidth, core.LastFrameHeight);
        if (fw != 0 && fh != 0)
        {
            if (texture == 0 || textureShape != (fw, fh, core.PixelFormat))
            {
                if (texture != 0)
                {
                    Sdl3.SDL_DestroyTexture(texture);
                }

                var format = core.PixelFormat switch
                {
                    0 => Sdl3.PixelFormatXrgb1555,
                    1 => Sdl3.PixelFormatXrgb8888,
                    _ => Sdl3.PixelFormatRgb565,
                };
                texture = Sdl3.SDL_CreateTexture(renderer, format, Sdl3.TextureAccessStreaming, (int)fw, (int)fh);
                Sdl3.SDL_SetTextureScaleMode(texture, Sdl3.ScaleModeNearest);
                textureShape = (fw, fh, core.PixelFormat);
            }

            fixed (byte* pixels = core.LastFrameBytes())
            {
                Sdl3.SDL_UpdateTexture(texture, 0, pixels, (int)core.LastFramePitch);
            }

            var fit = Math.Min((float)ow / fw, (float)oh / fh);
            var dst = new Sdl3.FRect { W = fw * fit, H = fh * fit };
            dst.X = (ow - dst.W) / 2;
            dst.Y = (oh - dst.H) / 2;
            Sdl3.SDL_RenderTexture(renderer, texture, null, &dst);
        }

        Sdl3.SDL_RenderPresent(renderer);
    }

    private int Refuse(LinkWireProblem problem, string text)
    {
        Say(LinkWireLines.Refused(problem, text));
        return Finish("REFUSED: " + text, 2);
    }

    private int Finish(string result, int code)
    {
        LastResult = result;
        report.Add("RESULT: " + result);
        return code;
    }

    private void Say(string line)
    {
        report.Add(line);
        Console.WriteLine(line);
    }
}
