using System.Globalization;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

internal sealed unsafe partial class PlaySession
{
    /// <summary>Task V136-3: the WATCH tab: one row per watched value (label left, value right), a row that just changed in gold fading to white.</summary>
    private void DrawWatchTab(float left, float logicalHeight)
    {
        var x = left + 6;
        var y = RailTop;
        var message = MemoryWatchPanel.Message(watchEntries, watchReadings);
        if (message is { } m)
        {
            DrawText(m.Title, x, y, 255, 220, 80);
            var line = "";
            var lineY = y + 12;
            foreach (var word in m.Hint.Split(' '))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > 27)
                {
                    DrawText(line, x, lineY, 160, 160, 160);
                    lineY += 10;
                    line = word;
                }
                else
                {
                    line = line.Length == 0 ? word : line + " " + word;
                }
            }

            DrawText(line, x, lineY, 160, 160, 160);
            return;
        }

        foreach (var row in watchReadings!)
        {
            var t = (float)row.Strength;
            var (r, g, b) = ((byte)(220 + (35 * t)), (byte)(220 + (0 * t)), (byte)(220 - (140 * t)));
            var label = row.Entry.Label.Length > 14 ? row.Entry.Label[..14] : row.Entry.Label;
            var text = row.Text.Length > 12 ? row.Text[..12] : row.Text;
            DrawText(label, x, y, r, g, b);
            DrawText(text, left + HudRail.BaseWidth - 6 - (text.Length * 8), y, r, g, b);
            DrawText(MemoryWatchSupport.FormatAddress(row.Entry.Address), x, y + 10, 120, 120, 120);
            y += 24;
            if (y + 24 > logicalHeight)
            {
                break;
            }
        }
    }


    /// <summary>Task V110-5: one line at the bottom left of the game picture ("Monotype Fire OK", "BREAK: Pidgey").</summary>
    private void DrawChallenge(float vw, float vh)
    {
        if (challenge?.Banner is not { Length: > 0 } text)
        {
            return;
        }

        var fit = Math.Max(4, (int)((vw - 12) / 8));   // V110-6a (M3): never wider than the picture
        if (text.Length > fit)
        {
            text = string.Concat(text.AsSpan(0, fit - 3), "...");
        }

        var (r, g, b) = text.StartsWith("BREAK", StringComparison.Ordinal) ? ((byte)255, (byte)120, (byte)120) : ((byte)120, (byte)230, (byte)150);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, 150);
        var back = new Sdl3.FRect { X = 2, Y = vh - 14, W = (text.Length * 8) + 8, H = 12 };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
        DrawText(text, 6, vh - 12, r, g, b);
    }

    /// <summary>Draws the panel in the strip to the right of the game picture: one block per party member (name, level,
    /// HP bar, HP, moves), then badges and money. Nothing but "waiting for game data" when the read is missing or fails the sane checks.</summary>
    private void DrawLivePanel(int left, int outputHeight, int panelPixels)
    {
        var s = Math.Max(1, panelPixels / HudRail.BaseWidth);
        Sdl3.SDL_SetRenderScale(renderer, s, s);
        var x0 = left / (float)s;
        var width = panelPixels / (float)s;
        Sdl3.SDL_SetRenderDrawColor(renderer, 20, 24, 30, 255);
        var back = new Sdl3.FRect { X = x0, Y = 0, W = width, H = outputHeight / (float)s };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        if (CheatRules.PausesTrackers(cheatSession))
        {
            DrawText(CheatRules.PanelLine, x0 + 6, (outputHeight / (float)s) - 12, 150, 150, 150);
        }

        var x = x0 + 6;
        var tabs = RailTabs();
        var tab = HudRail.Resolve(railTab, tabs);
        if (tab == HudTab.Party)
        {
            DrawPartyTab(x, outputHeight / (float)s, s);
        }
        else if (tab == HudTab.Watch)
        {
            DrawWatchTab(x0, outputHeight / (float)s);
        }
        else if (tab == HudTab.SoulLink)
        {
            Sdl3.SDL_SetRenderDrawColor(renderer, 24, 34, 40, 255);
            Sdl3.SDL_RenderFillRect(renderer, &back);
            DrawSoulLinkPanel(x0, RailTop, outputHeight / (float)s);
        }
        else
        {
            switch (LivePanelModel.PickSecondColumn(battleSetting?.On == true, battleAdvice is not null, routeSetting?.On == true, trainingSetting?.On == true, nuzlocke is not null))
            {
                case SecondColumn.Battle:
                    DrawBattleColumn(x0, outputHeight / (float)s);
                    break;
                case SecondColumn.Route:
                    routeRows = Math.Max(4, (int)((outputHeight / (float)s - RailTop) / 10));
                    DrawRouteColumn(x0, outputHeight / (float)s);
                    break;
                case SecondColumn.Nuzlocke:
                    DrawNuzlockeColumn(x0, outputHeight / (float)s);
                    break;
                case SecondColumn.Training:
                    DrawTrainingColumn(x0, outputHeight / (float)s);
                    break;
            }
        }

        // The tab strip: the active tab in gold with an underline, the others dim; a lone Party tab is just the old "PARTY" heading.
        var tx = x;
        foreach (var t in tabs)
        {
            var label = HudRail.Label(t);
            var on = t == tab;
            DrawText(label, tx, 6, on ? (byte)255 : (byte)150, on ? (byte)220 : (byte)150, on ? (byte)80 : (byte)150);
            if (on && tabs.Count > 1)
            {
                Sdl3.SDL_SetRenderDrawColor(renderer, 255, 220, 80, 255);
                var line = new Sdl3.FRect { X = tx, Y = 15, W = label.Length * 8, H = 1 };
                Sdl3.SDL_RenderFillRect(renderer, &line);
            }

            tx += (label.Length + 2) * 8;
        }

        Sdl3.SDL_SetRenderScale(renderer, 1, 1);
    }

    /// <summary>The Party tab: one block per party member (name, level, HP bar, HP, moves), then badges and money, and the shiny-hunt lines at the bottom.</summary>
    private void DrawPartyTab(float x, float logicalHeight, int s)
    {
        var y = RailTop;
        var outputHeight = (int)(logicalHeight * s);
        var rows = LivePanelModel.Rows(liveSnapshot, liveMap!.Generation);
        if (rows is null)
        {
            DrawText("Waiting for game data", x, y, 160, 160, 160);
        }
        else if (rows.Count == 0)
        {
            DrawText("No Pokemon yet", x, y, 160, 160, 160);
        }
        else
        {
            foreach (var mon in rows)
            {
                DrawText(mon.Shiny ? "*" + mon.Title : mon.Title, x, y, 255, mon.Shiny ? (byte)215 : (byte)255, mon.Shiny ? (byte)60 : (byte)255);
                y += 10;
                var bar = new Sdl3.FRect { X = x, Y = y + 1, W = 96, H = 6 };
                Sdl3.SDL_SetRenderDrawColor(renderer, 70, 70, 70, 255);
                Sdl3.SDL_RenderFillRect(renderer, &bar);
                bar.W = (float)(96 * mon.HpFraction);
                if (mon.HpFraction > 0.5)
                {
                    Sdl3.SDL_SetRenderDrawColor(renderer, 70, 200, 90, 255);
                }
                else if (mon.HpFraction > 0.2)
                {
                    Sdl3.SDL_SetRenderDrawColor(renderer, 230, 200, 60, 255);
                }
                else
                {
                    Sdl3.SDL_SetRenderDrawColor(renderer, 220, 70, 60, 255);
                }

                Sdl3.SDL_RenderFillRect(renderer, &bar);
                DrawText(mon.HpText, x + 104, y, 200, 200, 200);
                y += 10;
                for (var i = 0; i < mon.Moves.Count; i += 2)
                {
                    DrawText(Clip(mon.Moves[i]), x, y, 150, 190, 230);
                    if (i + 1 < mon.Moves.Count)
                    {
                        DrawText(Clip(mon.Moves[i + 1]), x + 112, y, 150, 190, 230);
                    }

                    y += 10;
                }

                y += 6;
            }
        }

        if (liveSnapshot is { } snap && rows is not null)
        {
            DrawText(LivePanelModel.Footer(snap), x, y + 2, 255, 220, 80);
        }

        if (shinyHunt is not null)
        {
            // Task V14-4a: the hunt lines sit at the bottom of the party column, clear of a full party.
            var huntY = (outputHeight / (float)s) - 24;
            DrawText(ShinyHuntPanelModel.Line(shinyHunt.State, liveMap.Generation), x, huntY, 120, 230, 255);
            DrawText(ShinyHuntPanelModel.Detail(shinyHunt.State, liveMap.Generation), x, huntY + 10, 150, 150, 150);
        }

        static string Clip(string move) => move.Length <= 13 ? move : move[..13];
    }

    /// <summary>Task V111-6: the training helper column (IVs, EVs, nature and a hint for the chosen party member), in logical (scaled) units. Read-only: the numbers come from the last live snapshot.</summary>
    private void DrawTrainingColumn(float left, float logicalHeight)
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, 36, 32, 40, 255);
        var back = new Sdl3.FRect { X = left, Y = 0, W = LivePanelBasePixels, H = logicalHeight };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        var party = liveSnapshot?.Party ?? [];
        trainingSetting!.PartyCount = party.Count;
        var slot = trainingSetting.Slot;
        var mon = slot >= 1 && slot <= party.Count ? party[slot - 1] : null;
        var lines = TrainingHelperPanelModel.Lines(mon, slot, Math.Max(4, (int)((logicalHeight - RailTop) / 10)));
        var key = $"{slot}|{mon?.Species}|{mon?.Level}|{string.Join(',', mon?.Training?.Ivs ?? [])}|{string.Join(',', mon?.Training?.Evs ?? [])}";
        if (key != trainingKey)
        {
            trainingKey = key;
            report.Add($"training helper: slot {slot}: {string.Join("; ", lines.Select(l => l.Text.Trim()))} (script frame {ScriptFrame()})");
        }

        var y = RailTop;
        foreach (var line in lines)
        {
            var (r, g, b) = line.Kind switch
            {
                RouteLineKind.Header => ((byte)255, (byte)220, (byte)80),
                RouteLineKind.New => ((byte)255, (byte)170, (byte)60),
                RouteLineKind.Dim => ((byte)160, (byte)160, (byte)160),
                _ => ((byte)220, (byte)220, (byte)220),
            };
            DrawText(line.Text, left + 6, y, r, g, b);
            y += 10;
        }
    }

    /// <summary>Task V110-2: the route helper column (map, NEW count, one line per wild species), in the strip's second half, in logical (scaled) units.</summary>
    private void DrawRouteColumn(float left, float logicalHeight)
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, 30, 40, 34, 255);
        var back = new Sdl3.FRect { X = left, Y = 0, W = LivePanelBasePixels, H = logicalHeight };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        var y = RailTop;
        foreach (var line in routeLines)
        {
            var (r, g, b) = line.Kind switch
            {
                RouteLineKind.Header => ((byte)255, (byte)220, (byte)80),
                RouteLineKind.New => ((byte)255, (byte)170, (byte)60),
                RouteLineKind.Caught => ((byte)150, (byte)200, (byte)230),
                RouteLineKind.Owned => ((byte)150, (byte)150, (byte)150),
                RouteLineKind.Dim => ((byte)160, (byte)160, (byte)160),
                _ => ((byte)220, (byte)220, (byte)220),
            };
            DrawText(line.Text, left + 6, y, r, g, b);
            y += 10;
        }
    }

    /// <summary>Task V19-4: the battle helper column (foe, types, one line per move), in the strip's second half, in logical (scaled) units.</summary>
    private void DrawBattleColumn(float left, float logicalHeight)
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, 30, 36, 40, 255);
        var back = new Sdl3.FRect { X = left, Y = 0, W = LivePanelBasePixels, H = logicalHeight };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        var y = RailTop;
        var lines = BattleHelperPanelModel.Lines(battleAdvice, switchAdvice);
        for (var i = 0; i < lines.Count; i++)
        {
            var (r, g, b) = i == 0 ? ((byte)255, (byte)220, (byte)80) : battleAdvice is null ? ((byte)160, (byte)160, (byte)160) : ((byte)220, (byte)220, (byte)220);
            DrawText(lines[i], left + 6, y, r, g, b);
            y += 10;
        }
    }

    /// <summary>Task V14-3b: the Nuzlocke column (title, cap, graveyard, routes) in the strip's second half, in logical (scaled) units.</summary>
    private void DrawNuzlockeColumn(float left, float logicalHeight)
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, 36, 30, 40, 255);
        var back = new Sdl3.FRect { X = left, Y = 0, W = LivePanelBasePixels, H = logicalHeight };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        var y = RailTop;
        var nuzlockeRows = (int)((logicalHeight - RailTop) / 10);
        foreach (var line in NuzlockePanelModel.Lines(nuzlocke!.State, nuzlockeRows, nuzlockeBoss, PlaceTableId, catchAnswer))
        {
            var (r, g, b) = line.Kind switch
            {
                NuzlockeLineKind.Header => ((byte)255, (byte)220, (byte)80),
                NuzlockeLineKind.Dead => ((byte)230, (byte)110, (byte)100),
                NuzlockeLineKind.Warn => ((byte)255, (byte)170, (byte)60),
                NuzlockeLineKind.Dim => ((byte)150, (byte)150, (byte)150),
                _ => ((byte)220, (byte)220, (byte)220),
            };
            DrawText(line.Text, left + 6, y, r, g, b);
            y += 10;
        }
    }

    /// <summary>Task V116-2: the Soul Link panel under the Nuzlocke lines (re-read from disk about every 3 s, so the partner's runs show up while both play).</summary>
    private void DrawSoulLinkPanel(float left, float top, float logicalHeight)
    {
        var now = clock.Elapsed.TotalMilliseconds;
        if (now >= soulLinkRefreshAtMs)
        {
            soulLinkRefreshAtMs = now + 3000;
            soulLinkView = SoulLinkPanelModel.Find(LibraryPaths.RootFor(options.RomPath), nuzlockeGameId);
        }

        var y = top;
        var room = (int)((logicalHeight - top) / 10);
        foreach (var line in SoulLinkPanelModel.Lines(soulLinkView, nuzlocke!.State, liveSnapshot is null ? null : NuzlockeTracker.MapKey(liveSnapshot), room))
        {
            var (r, g, b) = line.Kind switch
            {
                NuzlockeLineKind.Header => ((byte)120, (byte)220, (byte)230),
                NuzlockeLineKind.Dead => ((byte)230, (byte)110, (byte)100),
                NuzlockeLineKind.Warn => ((byte)255, (byte)170, (byte)60),
                NuzlockeLineKind.Dim => ((byte)150, (byte)150, (byte)150),
                _ => ((byte)220, (byte)220, (byte)220),
            };
            DrawText(line.Text, left + 6, y, r, g, b);
            y += 10;
        }
    }

    /// <summary>Task V17-4d3: the pause menu's Screenshot row writes the core's last frame as a PNG into the library's Screenshots folder.</summary>
    private void TakeScreenshot(LibretroCore core)
    {
        var png = core.CaptureThumbnailPng();
        if (png.Length == 0)
        {
            Toast("No picture to save yet", 2500);
            report.Add("menu: screenshot failed (no frame)");
            return;
        }

        try
        {
            var folder = ScreenshotsFolder.Path(LibraryPaths.RootFor(options.RomPath));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, ScreenshotsFolder.FileName(romInfo?.Title ?? "", DateTime.Now));
            File.WriteAllBytes(path, png);
            Toast("Screenshot saved", 2500);
            report.Add($"menu: screenshot saved {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast("Could not save the screenshot", 2500);
            report.Add("menu: screenshot failed: " + ex.Message);
        }
    }

    /// <summary>
    /// Task V131-3: C (Rewind on) saves the last <see cref="ClipCapture.Seconds"/> seconds as a GIF in the Screenshots folder. The rewind ring holds
    /// save states, not pictures, so each state is restored, run for one frame with no buttons held and no sound, and the picture kept; then the
    /// live game is put back exactly as it was (its own state, taken first). The game stalls for a moment while this runs.
    /// </summary>
    private void SaveClip(LibretroCore core)
    {
        if (rewindBuffer is null || rewindBuffer.Count == 0 || core.Serialize() is not { Length: > 0 } live)
        {
            Toast("Nothing to save as a clip yet", 2500);
            report.Add("clip: nothing in the rewind history yet");
            return;
        }

        var clock0 = clock.Elapsed.TotalMilliseconds;
        var frames = new List<byte[]>();
        var width = 0;
        var height = 0;
        var sink = core.AudioSink;
        try
        {
            var final = core.CaptureRgb(out width, out height);
            core.AudioSink = null;
            core.ReleaseAllButtons();
            foreach (var state in rewindBuffer.Recent(ClipCapture.SnapshotCount(ClipCapture.Seconds, rewindBuffer.IntervalFrames)))
            {
                if (!core.Unserialize(state))
                {
                    continue;
                }

                core.Run();
                var rgb = core.CaptureRgb(out var w, out var h);
                if (w == width && h == height && rgb.Length > 0)
                {
                    frames.Add(rgb);
                }
            }

            if (final.Length > 0)
            {
                frames.Add(final);
            }
        }
        finally
        {
            core.Unserialize(live);
            core.AudioSink = sink;
            InvalidateComfort();
        }

        if (frames.Count == 0)
        {
            Toast("Could not make a clip", 2500);
            report.Add("clip: no pictures");
            return;
        }

        try
        {
            var step = ClipCapture.ShrinkStep(width);
            var outWidth = width;
            var outHeight = height;
            if (step > 1)
            {
                frames = [.. frames.Select(f => ClipCapture.Shrink(f, width, height, step, out _, out _))];
                outWidth = Math.Max(1, width / step);
                outHeight = Math.Max(1, height / step);
            }

            var gif = GifEncoder.Encode(frames, outWidth, outHeight, ClipCapture.DelayCentiseconds(rewindBuffer.IntervalFrames));
            var folder = ScreenshotsFolder.Path(LibraryPaths.RootFor(options.RomPath));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, ScreenshotsFolder.FileName(romInfo?.Title ?? "", DateTime.Now, "gif"));
            File.WriteAllBytes(path, gif);
            Toast("Clip saved", 2500);
            report.Add($"clip: saved {path} ({frames.Count} pictures, {outWidth}x{outHeight}, {gif.Length} bytes, {(int)(clock.Elapsed.TotalMilliseconds - clock0)} ms)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast("Could not save the clip", 2500);
            report.Add("clip: failed: " + ex.Message);
        }
    }


    /// <summary>Draws the pause menu, the fast-forward marker and any message on top of the game picture (SDL's built-in 8x8 font).</summary>
    private void DrawOverlays(int outputWidth, int outputHeight, int panelPixels = 0)
    {
        var showToast = toast is not null && clock.Elapsed.TotalMilliseconds < toastUntilMs;
        var flashLeftMs = flashUntilMs - clock.Elapsed.TotalMilliseconds;
        var showSplits = !paused && splitsSetting?.On == true && splitsTracker?.Current is not null;
        var showChallenge = !paused && challenge?.Banner is { Length: > 0 };
        var showAway = !paused && focusTracker.Paused;
        var showBreak = !paused && breakTracker.Showing;
        var showLimit = !paused && limitTracker?.Showing == true;
        if (!paused && !speed.Active && !showToast && flashLeftMs <= 0 && !showSplits && !showChallenge && !showAway && !showBreak && !showLimit)
        {
            return;
        }

        if (flashLeftMs > 0 && (int)(flashLeftMs / 150) % 2 == 0)
        {
            // Task V14-4a: a short sound-free gold flash over the game picture when a shiny shows up (two blinks).
            Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
            Sdl3.SDL_SetRenderDrawColor(renderer, 255, 215, 60, 110);
            var flash = new Sdl3.FRect { X = 0, Y = 0, W = outputWidth, H = outputHeight };
            Sdl3.SDL_RenderFillRect(renderer, &flash);
            Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
        }

        var scale = Math.Clamp(Math.Min(outputWidth / 304, outputHeight / 130), 1, 6);
        Sdl3.SDL_SetRenderScale(renderer, scale, scale);
        var vw = outputWidth / (float)scale;
        var vh = outputHeight / (float)scale;

        if (showSplits)
        {
            DrawSplits();
        }

        if (showChallenge)
        {
            DrawChallenge(vw, vh);
        }

        if (!paused)
        {
            if (showAway)
            {
                // Task V131-1: the game is held because its window is behind another one.
                // A dark pill behind the word keeps it readable over any border pattern.
                var pill = new Sdl3.FRect { X = ((vw - (6 * 8)) / 2) - 5, Y = 1, W = (6 * 8) + 10, H = 14 };
                Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
                Sdl3.SDL_SetRenderDrawColor(renderer, 10, 12, 16, 190);
                Sdl3.SDL_RenderFillRect(renderer, &pill);
                Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
                Text("PAUSED", vw, 4, 255, 220, 80, centered: true);
            }

            if (showLimit)
            {
                DrawPlayLimit(vw, vh);
            }
            else if (showBreak)
            {
                DrawBreakReminder(vw, vh);
            }

            if (speed.Active)
            {
                var label = SpeedSegments.FormatHudLabel(speed, speedSegments?.CurrentMultiplier);
                DrawText(label, vw - ((label.Length + 1) * 8), 4, 255, 220, 80);
            }

            if (showToast)
            {
                // V110-6a (M2): the challenge banner owns the bottom row (vh - 14..vh - 2), so the toast sits above it.
                // V200-34 review: centred on the game picture, not the window (the side column sits on the right).
                DrawText(toast!, HudRail.ToastLeft(outputWidth, panelPixels, scale, toast!.Length), showChallenge ? vh - 28 : vh - 16, 255, 255, 255);
            }
        }

        Sdl3.SDL_SetRenderScale(renderer, 1, 1);
        if (paused)
        {
            // V115-13f: the pause menu draws in physical pixels (TTF text and anti-aliased shapes need render scale 1).
            DrawPausePanel(outputWidth, outputHeight, showToast);
            Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
        }
    }

    private static readonly Rgba UiInk = new(243, 246, 248);
    private static readonly Rgba UiMuted = new(143, 155, 166);
    private static readonly Rgba UiOnAccent = new(10, 12, 16);
    private static readonly Rgba UiSurface = new(14, 18, 24, 242);
    private static readonly Rgba UiWhite = new(255, 255, 255);
    private static readonly Rgba UiToast = new(255, 220, 80);
    private static readonly Rgba UiAccent = new(0x3D, 0xDC, 0x97); // Gallery 2.0 Rule 6: single mint accent

    private UiPainter Ui => ui ??= UiPainter.Create(renderer);

    /// <summary>Task V115-13f (board HubQuick, fixes D-38/D-39): the pause menu as a floating rounded glass card inset from the
    /// window's right edge over the whole dimmed game. Plus Jakarta Sans text sized from the window (never under 12 px), a bold
    /// title with a PAUSED chip, rows as pills (name left, value right; the selected one in the game's accent), the five save
    /// slots as picture cards, and a footer with the row hint and key chips. Layout maths: Core/PausePanelLayout.</summary>
    private void DrawPausePanel(int outputWidth, int outputHeight, bool showToast)
    {
        if (controlsShown)
        {
            DrawControlsPanel(outputWidth, outputHeight);
            return;
        }

        if (typeChartShown)
        {
            DrawTypeChartPanel(outputWidth, outputHeight);
            return;
        }

        if (eggsShown)
        {
            DrawEggsPanel(outputWidth, outputHeight);
            return;
        }

        var p = Ui;
        var rows = menu.Labels();
        var l = PausePanelLayout.For(outputWidth, outputHeight, rows.Count, menu.SelectedIndex, PauseMenu.StripCells);
        var u = l.Unit;
        var accent = UiAccent;
        var c = l.Card;
        p.Fill(0, 0, outputWidth, outputHeight, new Rgba(0, 0, 0, 90));
        p.FillRounded(c.X, c.Y, c.W, c.H, l.Radius, UiSurface);
        p.StrokeRounded(c.X, c.Y, c.W, c.H, l.Radius, 1, UiWhite.WithAlpha(30));

        // Header: the game's title in bold with a PAUSED chip on the right, the system under it.
        var h = l.Header;
        var chipText = "PAUSED";
        var chipPadX = MathF.Round(8 * u);
        var chipW = p.Measure(chipText, l.SmallPx, UiWeight.Bold).W + (2 * chipPadX);
        var chipH = MathF.Round(l.SmallPx * 1.7f);
        var titleLine = p.LineHeight(l.TitlePx, UiWeight.Bold);
        var title = p.Fit(PauseMenu.GameName(romInfo),(int)(h.W - chipW - (8 * u)), l.TitlePx, UiWeight.Bold);
        p.Text(title, h.X, h.Y, l.TitlePx, UiInk, UiWeight.Bold);
        var chipY = h.Y + ((titleLine - chipH) / 2);
        p.FillRounded(h.Right - chipW, chipY, chipW, chipH, chipH / 2, accent);
        p.TextMiddle(chipText, h.Right - chipW + chipPadX, chipY, chipH, l.SmallPx, UiOnAccent, UiWeight.Bold);
        p.Text((romInfo?.System ?? GameSystem.Unknown).DisplayName(), h.X, h.Y + (l.TitlePx * 1.35f), l.SmallPx, UiMuted);

        // Rows: rounded 9u buttons split on the first ": " into a name and a value; Custom Nuzlocke rules are indented.
        var inset = MathF.Round(14 * u);
        var rowRadius = MathF.Min(MathF.Round(9 * u), l.RowHeight / 2);
        var ruleIndent = MathF.Round(12 * u);
        for (var i = l.FirstRow; i < l.FirstRow + l.VisibleRows && i < rows.Count; i++)
        {
            var y = l.Rows.Y + ((i - l.FirstRow) * l.RowPitch);
            var selected = menu.SelectedIndex == i;
            var split = rows[i].IndexOf(": ", StringComparison.Ordinal);
            var name = split < 0 ? rows[i] : rows[i][..split];
            var value = split < 0 ? string.Empty : rows[i][(split + 2)..];
            var indent = IsIndentedRuleRow(name) ? ruleIndent : 0f;
            var rowX = l.Rows.X + indent;
            var rowW = l.Rows.W - indent;
            if (selected)
            {
                p.FillRounded(rowX, y, rowW, l.RowHeight, rowRadius, accent);
            }
            else
            {
                p.FillRounded(rowX, y, rowW, l.RowHeight, rowRadius, UiWhite.WithAlpha(8));
            }

            var room = (int)(rowW - (2 * inset));
            var valueW = 0;
            if (value.Length > 0)
            {
                // V200-32 review: a short name ("Undo") leaves its value the rest of the row, not just half of it.
                var nameW = p.Measure(name, l.BodyPx, selected ? UiWeight.Bold : UiWeight.SemiBold).W;
                value = p.Fit(value, PausePanelLayout.ValueRoom(room, nameW, (int)(10 * u)), l.BodyPx);
                valueW = p.Measure(value, l.BodyPx).W;
                p.TextMiddle(value, rowX + rowW - inset - valueW, y, l.RowHeight, l.BodyPx, selected ? UiOnAccent : UiMuted);
            }

            name = p.Fit(name, room - valueW - (int)(10 * u), l.BodyPx, UiWeight.SemiBold);
            p.TextMiddle(name, rowX + inset, y, l.RowHeight, l.BodyPx, selected ? UiOnAccent : UiInk, selected ? UiWeight.Bold : UiWeight.SemiBold);
        }

        if (l.VisibleRows < rows.Count)
        {
            var barX = c.Right - (l.Pad / 2) - MathF.Round(1.5f * u);
            var barW = MathF.Max(PausePanelLayout.IsCompact(outputWidth) ? 4 : 2, MathF.Round(3 * u));
            p.FillRounded(barX, l.Rows.Y, barW, l.Rows.H, barW / 2, UiWhite.WithAlpha(30));
            p.FillRounded(barX, l.Rows.Y + (l.Rows.H * l.FirstRow / rows.Count), barW, l.Rows.H * l.VisibleRows / rows.Count, barW / 2, UiWhite.WithAlpha(150));

            // V123-5c (problem 9): the scroll cue in words too, on the header's system line.
            var below = rows.Count - (l.FirstRow + l.VisibleRows);
            var above = l.FirstRow;
            var cue = below > 0 && above > 0 ? $"{above} above, {below} more" : below > 0 ? $"{below} more below" : $"{above} above";
            var cueW = p.Measure(cue, l.SmallPx).W;
            p.Text(cue, h.Right - cueW, h.Y + (l.TitlePx * 1.35f), l.SmallPx, UiMuted);
        }

        if (l.Slots is { } slots)
        {
            DrawSlotStrip(p, l, slots, accent);
        }

        // Footer: the toast or the selected row's hint, then key chips (Left/Right only on a row with a value to change).
        var f = l.Footer;
        var hintH = l.SmallPx * 1.6f;
        if (showToast)
        {
            p.TextMiddle(p.Fit(toast!, (int)f.W, l.SmallPx), f.X, f.Y, hintH, l.SmallPx, UiToast, UiWeight.Medium);
        }
        else
        {
            DrawRowHint(p, menu.Selected, f.X, f.Y, hintH, f.W, l.SmallPx, u, accent);
        }

        var hasValue = menu.SelectedIndex >= 0 && menu.SelectedIndex < rows.Count && rows[menu.SelectedIndex].Contains(": ", StringComparison.Ordinal);
        var keys = FooterKeyChips(lastMenuInputWasPad, hasValue);
        DrawKeyChips(p, keys, f.X, f.Bottom - (l.SmallPx * 2.2f), l.SmallPx * 2.2f, f.W, l.SmallPx, u);
    }

    /// <summary>V200-23b: the footer's resume chip names Esc and the pad chord ("Esc / Start+Select").</summary>
    private static readonly string ResumeChipKeys = $"Esc / {PauseHint.PadChip.Keys}";

    internal static bool IsIndentedRuleRow(string rowName) =>
        NuzlockeSetting.RuleNames.Contains(rowName, StringComparer.Ordinal);

    internal static List<(string Key, string Verb)> FooterKeyChips(bool padDriven, bool hasValue)
    {
        var keys = padDriven
            ? new List<(string Key, string Verb)> { ("D-Pad", "choose"), ("A", "select"), ("B", "resume") }
            : new List<(string Key, string Verb)> { ("Up/Down", "choose"), ("Enter", "select"), (ResumeChipKeys, "resume") };
        if (hasValue)
        {
            keys.Insert(1, ("Left/Right", "change"));
        }

        return keys;
    }

    /// <summary>V115-13f: a line of key chips ("Enter" in a soft pill, then "select" in muted text); pairs that don't fit the width
    /// are dropped from the front (Up/Down is the most obvious one).</summary>
    private static void DrawKeyChips(UiPainter p, List<(string Key, string Verb)> keys, float x, float y, float h, float maxW, int px, float u)
    {
        var padX = MathF.Round(6 * u);
        var gapIn = MathF.Round(5 * u);
        var gapOut = MathF.Round(12 * u);
        var chipH = MathF.Round(px * 1.6f);
        float Width(List<(string Key, string Verb)> list) => list.Sum(k =>
            p.Measure(k.Key, px, UiWeight.SemiBold).W + (2 * padX) + gapIn + p.Measure(k.Verb, px).W) + (gapOut * Math.Max(0, list.Count - 1));
        // drop order when narrow: Up/Down (obvious), then the resume chip loses its pad half (V200-23b), then it goes (the Resume
        // row says it), keeping Left/Right and Enter
        if (keys.Count > 1 && Width(keys) > maxW)
        {
            keys.RemoveAll(k => k.Key == "Up/Down");
        }

        var resume = keys.FindIndex(k => k.Key == ResumeChipKeys);
        if (resume >= 0 && Width(keys) > maxW)
        {
            keys[resume] = ("Esc", keys[resume].Verb);
        }

        if (keys.Count > 1 && Width(keys) > maxW)
        {
            keys.RemoveAll(k => k.Key == "Esc");
        }

        while (keys.Count > 1 && Width(keys) > maxW)
        {
            keys.RemoveAt(0);
        }

        var cx = x;
        var cy = y + ((h - chipH) / 2);
        foreach (var (key, verb) in keys)
        {
            var kw = p.Measure(key, px, UiWeight.SemiBold).W + (2 * padX);
            p.FillRounded(cx, cy, kw, chipH, MathF.Round(5 * u), UiWhite.WithAlpha(22));
            p.StrokeRounded(cx, cy, kw, chipH, MathF.Round(5 * u), 1, UiWhite.WithAlpha(28));
            p.TextMiddle(key, cx + padX, cy, chipH, px, UiInk, UiWeight.SemiBold);
            cx += kw + gapIn;
            p.TextMiddle(verb, cx, cy, chipH, px, UiMuted);
            cx += p.Measure(verb, px).W + gapOut;
        }
    }

    /// <summary>Task V17-4d5: the Controls legend in the pause panel's place: one line per action with its keyboard keys and Xbox-named controller buttons
    /// (Core/ControlsLegend). V115-13f: the same glass card as the pause menu, as wide as the three columns need (up to 90% of the
    /// window), zebra rows as soft rounded bands, text in Plus Jakarta Sans at the body size (the small size when lines are tight).</summary>
    private void DrawControlsPanel(int outputWidth, int outputHeight)
    {
        var p = Ui;
        var lines = ControlsLegend.For(romInfo?.System ?? GameSystem.Unknown, rewindSetting?.On == true, oneHandedSide, macroInput is not null, breakSetting?.On == true, hotkeys);
        if (PausePanelLayout.IsCompact(outputWidth))
        {
            DrawControlsSheet(p, lines, outputWidth, outputHeight);
            return;
        }

        var u = PausePanelLayout.UnitFor(outputWidth, outputHeight);
        var body = PausePanelLayout.BodyPxFor(u);
        var colGap = MathF.Round(24 * u);
        var actionW = lines.Max(x => p.Measure(x.Action, body, UiWeight.SemiBold).W) + colGap;
        var keyW = Math.Max(lines.Max(x => p.Measure(x.Keyboard, body).W), p.Measure("Keyboard", body).W) + colGap;
        var padW = Math.Max(lines.Max(x => p.Measure(x.Pad, body).W), p.Measure("Controller", body).W);
        var (c, pad, pitch, small, _, titlePx) = PausePanelLayout.ControlsFor(outputWidth, outputHeight, actionW + keyW + padW, lines.Count);
        var px = pitch >= body * 1.5f ? body : small;
        var accent = UiAccent;
        var radius = MathF.Round(20 * u);
        p.Fill(0, 0, outputWidth, outputHeight, new Rgba(0, 0, 0, 90));
        p.FillRounded(c.X, c.Y, c.W, c.H, radius, UiSurface with { A = 235 });
        p.StrokeRounded(c.X, c.Y, c.W, c.H, radius, 1, UiWhite.WithAlpha(30));

        var x0 = c.X + pad;
        var innerW = c.W - (2 * pad);
        var scaleCols = Math.Min(1f, innerW / (actionW + keyW + padW));
        var colKey = x0 + (actionW * scaleCols);
        var colPad = colKey + (keyW * scaleCols);
        p.Text("Controls", x0, c.Y + pad, titlePx, UiInk, UiWeight.Bold);
        var titleLine = p.LineHeight(titlePx, UiWeight.Bold);
        var chipW = p.Measure("PAUSED", small, UiWeight.Bold).W + MathF.Round(16 * u);
        var chipH = MathF.Round(small * 1.7f);
        var chipY = c.Y + pad + ((titleLine - chipH) / 2);
        p.FillRounded(c.Right - pad - chipW, chipY, chipW, chipH, chipH / 2, accent);
        p.TextMiddle("PAUSED", c.Right - pad - chipW + MathF.Round(8 * u), chipY, chipH, small, UiOnAccent, UiWeight.Bold);
        var headY = c.Y + pad + (titlePx * 1.35f);
        p.Text("Keyboard", colKey, headY, small, UiMuted, UiWeight.SemiBold);
        p.Text("Controller", colPad, headY, small, UiMuted, UiWeight.SemiBold);

        var top = c.Y + pad + (titlePx * 1.35f) + (small * 1.8f);
        var cellPad = MathF.Round(8 * u);
        for (var i = 0; i < lines.Count; i++)
        {
            var y = top + (i * pitch);
            if (i % 2 == 0)
            {
                p.FillRounded(x0 - cellPad, y, innerW + (2 * cellPad), pitch, MathF.Min(pitch / 2, MathF.Round(8 * u)), UiWhite.WithAlpha(12));
            }

            var line = lines[i];
            p.TextMiddle(p.Fit(line.Action, (int)(colKey - x0 - (8 * u)), px, UiWeight.SemiBold), x0, y, pitch, px, UiInk, UiWeight.SemiBold);
            p.TextMiddle(p.Fit(line.Keyboard, (int)(colPad - colKey - (8 * u)), px), colKey, y, pitch, px, UiInk);
            p.TextMiddle(p.Fit(line.Pad.Length == 0 ? "-" : line.Pad, (int)(c.Right - pad - colPad), px), colPad, y, pitch, px, line.Pad.Length == 0 ? UiMuted.WithAlpha(150) : UiInk);
        }

        var footY = c.Bottom - pad - (small * 3.2f);
        p.Text("Controller names are for an Xbox pad", x0, footY, small, UiMuted);
        p.Text("Any menu key closes this", x0, footY + (small * 1.6f), small, UiMuted);
    }

    /// <summary>Task V132-1: opens the type chart card. One read of the live game (the wild foe and the lead Pokemon, only what the reader
    /// shows); without a live map the card is just the chart for the console's generation.</summary>
    private void OpenTypeChart(LibretroCore core)
    {
        typeChartGeneration = TypeChart.GenerationFor(romInfo?.System ?? GameSystem.Unknown, romInfo is null ? 0 : Catalogue.Match(romInfo)?.Generation ?? 0);
        LiveFoe? foe = null;
        LivePartyMon? lead = null;
        if (liveMap is not null)
        {
            typeChartGeneration = liveMap.Generation;
            var encounter = LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap);
            foe = encounter?.Foe;
            lead = BattleHelper.Lead(liveSnapshot, encounter?.PlayerSlot);
        }

        if (Environment.GetEnvironmentVariable("TALLGRASS_TYPECHART_DEMO") == "1")
        {
            // Check-script hook only (v132-1-play-check.ps1): a foe and a lead so the card's text block can be photographed without a battle save.
            foe = new LiveFoe(130, "Gyarados", 24, false);
            lead = new LivePartyMon(6, "Charizard", 36, 80, 100, [], []);
        }

        typeChartSubjects = TypeChartCard.Subjects(typeChartGeneration, foe, lead);
        typeChartShown = true;
        report.Add($"menu: type chart opened ({TypeChart.EraLabel(TypeChart.EraFor(typeChartGeneration))}; {string.Join("; ", typeChartSubjects.Select(s => $"{s.Role} {s.Name} Lv{s.Level} {TypeChart.TypesLabel(s.Type1, s.Type2)}"))})");
    }

    /// <summary>Task V132-3: opens the egg steps card from the last live read of the party (the snapshot the poll keeps; never a guess).</summary>
    private void OpenEggs()
    {
        eggsSeen = EggHelper.Eggs(liveMap?.Generation ?? 0, liveSnapshot);
        if (Environment.GetEnvironmentVariable("TALLGRASS_EGG_DEMO") == "1")
        {
            // Check-script hook only (v132-3-play-check.ps1): two party eggs so the card can be photographed without a save that holds one.
            eggsSeen = [new EggStatus(2, 3), new EggStatus(5, 1)];
        }

        eggsShown = true;
        report.Add($"menu: egg steps opened ({(eggsSeen.Count > 0 ? string.Join("; ", eggsSeen.Select(e => EggHelper.Line(liveMap!.Generation, e))) : liveSnapshot is null ? "no live read" : "no eggs in the party")})");
    }

    /// <summary>Task V132-3: the egg steps card in the pause panel place (same glass card chrome as Type chart): one block per party egg with the
    /// step range and the cycles left. The species is never shown: an egg stays a surprise.</summary>
    private void DrawEggsPanel(int outputWidth, int outputHeight)
    {
        var p = Ui;
        var gen = liveMap?.Generation ?? 3;
        var u = PausePanelLayout.IsCompact(outputWidth) ? 1f : PausePanelLayout.UnitFor(outputWidth, outputHeight);
        var (c, pad, _, small, body, titlePx) = PausePanelLayout.ControlsFor(outputWidth, outputHeight, MathF.Round(420 * u), 0);
        var accent = UiAccent;
        var radius = MathF.Round(20 * u);
        p.Fill(0, 0, outputWidth, outputHeight, new Rgba(0, 0, 0, 90));
        p.FillRounded(c.X, c.Y, c.W, c.H, radius, UiSurface with { A = 235 });
        p.StrokeRounded(c.X, c.Y, c.W, c.H, radius, 1, UiWhite.WithAlpha(30));

        var x0 = c.X + pad;
        var textW = (int)(c.W - (2 * pad));
        p.Text("Egg steps", x0, c.Y + pad, titlePx, UiInk, UiWeight.Bold);
        var titleLine = p.LineHeight(titlePx, UiWeight.Bold);
        var chipW = p.Measure("PAUSED", small, UiWeight.Bold).W + MathF.Round(16 * u);
        var chipH = MathF.Round(small * 1.7f);
        var chipY = c.Y + pad + ((titleLine - chipH) / 2);
        p.FillRounded(c.Right - pad - chipW, chipY, chipW, chipH, chipH / 2, accent);
        p.TextMiddle("PAUSED", c.Right - pad - chipW + MathF.Round(8 * u), chipY, chipH, small, UiOnAccent, UiWeight.Bold);

        var y = c.Y + pad + (titlePx * 1.35f) + (small * 0.6f);
        var lineH = body * 1.5f;
        if (liveSnapshot is null && eggsSeen.Count == 0)
        {
            p.Text(p.Fit("The game has not been read yet: try again in a moment", textW, body), x0, y, body, UiMuted);
        }
        else if (eggsSeen.Count == 0)
        {
            p.Text(p.Fit("No eggs in your party", textW, body, UiWeight.Bold), x0, y, body, UiInk, UiWeight.Bold);
            p.Text(p.Fit("An egg in the party shows up here", textW, small), x0, y + lineH, small, UiMuted);
        }

        if (eggsSeen.Count > 0)
        {
            // V132-7: a summary line so the card is not half empty: how many eggs, and the soonest possible hatch
            var soonest = eggsSeen.Min(e => EggHelper.StepRange(gen, e.Cycles).Min);
            p.Text(p.Fit($"{eggsSeen.Count} {(eggsSeen.Count == 1 ? "egg" : "eggs")} in your party  ·  soonest hatch in {soonest:N0} steps or more", textW, small), x0, y - (small * 0.2f), small, UiMuted);
            y += lineH + (small * 0.4f);
        }

        var firstEgg = true;
        foreach (var egg in eggsSeen)
        {
            if (!firstEgg)
            {
                p.Fill(x0, y - (small * 0.5f), textW, 1, UiWhite.WithAlpha(24));
            }

            firstEgg = false;
            var (min, max) = EggHelper.StepRange(gen, egg.Cycles);
            p.Text(p.Fit($"Egg in slot {egg.Slot}", textW, body, UiWeight.Bold), x0, y, body, accent, UiWeight.Bold);
            y += lineH;
            p.Text(p.Fit($"{min:N0} to {max:N0} steps to go", textW, body, UiWeight.SemiBold), x0, y, body, UiInk, UiWeight.SemiBold);
            y += lineH;
            p.Text(p.Fit($"{egg.Cycles} egg {(egg.Cycles == 1 ? "cycle" : "cycles")} left, {EggHelper.StepsPerCycle(gen)} steps each", textW, small), x0, y, small, UiMuted);
            y += (lineH * 1.2f) + (small * 0.4f);
        }

        if (eggsSeen.Count > 0)
        {
            p.Text(p.Fit("A range: the game does not show how far into a cycle you are", textW, small), x0, y, small, UiMuted);
        }

        p.Text("Any menu key closes this", x0, c.Bottom - pad - small, small, UiMuted);
    }

    /// <summary>Task V132-1: the type chart card in the pause panel's place: attacking types down the side, defending types across the top,
    /// 2 in green, 1/2 in red, 0 dark (1x blank; the figure is printed as well as coloured), then a line group per Pokemon the live reader
    /// showed (foe, your lead) with its defending columns outlined. Same glass card chrome as Controls.</summary>
    private void DrawTypeChartPanel(int outputWidth, int outputHeight)
    {
        var p = Ui;
        var era = TypeChart.EraFor(typeChartGeneration);
        var types = TypeChart.Types(era);
        var n = types.Count;
        var u = PausePanelLayout.IsCompact(outputWidth) ? 1f : PausePanelLayout.UnitFor(outputWidth, outputHeight);
        var (c, pad, _, small, _, titlePx) = PausePanelLayout.ControlsFor(outputWidth, outputHeight, MathF.Round(36 * u) * (n + 1), 0);
        var accent = UiAccent;
        var radius = MathF.Round(20 * u);
        p.Fill(0, 0, outputWidth, outputHeight, new Rgba(0, 0, 0, 90));
        p.FillRounded(c.X, c.Y, c.W, c.H, radius, UiSurface with { A = 235 });
        p.StrokeRounded(c.X, c.Y, c.W, c.H, radius, 1, UiWhite.WithAlpha(30));

        var x0 = c.X + pad;
        var innerW = c.W - (2 * pad);
        p.Text("Type chart", x0, c.Y + pad, titlePx, UiInk, UiWeight.Bold);
        var titleLine = p.LineHeight(titlePx, UiWeight.Bold);
        var chipW = p.Measure("PAUSED", small, UiWeight.Bold).W + MathF.Round(16 * u);
        var chipH = MathF.Round(small * 1.7f);
        var chipY = c.Y + pad + ((titleLine - chipH) / 2);
        p.FillRounded(c.Right - pad - chipW, chipY, chipW, chipH, chipH / 2, accent);
        p.TextMiddle("PAUSED", c.Right - pad - chipW + MathF.Round(8 * u), chipY, chipH, small, UiOnAccent, UiWeight.Bold);
        var era1 = TypeChart.EraLabel(era) + " chart";
        p.Text(era1, c.Right - pad - chipW - MathF.Round(12 * u) - p.Measure(era1, small).W, chipY + ((chipH - small) / 2), small, UiMuted);

        // Text below the grid: one block per subject (heading + weakness lines), or a single line when nothing was seen.
        // The grid keeps rows of at least 13 px; the text gives up its Resists and Immune lines first, and below that the
        // grid is dropped for the text alone (a small window with a foe on screen needs the weaknesses more than the whole chart).
        var lineH = small * 1.55f;
        var allBlocks = typeChartSubjects.Select(s => (Subject: s, Lines: TypeChart.WeaknessLines(era, s.Type1, s.Type2))).ToList();
        var footH = small * 1.8f;
        var gridTop = c.Y + pad + (titlePx * 1.35f);
        var minRow = 13f;
        var showGrid = true;
        List<(TypeChartSubject Subject, IReadOnlyList<string> Lines)> Blocks(int maxLines) =>
            [.. allBlocks.Select(b => (b.Subject, (IReadOnlyList<string>)[.. b.Lines.Take(maxLines)]))];
        var blocks = Blocks(3);
        var gridH = 0f;
        for (var maxLines = 3; maxLines >= 1; maxLines--)
        {
            blocks = Blocks(maxLines);
            var textH = blocks.Count == 0 ? lineH : blocks.Sum(b => (lineH * (1 + b.Lines.Count)) + (small * 0.4f));
            gridH = c.Bottom - pad - footH - textH - gridTop - (small * 0.6f);
            if (gridH >= minRow * (n + 1) || blocks.Count == 0)
            {
                break;
            }

            if (maxLines == 1)
            {
                showGrid = false;
                blocks = Blocks(3);
            }
        }

        var rowH = showGrid ? MathF.Floor(Math.Max(gridH, n + 1) / (n + 1)) : 0f;
        var colW = MathF.Floor(Math.Min(innerW / (n + 1), rowH * 2f));
        var cellPx = (int)Math.Clamp(MathF.Floor(Math.Min(rowH * 0.62f, colW * 0.4f)), 9, small);
        var gridX = x0 + MathF.Floor((innerW - (colW * (n + 1))) / 2);

        for (var i = 0; i < (showGrid ? n : 0); i++)
        {
            var label = TypeChart.ShortName(types[i]);
            var tw = p.Measure(label, cellPx, UiWeight.SemiBold).W;
            p.Text(label, gridX + (colW * (i + 1)) + ((colW - tw) / 2), gridTop + ((rowH - cellPx) / 2) - 1, cellPx, UiMuted, UiWeight.SemiBold);
            var lw = p.Measure(label, cellPx, UiWeight.SemiBold).W;
            p.Text(label, gridX + MathF.Max(0, colW - lw - 4), gridTop + (rowH * (i + 1)) + ((rowH - cellPx) / 2) - 1, cellPx, UiMuted, UiWeight.SemiBold);
        }

        for (var r = 0; r < (showGrid ? n : 0); r++)
        {
            var y = gridTop + (rowH * (r + 1));
            for (var col = 0; col < n; col++)
            {
                var m = TypeChart.Multiplier(era, types[r], types[col]);
                if (m == 1)
                {
                    continue;
                }

                var x = gridX + (colW * (col + 1));
                var (fill, ink, text) = m > 1 ? (new Rgba(70, 190, 110, 70), new Rgba(150, 235, 175), "2")
                    : m == 0 ? (new Rgba(0, 0, 0, 150), UiMuted, "0")
                    : (new Rgba(230, 90, 90, 70), new Rgba(255, 150, 150), "1/2");
                p.FillRounded(x + 1, y + 1, colW - 2, rowH - 2, 3, fill);
                var tw = p.Measure(text, cellPx, UiWeight.SemiBold).W;
                p.Text(text, x + ((colW - tw) / 2), y + ((rowH - cellPx) / 2) - 1, cellPx, ink, UiWeight.SemiBold);
            }
        }

        // Defending columns of each subject outlined: the foe in the accent, your lead in white dashes.
        foreach (var s in showGrid ? typeChartSubjects : [])
        {
            var colour = s.Role == "Foe" ? accent : UiWhite.WithAlpha(190);
            foreach (var t in s.Type1 == s.Type2 ? [s.Type1] : new[] { s.Type1, s.Type2 })
            {
                var col = types.ToList().IndexOf(t);
                if (col >= 0)
                {
                    p.StrokeRounded(gridX + (colW * (col + 1)), gridTop, colW, rowH * (n + 1), 4, 2, colour, s.Role != "Foe");
                }
            }
        }

        var ty = gridTop + (showGrid ? (rowH * (n + 1)) : 0) + (small * 0.6f); // V132-7: the text-only card keeps the same gap under the title as the grid does
        var textW = (int)innerW;
        if (blocks.Count == 0)
        {
            p.Text(p.Fit("Nothing seen yet: open this during a wild battle", textW, small), x0, ty, small, UiMuted);
        }

        foreach (var (s, lines) in blocks)
        {
            p.Text(p.Fit($"{s.Role}: {s.Name} Lv{s.Level}  ·  {TypeChart.TypesLabel(s.Type1, s.Type2)}", textW, small, UiWeight.Bold), x0, ty, small, s.Role == "Foe" ? accent : UiInk, UiWeight.Bold);
            ty += lineH;
            foreach (var line in lines)
            {
                p.Text(p.Fit(line, textW, small), x0, ty, small, UiInk.WithAlpha(220));
                ty += lineH;
            }

            ty += small * 0.4f;
        }

        if (!showGrid)
        {
            p.Text(p.Fit("The chart needs a taller window", textW, small), x0, ty, small, UiMuted);
        }

        var footer = showGrid ? "Down: attacking type  ·  Across: defending type  ·  Any menu key closes this" : "Any menu key closes this";
        p.Text(p.Fit(footer, textW, small), x0, c.Bottom - pad - small, small, UiMuted);
    }

    /// <summary>LF3-4: the Controls page below 640 px wide as a list, not a squeezed table: each action in bold with its keyboard key and pad
    /// button on one line under it (text 14/16 px, rows 36-48 px); the footer notes go when the lines need the room.</summary>
    private static void DrawControlsSheet(UiPainter p, IReadOnlyList<ControlsLine> lines, int outputWidth, int outputHeight)
    {
        var (c, pad, pitch, small, body, titlePx) = PausePanelLayout.ControlsFor(outputWidth, outputHeight, 0, lines.Count);
        var accent = UiAccent;
        var radius = 20f;
        p.Fill(0, 0, outputWidth, outputHeight, new Rgba(0, 0, 0, 90));
        p.FillRounded(c.X, c.Y, c.W, c.H, radius, UiSurface with { A = 235 });
        p.StrokeRounded(c.X, c.Y, c.W, c.H, radius, 1, UiWhite.WithAlpha(30));

        var x0 = c.X + pad;
        var innerW = (int)(c.W - (2 * pad));
        p.Text("Controls", x0, c.Y + pad, titlePx, UiInk, UiWeight.Bold);
        var titleLine = p.LineHeight(titlePx, UiWeight.Bold);
        var chipW = p.Measure("PAUSED", small, UiWeight.Bold).W + 16f;
        var chipH = MathF.Round(small * 1.7f);
        var chipY = c.Y + pad + ((titleLine - chipH) / 2);
        p.FillRounded(c.Right - pad - chipW, chipY, chipW, chipH, chipH / 2, accent);
        p.TextMiddle("PAUSED", c.Right - pad - chipW + 8f, chipY, chipH, small, UiOnAccent, UiWeight.Bold);

        var (top, rowPitch, twoLine, notes) = PausePanelLayout.ControlsSheetRows(c, pad, titlePx, small, body, lines.Count);
        // V200-23b review: one-line rows put the keys after the widest action, dropping the action to the small size before any key is cut.
        var actionCanBeBody = rowPitch >= body * 1.2f;
        var widestBody = actionCanBeBody ? lines.Select(l => (float)p.Measure(l.Action, body, UiWeight.SemiBold).W).DefaultIfEmpty(0).Max() : float.MaxValue;
        var widestSmall = lines.Select(l => (float)p.Measure(l.Action, small, UiWeight.SemiBold).W).DefaultIfEmpty(0).Max();
        var widestKeys = lines.Select(l => p.Measure(l.Keyboard, small, UiWeight.SemiBold).W + 12f + (l.Pad.Length > 0 ? 8f + p.Measure("·  " + l.Pad, small).W : 0f)).DefaultIfEmpty(0).Max();
        var (smallAction, keysX) = PausePanelLayout.ControlsSheetColumns(innerW, widestBody, widestSmall, widestKeys);
        var actionW = (int)keysX;
        for (var i = 0; i < lines.Count; i++)
        {
            var y = top + (i * rowPitch);
            if (i % 2 == 0)
            {
                p.FillRounded(x0 - 8f, y, innerW + 16f, rowPitch, 8f, UiWhite.WithAlpha(12));
            }

            // V123-5c (problem 11): action name at the body size, the keyboard key as a chip, the pad button in ink after it.
            var line = lines[i];
            if (twoLine)
            {
                var lead = MathF.Floor((rowPitch - PausePanelLayout.TwoLineRowContentPx(body, small)) / 2);
                p.Text(p.Fit(line.Action, innerW, body, UiWeight.SemiBold), x0, y + lead, body, UiInk, UiWeight.SemiBold);
                DrawKeyAndPad(p, line, x0, y + lead + 1f + (body * 1.2f), small * 1.4f, innerW, small);
            }
            else
            {
                var actionPx = smallAction ? small : body;
                p.TextMiddle(p.Fit(line.Action, actionW - 8, actionPx, UiWeight.SemiBold), x0, y, rowPitch, actionPx, UiInk, UiWeight.SemiBold);
                var keyH = MathF.Min(small * 1.5f, rowPitch - 4f);
                DrawKeyAndPad(p, line, x0 + actionW, y + ((rowPitch - keyH) / 2), keyH, innerW - actionW, small);
            }
        }

        if (notes)
        {
            var footY = c.Bottom - pad - (small * 3.2f);
            p.Text("Controller names are for an Xbox pad", x0, footY, small, UiMuted);
            p.Text("Any menu key closes this", x0, footY + (small * 1.6f), small, UiMuted);
        }
    }

    /// <summary>V123-5c: the keyboard key in a soft chip, then the pad button in ink after "·" (the chip is dropped when it does not fit).</summary>
    private static void DrawKeyAndPad(UiPainter p, ControlsLine line, float x, float y, float chipH, float maxW, int px)
    {
        var padX = 6f;
        var keyW = p.Measure(line.Keyboard, px, UiWeight.SemiBold).W;
        var chipW = keyW + (2 * padX);
        p.FillRounded(x, y, chipW, chipH, 5f, UiWhite.WithAlpha(24));
        p.StrokeRounded(x, y, chipW, chipH, 5f, 1, UiWhite.WithAlpha(34));
        p.TextMiddle(line.Keyboard, x + padX, y, chipH, px, UiInk, UiWeight.SemiBold);
        if (line.Pad.Length > 0)
        {
            var px0 = x + chipW + 8f;
            p.TextMiddle(p.Fit("·  " + line.Pad, (int)Math.Max(0, maxW - chipW - 8f), px), px0, y, chipH, px, UiInk.WithAlpha(210));
        }
    }

    internal static string? RowHintText(MenuRow row, HotkeyMap hotkeys) => row switch
    {
        MenuRow.SaveState => "Left/Right picks a slot; keeps an undo copy",
        MenuRow.LoadState => "Left/Right picks a slot; keeps an undo point",
        MenuRow.UndoLoad => "Returns to the moment before the last load",
        MenuRow.UndoSave => "Restores what the slot held before the last save",
        MenuRow.Screenshot => "Saved to Screenshots",
        MenuRow.Rewind => $"Hold {hotkeys.KeyName(HotkeyAction.Rewind)} in the game (keyboard only)",
        MenuRow.BreakReminder => $"Press {hotkeys.KeyName(HotkeyAction.Snooze)} to snooze when it shows",
        MenuRow.FocusPause => "Holds the game while another window is in front",
        MenuRow.Volume => "Left and right change it for all games",
        MenuRow.GameVolume => "Own level for this game only",
        MenuRow.MuteInBackground => "Silent while the window is behind",
        MenuRow.Cheats => "Turns all this game's codes on or off; off again next start",
        MenuRow.Nuzlocke => "Classic, Hardcore, or Custom rules for this run",
        MenuRow.EndRun => "Ends and clears the active Nuzlocke run",
        MenuRow.NuzlockeDupes or MenuRow.NuzlockeFirstEncounter or MenuRow.NuzlockeLevelCaps or MenuRow.NuzlockeNoItems =>
            "Custom Nuzlocke rule for this run",
        MenuRow.NuzlockeAddCatch => "[LB/RB] ±10 species · Accept to add",
        MenuRow.NuzlockeMarkDead => "Left/Right picks a party Pokémon · Accept to mark fainted",
        MenuRow.NuzlockeMarkRoute => "Marks the current route as used",
        MenuRow.NuzlockeUndo => "Undoes the last manual Nuzlocke fix",
        MenuRow.Controls => "Keys and buttons for this game",
        MenuRow.TypeChart => "Which types hit which, and what the foe is weak to",
        MenuRow.Eggs => "Steps left for the eggs in your party",
        MenuRow.BackToLibrary => "Keeps an auto-save",
        _ => null,
    };

    /// <summary>Task V17-4d3: one dim line under the rows about the selected row: the fast-forward speeds as chips (the chosen one in the accent),
    /// where a screenshot goes, and that Back to library keeps an auto-save.</summary>
    private void DrawRowHint(UiPainter p, MenuRow row, float x, float y, float h, float maxW, int px, float u, Rgba accent)
    {
        var hint = RowHintText(row, hotkeys);
        if (hint is not null)
        {
            p.TextMiddle(p.Fit(hint, (int)maxW, px), x, y, h, px, UiMuted);
            return;
        }

        if (row != MenuRow.FastForward)
        {
            return;
        }

        // The fast-forward speeds as small pills, the chosen one in the accent.
        var cx = x;
        var padX = MathF.Round(7 * u);
        var chipH = MathF.Round(px * 1.5f);
        var cy = y + ((h - chipH) / 2);
        foreach (var option in Enum.GetValues<FastForwardSpeed>())
        {
            var label = option == FastForwardSpeed.Unlimited ? "Max" : PlaySpeed.Label(option);
            var w = p.Measure(label, px, UiWeight.SemiBold).W + (2 * padX);
            if (cx + w > x + maxW)
            {
                break;
            }

            var chosen = speed.Setting == option;
            p.FillRounded(cx, cy, w, chipH, chipH / 2, chosen ? accent : UiWhite.WithAlpha(18));
            p.TextMiddle(label, cx + padX, cy, chipH, px, chosen ? UiOnAccent : UiInk, UiWeight.SemiBold);
            cx += w + MathF.Round(5 * u);
        }
    }

    /// <summary>Task V17-4d2, redrawn in V115-13f: the quick slot and a page of 5 numbered slots (1-5 or 6-10, following the selection;
    /// V200-24) as picture cards in one line above the footer, each
    /// with its number chip on the picture; an empty slot is a dashed card saying Empty. The slot the Save/Load row points at is
    /// ringed in the accent, and one line under the cards names it and when it was saved ("Quick · 12 minutes ago").</summary>
    private void DrawSlotStrip(UiPainter p, PausePanelLayout l, PanelRect area, Rgba accent)
    {
        RefreshSlotPictures();
        var u = l.Unit;
        var ringed = menu.Selected is MenuRow.SaveState or MenuRow.LoadState;
        var radius = MathF.Round(5 * u);
        var inset = MathF.Max(2, MathF.Round(2 * u));
        var w = l.SlotWidth;
        var th = l.SlotThumbHeight;
        var strip = menu.StripSlots;
        for (var i = 0; i < strip.Count; i++)
        {
            var slot = strip[i];
            var cx = area.X + (i * (w + l.SlotGap));
            var cy = area.Y;
            var target = ringed && slot == menu.Slot;
            if (slotPictures.TryGetValue(slot, out var picture))
            {
                p.FillRounded(cx, cy, w, th, radius, new Rgba(28, 34, 42));
                var fit = Math.Min((w - (2 * inset)) / picture.W, (th - (2 * inset)) / picture.H);
                var dst = new Sdl3.FRect { X = MathF.Round(cx + ((w - (picture.W * fit)) / 2)), Y = MathF.Round(cy + ((th - (picture.H * fit)) / 2)), W = MathF.Round(picture.W * fit), H = MathF.Round(picture.H * fit) };
                Sdl3.SDL_RenderTexture(renderer, picture.Texture, null, &dst);
                p.StrokeRounded(cx, cy, w, th, radius, 1, UiWhite.WithAlpha(35));
            }
            else
            {
                p.FillRounded(cx, cy, w, th, radius, UiWhite.WithAlpha(8));
                p.StrokeRounded(cx, cy, w, th, radius, 1, UiWhite.WithAlpha(60), dashed: true);
                // "Empty" only where it clears the number chip; a small card says it with the dashed edge alone.
                var ew = p.Measure("Empty", l.SmallPx).W;
                var chipRoom = MathF.Round(3 * u) + MathF.Round(PausePanelLayout.MinTextPx * 1.35f) + MathF.Round(4 * u);
                if (ew + (2 * chipRoom) <= w)
                {
                    p.TextMiddle("Empty", cx + ((w - ew) / 2), cy, th, l.SmallPx, UiMuted.WithAlpha(190));
                }
            }

            if (target)
            {
                var ring = MathF.Max(2, MathF.Round(2 * u));
                p.StrokeRounded(cx - ring, cy - ring, w + (2 * ring), th + (2 * ring), radius + ring, (int)ring, accent);
            }

            // The slot number chip in the picture's top-left corner.
            var label = PauseMenu.SlotLabel(slot);
            var number = label.StartsWith("Slot ", StringComparison.Ordinal) ? label[5..] : label[..1];
            var chipPx = PausePanelLayout.MinTextPx;
            var chipH = MathF.Round(chipPx * 1.35f);
            var chipW = MathF.Max(chipH, p.Measure(number, chipPx, UiWeight.Bold).W + MathF.Round(8 * u));
            var chipX = cx + MathF.Round(3 * u);
            var chipY = cy + MathF.Round(3 * u);
            p.FillRounded(chipX, chipY, chipW, chipH, chipH / 2, target ? accent : new Rgba(0, 0, 0, 170));
            var nw = p.Measure(number, chipPx, UiWeight.Bold).W;
            p.TextMiddle(number, chipX + ((chipW - nw) / 2), chipY, chipH, chipPx, target ? UiOnAccent : UiInk, UiWeight.Bold);
        }

        // The targeted slot's name and age.
        var info = PauseMenu.SlotOfCount(menu.Slot) + " · " + (slotPictures.TryGetValue(menu.Slot, out var shown) ? shown.When : "Empty");
        var infoY = area.Y + th + MathF.Round(l.SmallPx * 0.35f);
        p.Text(p.Fit(info, (int)area.W, l.SmallPx), area.X, infoY, l.SmallPx, ringed ? UiInk : UiMuted, ringed ? UiWeight.SemiBold : UiWeight.Regular);
    }

    /// <summary>Reads the slot pictures from the save-state folder (a few times a second at most) into SDL textures; a slot whose
    /// picture file changed or went away is swapped or dropped.</summary>
    private void RefreshSlotPictures()
    {
        var nowMs = clock.Elapsed.TotalMilliseconds;
        if (nowMs - slotPicturesAtMs < 500 || slotFolder.Length == 0)
        {
            return;
        }

        slotPicturesAtMs = nowMs;
        var found = GameSlots.Numbered(slotFolder, DateTimeOffset.Now).Where(s => s.ThumbnailPath is not null).ToDictionary(s => s.Slot);
        foreach (var gone in slotPictures.Keys.Where(k => !found.ContainsKey(k)).ToList())
        {
            Sdl3.SDL_DestroyTexture(slotPictures[gone].Texture);
            slotPictures.Remove(gone);
        }

        foreach (var (slot, info) in found)
        {
            try
            {
                var stamp = File.GetLastWriteTimeUtc(info.ThumbnailPath!).Ticks;
                if (slotPictures.TryGetValue(slot, out var have) && have.Stamp == stamp)
                {
                    // the picture is unchanged but "12 minutes ago" moves on
                    if (have.When != info.When || have.Label != info.Label)
                    {
                        slotPictures[slot] = have with { Label = info.Label, When = info.When };
                    }

                    continue;
                }

                if (PngReader.Decode(File.ReadAllBytes(info.ThumbnailPath!)) is not { } image)
                {
                    continue;
                }

                var bgrx = new byte[image.Rgba.Length];
                for (var p = 0; p < image.Rgba.Length; p += 4)
                {
                    bgrx[p] = image.Rgba[p + 2];
                    bgrx[p + 1] = image.Rgba[p + 1];
                    bgrx[p + 2] = image.Rgba[p];
                    bgrx[p + 3] = 255;
                }

                var tex = Sdl3.SDL_CreateTexture(renderer, Sdl3.PixelFormatXrgb8888, Sdl3.TextureAccessStreaming, image.Width, image.Height);
                if (tex == 0)
                {
                    continue;
                }

                fixed (byte* px = bgrx)
                {
                    Sdl3.SDL_UpdateTexture(tex, 0, px, image.Width * 4);
                }

                if (have is not null)
                {
                    Sdl3.SDL_DestroyTexture(have.Texture);
                }

                slotPictures[slot] = new SlotPicture(tex, image.Width, image.Height, stamp, info.Label, info.When);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a picture that cannot be read shows as Empty
            }
        }
    }

    private void Fill(float x, float y, float w, float h, byte r, byte g, byte b, byte a)
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, r, g, b, a);
        var rect = new Sdl3.FRect { X = x, Y = y, W = w, H = h };
        Sdl3.SDL_RenderFillRect(renderer, &rect);
    }

    /// <summary>Task V131-2: a dark pill with the two reminder lines near the bottom of the game picture.</summary>
    private void DrawBreakReminder(float vw, float vh)
    {
        var lines = breakTracker.Lines(hotkeys.KeyName(HotkeyAction.Snooze));
        var width = (lines.Max(l => l.Length) * 8) + 12;
        var pill = new Sdl3.FRect { X = (vw - width) / 2, Y = vh - 34, W = width, H = 28 };
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, 10, 12, 16, 210);
        Sdl3.SDL_RenderFillRect(renderer, &pill);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
        Text(lines[0], vw, vh - 30, 255, 220, 80, centered: true);
        Text(lines[1], vw, vh - 20, 255, 255, 255, centered: true);
    }

    private void Text(string text, float viewWidth, float y, byte r, byte g, byte b, bool centered) =>
        DrawText(text, centered ? (viewWidth - (text.Length * 8)) / 2 : 0, y, r, g, b);

    private void DrawText(string text, float x, float y, byte r = 255, byte g = 255, byte b = 255)
    {
        Sdl3.SDL_SetRenderDrawColor(renderer, r, g, b, 255);
        Sdl3.SDL_RenderDebugText(renderer, x, y, text);
    }


    private void Render(LibretroCore core, string? captureTo)
    {
        var renderStartMs = clock.Elapsed.TotalMilliseconds;
        var hasOverride = overrideFrameBytes is { Length: > 0 } && overrideFrameMeta.Width > 0 && overrideFrameMeta.Height > 0;
        var w = hasOverride ? overrideFrameMeta.Width : core.LastFrameWidth;
        var h = hasOverride ? overrideFrameMeta.Height : core.LastFrameHeight;
        var pitch = hasOverride ? overrideFrameMeta.Pitch : core.LastFramePitch;
        var pixelFormat = hasOverride ? overrideFrameMeta.Format : core.PixelFormat;
        if (w == 0 || h == 0)
        {
            return;
        }

        if (texture == 0 || textureShape != (w, h, pixelFormat))
        {
            if (texture != 0)
            {
                Sdl3.SDL_DestroyTexture(texture);
            }

            var format = pixelFormat switch
            {
                0 => Sdl3.PixelFormatXrgb1555,
                1 => Sdl3.PixelFormatXrgb8888,
                _ => Sdl3.PixelFormatRgb565,
            };
            texture = Sdl3.SDL_CreateTexture(renderer, format, Sdl3.TextureAccessStreaming, (int)w, (int)h);
            // V200-25b: the scale mode is set per draw route (SetGameTextureMode); a new texture starts unknown.
            gameTextureMode = -1;
            textureShape = (w, h, pixelFormat);
        }

        var frameBytes = hasOverride ? overrideFrameBytes.AsSpan() : core.LastFrameBytes();
        if (gbPalette is not null && frameBytes.Length > 0)
        {
            // Task V1201-3: recolour the four greys for the texture only; the core's own frame (and screenshots of it) stay as drawn.
            if (paletteScratch.Length < frameBytes.Length)
            {
                paletteScratch = new byte[frameBytes.Length];
            }

            GbPalettes.Remap(frameBytes, paletteScratch, (int)w, (int)h, (int)pitch, pixelFormat, gbPalette);
            frameBytes = paletteScratch;
        }

        fixed (byte* pixels = frameBytes)
        {
            Sdl3.SDL_UpdateTexture(texture, 0, pixels, (int)pitch);
        }

        Sdl3.SDL_GetRenderOutputSize(renderer, out var ow, out var oh);
        var panelPx = HudRail.Width(ow, oh, PanelColumnsWanted() > 0);
        if (ow - panelPx < (int)w)
        {
            panelPx = 0; // too narrow to leave the game its own width: the rail hides itself
        }
        if (ds is not null && ds.Geometry.IsStackedFrame(w, h))
        {
            RenderDsScreens(ow - panelPx, oh);
        }
        else
        {
            RenderSingle(w, h, ow - panelPx, oh);
        }

        if (panelPx > 0)
        {
            DrawLivePanel(ow - panelPx, oh, panelPx);
            WriteStreamPng(ow - panelPx, oh, panelPx);
        }

        DrawOverlays(ow, oh, panelPx);
        if (captureTo is not null)
        {
            CaptureWindow(captureTo);
        }

        Sdl3.SDL_RenderPresent(renderer);
        presents++;
        var nowMs = clock.Elapsed.TotalMilliseconds;
        if (nowMs >= pacingFromMs)
        {
            presentsMeasured++;
        }

        if (lastPresentMs >= 0 && captureTo is null)
        {
            var gap = nowMs - lastPresentMs;
            worstPresentGapMs = Math.Max(worstPresentGapMs, gap);
            if (gap > 25)
            {
                presentGapsOver25Ms++;
            }

            // Task V200-20: only a gap between two normal-speed, unpaused presents, both after any benchmark warm-up.
            if (presentIsNormal && lastPresentNormal && lastPresentMs >= pacingFromMs)
            {
                pacing.Add(gap);
            }
        }

        lastPresentMs = nowMs;
        lastPresentNormal = presentIsNormal && captureTo is null;
        stall.Add("render+present", nowMs - renderStartMs);
        stall.Present(nowMs, emulatedFrames);
    }

    /// <summary>Task D1-3: cuts the top and touch screens out of melonDS's stacked frame and draws each where the
    /// current DS layout puts it (whole-number scale, black around them).</summary>
    private void RenderDsScreens(int ow, int oh)
    {
        var placement = ds!.Place(ow, oh);
        var shape = (ds.Layout, ds.Swapped);
        if (placement != dsPlacement || (ow, oh) != lastOutput || shape != lastDsShape)
        {
            var scale = (placement.Screen1 ?? placement.Screen2)?.Scale ?? 0;
            scaleChanges.Add($"{ow}x{oh} -> DS {ds.Label}/{ds.SwapLabel} {scale}x top {Describe(placement.Screen1)} touch {Describe(placement.Screen2)}");
            dsPlacement = placement;
            lastOutput = (ow, oh);
            lastDsShape = shape;
            lastFit = new ScalePlan(0, 0, ow, oh, scale, 1, false);
        }

        Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
        Sdl3.SDL_RenderClear(renderer);
        DrawScreenBorder(ow, oh, placement);
        SetGameTextureMode(SmoothingScaleMode);
        DrawScreen(1, placement.Screen1);
        DrawScreen(2, placement.Screen2);
    }

    /// <summary>Task V1201-4: the border around the whole two-screen area (the bounding box of both screens).</summary>
    private void DrawScreenBorder(int ow, int oh, DualScreenPlacement placement)
    {
        if (screenBorder is null)
        {
            return;
        }

        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, scale = 1;
        static void Include(ScreenPlacement? p, ref int x0, ref int y0, ref int x1, ref int y1, ref int scale)
        {
            if (p is not { } s)
            {
                return;
            }

            x0 = Math.Min(x0, s.X);
            y0 = Math.Min(y0, s.Y);
            x1 = Math.Max(x1, s.X + s.Width);
            y1 = Math.Max(y1, s.Y + s.Height);
            scale = Math.Max(scale, s.Scale);
        }

        Include(placement.Screen1, ref x0, ref y0, ref x1, ref y1, ref scale);
        Include(placement.Screen2, ref x0, ref y0, ref x1, ref y1, ref scale);

        if (x1 > x0 && y1 > y0)
        {
            FillScreenBorder(ow, oh, new PictureRect(x0, y0, x1 - x0, y1 - y0), scale);
        }
    }

    /// <summary>Task V1201-4: fills the border rectangles (opaque, only in the empty space around the picture, never over it).</summary>
    private void FillScreenBorder(int ow, int oh, PictureRect picture, int unit)
    {
        // Review V1201-6 finding 4: the rectangle list only changes with the window or picture, so build it once, not every frame.
        var key = (ow, oh, picture, unit);
        if (borderRects is null || borderRectsKey != key)
        {
            borderRects = ScreenBorders.Rects(screenBorder, ow, oh, picture, unit);
            borderRectsKey = key;
        }

        foreach (var r in borderRects)
        {
            Sdl3.SDL_SetRenderDrawColor(renderer, (byte)(r.Colour >> 16), (byte)(r.Colour >> 8), (byte)r.Colour, 255);
            var rect = new Sdl3.FRect { X = r.X, Y = r.Y, W = r.W, H = r.H };
            Sdl3.SDL_RenderFillRect(renderer, &rect);
        }
    }

    private IReadOnlyList<BorderRect>? borderRects;
    private (int, int, PictureRect, int) borderRectsKey;

    private (DsLayoutChoice, bool)? lastDsShape;

    private static string Describe(ScreenPlacement? p) => p is { } s ? $"({s.X},{s.Y}) {s.Width}x{s.Height}" : "hidden";

    private void DrawScreen(int screen, ScreenPlacement? placement)
    {
        if (placement is not { } p)
        {
            return;
        }

        var (sx, sy, sw, sh) = ds!.Geometry.SourceRect(screen);
        var src = new Sdl3.FRect { X = sx, Y = sy, W = sw, H = sh };
        var dst = new Sdl3.FRect { X = p.X, Y = p.Y, W = p.Width, H = p.Height };
        Sdl3.SDL_RenderTexture(renderer, texture, &src, &dst);
    }

    /// <summary>One game picture (GB/GBC/GBA, 3DS) in the window. V200-25b: placed and routed by the handheld look
    /// (DisplayScaling.Place / Route); Whole pixels, the default and every non-handheld system, is today's draw exactly.</summary>
    private void RenderSingle(uint w, uint h, int ow, int oh)
    {
        var mode = lookFailed ? ScaleMode.WholePixels : look.Scale;
        var plan = DisplayScaling.Place(mode, (int)w, (int)h, ow, oh);
        var route = DisplayScaling.Route(mode, displayFilter, plan, (int)w, (int)h, lookFailed);
        if (plan != lastFit || (ow, oh) != lastOutput)
        {
            scaleChanges.Add(mode == ScaleMode.WholePixels
                ? $"{ow}x{oh} -> {plan.Unit}x at ({plan.X},{plan.Y}) {plan.W}x{plan.H}"
                : $"{ow}x{oh} -> {HandheldLook.Label(mode)} {route.Path} k{route.K} at ({plan.X},{plan.Y}) {plan.W}x{plan.H}");
            lastFit = plan;
            lastOutput = (ow, oh);
        }

        var dst = new Sdl3.FRect { X = plan.X, Y = plan.Y, W = plan.W, H = plan.H };
        Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
        Sdl3.SDL_RenderClear(renderer);
        FillScreenBorder(ow, oh, new PictureRect(plan.X, plan.Y, plan.W, plan.H), plan.Unit);
        switch (route.Path)
        {
            case LookPath.Target:
                if (!DrawThroughTarget((int)w, (int)h, route.K, &dst))
                {
                    RenderSingle(w, h, ow, oh); // the look is off now (LookOff): this frame is redrawn Direct, never black
                }

                break;
            case LookPath.DirectLinear:
                SetGameTextureMode(Sdl3.ScaleModeLinear);
                Sdl3.SDL_RenderTexture(renderer, texture, null, &dst);
                break;
            default:
                SetGameTextureMode(SmoothingScaleMode);
                Sdl3.SDL_RenderTexture(renderer, texture, null, &dst);
                DrawDisplayFilter((int)w, (int)h, plan.Unit, plan.X, plan.Y);
                break;
        }

        if (pendingLookOff is { } why)
        {
            pendingLookOff = null;
            LookOff(why);
            RenderSingle(w, h, ow, oh); // this frame again with the old rectangles, Whole pixels
        }
    }

    /// <summary>Task V19-5: the LCD grid or CRT scanlines, drawn over the finished game picture only (never over the live panel or the
    /// menus, which are drawn after it, and never into the core's frame). V200-25b: at <paramref name="unit"/> from (x, y): the window
    /// rectangle for Whole pixels, or (0, 0) inside the look target.</summary>
    private void DrawDisplayFilter(int srcW, int srcH, int unit, int x, int y)
    {
        if (DrawLcdMask(srcW, srcH, unit, x, y))
        {
            return; // V200-25b S4: the LCD filter from 3x up is the tiled mask
        }

        var rects = DisplayFilter.Overlay(displayFilter, srcW, srcH, unit, x, y);
        if (rects.Count == 0)
        {
            return;
        }

        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        var lastAlpha = -1;
        foreach (var r in rects)
        {
            if (r.Alpha != lastAlpha)
            {
                Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, r.Alpha);
                lastAlpha = r.Alpha;
            }

            var rect = new Sdl3.FRect { X = r.X, Y = r.Y, W = r.W, H = r.H };
            Sdl3.SDL_RenderFillRect(renderer, &rect);
        }
    }

    /// <summary>Reads back what the renderer actually drew (letterbox + scaled frame) as a PNG.</summary>
    private void CaptureWindow(string path, nint rect = 0)
    {
        var surface = Sdl3.SDL_RenderReadPixels(renderer, rect);
        if (surface is null)
        {
            report.Add("window capture failed: " + Sdl3.GetError());
            return;
        }

        var converted = Sdl3.SDL_ConvertSurface(surface, Sdl3.PixelFormatXrgb8888);
        Sdl3.SDL_DestroySurface(surface);
        if (converted is null)
        {
            report.Add("window capture convert failed: " + Sdl3.GetError());
            return;
        }

        var bytes = new ReadOnlySpan<byte>((void*)converted->Pixels, converted->Pitch * converted->H);
        File.WriteAllBytes(path, FrameBufferPng.Encode(bytes, (uint)converted->W, (uint)converted->H, (nuint)converted->Pitch, 1));
        Sdl3.SDL_DestroySurface(converted);
    }

}
