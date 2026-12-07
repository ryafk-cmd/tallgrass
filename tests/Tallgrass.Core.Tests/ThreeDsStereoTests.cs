using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V13-6: the 3DS 3D modes (options, side-by-side frame and touch), the pause menu row and the saved choice.</summary>
public class ThreeDsStereoTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-stereo-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Azahar's side-by-side touch path at the pinned tag, step by step: pointer -> frame pixel (mouse_tracker.cpp),
    /// the tracker's own inside-check (either eye's squeezed copy), its clamp to the 2D bottom screen (left 40, right
    /// 360) and GetPressedPosition, then EmuWindow::TouchPressed (inside-check again, minus half the frame for the right
    /// eye, scaled over the squeezed width). Returns the touch-screen pixel the game sees, or null for no touch.
    /// </summary>
    private static (int X, int Y)? AzaharSideBySideTouch(short pointerX, short pointerY)
    {
        if (pointerX == 0 && pointerY == 0)
        {
            return null;
        }

        const int width = ThreeDsScreens.FrameWidth, left = ThreeDsScreens.BottomX, right = left + ThreeDsScreens.BottomWidth, top = ThreeDsScreens.ScreenHeight, bottom = top * 2;
        static bool Inside(int x, int y) =>
            y >= top && y < bottom && ((x >= left / 2 && x < right / 2) || (x >= (left / 2) + (width / 2) && x < (right / 2) + (width / 2)));

        var newX = ThreeDsScreens.FramePixelOf(pointerX, width);
        var newY = ThreeDsScreens.FramePixelOf(pointerY, ThreeDsScreens.FrameHeight);
        if (!Inside(newX, newY))
        {
            return null;
        }

        var fx = left + Math.Clamp(Math.Clamp(newX, left, right) - left, 0, ThreeDsScreens.BottomWidth);
        var fy = top + Math.Clamp(Math.Clamp(newY, top, bottom) - top, 0, ThreeDsScreens.ScreenHeight);
        if (!Inside(fx, fy))
        {
            return null;
        }

        if (fx >= width / 2)
        {
            fx -= width / 2;
        }

        // hid.cpp: static_cast<u16>(touch * screen size); the float truncation can drop a pixel (2D does the same).
        var touchX = (float)(fx - (left / 2)) / ((right / 2) - (left / 2));
        var touchY = (float)(fy - top) / (bottom - top);
        return ((int)(touchX * ThreeDsScreens.BottomWidth), (int)(touchY * ThreeDsScreens.ScreenHeight));
    }

    [Fact]
    public void SideBySideTouchReachesEveryColumnToWithinTwoPixels()
    {
        var columns = new HashSet<int>();
        for (var y = 0; y < ThreeDsScreens.ScreenHeight; y++)
        {
            for (var x = 0; x < ThreeDsScreens.BottomWidth; x++)
            {
                var (px, py) = DualScreenGeometry.ThreeDsSideBySide3D.FramePointer(x, y);
                var touch = AzaharSideBySideTouch(px, py);
                Assert.NotNull(touch);
                Assert.InRange(touch.Value.X, x - 2, x);
                Assert.InRange(touch.Value.Y, y - 1, y);
                columns.Add(touch.Value.X);
            }
        }

        // Both edges land, and the screen is covered in steps of 2 (160 frame pixels for 320 columns).
        Assert.Contains(0, columns);
        Assert.Contains(318, columns);
        Assert.True(columns.Count >= 159, $"only {columns.Count} distinct columns");
    }

    [Fact]
    public void SideBySideLeftEyeCopyAloneCannotReachTheLeftEdge()
    {
        // Why the pointer switches copies: aiming at the left eye's copy for column 10 lands on column 40 (the tracker's clamp).
        var leftCopyX = (short)Math.Floor((((ThreeDsScreens.BottomX / 2) + 5 + 0.5) * (0x7fff * 2) / ThreeDsScreens.FrameWidth) - 0x7fff);
        var (_, py) = DualScreenGeometry.ThreeDsSideBySide3D.FramePointer(10, 100);
        Assert.Equal((40, 100), AzaharSideBySideTouch(leftCopyX, py));
    }

    [Fact]
    public void SideBySideKeepsTheFrameAndShownSizesButCutsTheSqueezedTouchScreen()
    {
        var sbs = DualScreenGeometry.ThreeDsSideBySide3D;
        Assert.True(sbs.IsStackedFrame(400, 480));
        Assert.Equal((0, 0, 400, 240), sbs.SourceRect(1));
        Assert.Equal((20, 240, 160, 240), sbs.SourceRect(2));
        Assert.Equal((400, 240), sbs.Size(1));
        Assert.Equal((320, 240), sbs.Size(2));
        Assert.Equal((320, 240), DualScreenGeometry.ThreeDs.Size(2));

        // Same shown sizes, so every layout places the screens exactly where 2D does.
        foreach (var layout in Enum.GetValues<DsLayoutChoice>())
        {
            var flat = new DsViewState(DualScreenGeometry.ThreeDs);
            var threeD = new DsViewState(sbs);
            while (flat.Layout != layout)
            {
                flat.Cycle();
                threeD.Cycle();
            }

            Assert.Equal(flat.WindowSize(2), threeD.WindowSize(2));
            Assert.Equal(flat.Place(800, 960), threeD.Place(800, 960));
        }
    }

    [Fact]
    public void EachModePicksItsGeometry()
    {
        Assert.Same(DualScreenGeometry.ThreeDs, DualScreenGeometry.ThreeDsFor(StereoMode.Off));
        Assert.Same(DualScreenGeometry.ThreeDs, DualScreenGeometry.ThreeDsFor(StereoMode.Anaglyph));
        Assert.Same(DualScreenGeometry.ThreeDsSideBySide3D, DualScreenGeometry.ThreeDsFor(StereoMode.SideBySide));
    }

    [Fact]
    public void CoreOptionsPerMode()
    {
        Assert.Equal("off", AzaharCoreOptions.Variables[AzaharCoreOptions.Render3dKey]);
        Assert.Equal("0", AzaharCoreOptions.Variables[AzaharCoreOptions.Factor3dKey]);
        Assert.Equal(("off", "0"), Pair(StereoMode.Off));
        Assert.Equal(("anaglyph", "100"), Pair(StereoMode.Anaglyph));
        Assert.Equal(("side-by-side", "100"), Pair(StereoMode.SideBySide));

        static (string, string) Pair(StereoMode mode)
        {
            var o = AzaharCoreOptions.Stereo(mode);
            return (o[AzaharCoreOptions.Render3dKey], o[AzaharCoreOptions.Factor3dKey]);
        }
    }

    [Fact]
    public void SettingCyclesBothWaysAndParsesItsOwnNames()
    {
        var s = new StereoSetting();
        Assert.Equal(StereoMode.Off, s.Mode);
        s.Cycle();
        Assert.Equal(StereoMode.Anaglyph, s.Mode);
        s.Cycle();
        Assert.Equal(StereoMode.SideBySide, s.Mode);
        s.Cycle();
        Assert.Equal(StereoMode.Off, s.Mode);
        s.Cycle(-1);
        Assert.Equal(StereoMode.SideBySide, s.Mode);

        foreach (var mode in Enum.GetValues<StereoMode>())
        {
            Assert.Equal(mode, StereoSetting.Parse(StereoSetting.Name(mode)));
        }

        Assert.Equal(StereoMode.SideBySide, StereoSetting.Parse("sidebyside"));
        Assert.Equal(StereoMode.Off, StereoSetting.Parse("hologram"));
        Assert.Equal(StereoMode.Off, StereoSetting.Parse("7"));
        Assert.Equal(StereoMode.Off, StereoSetting.Parse(null));
    }

    [Fact]
    public void ThreeDsMenuHasA3DRowThatStepsTheMode()
    {
        var stereo = new StereoSetting();
        var menu = new PauseMenu(new PlaySpeed(), new DsViewState(DualScreenGeometry.ThreeDs), stereo);
        var labels = menu.Labels();
        Assert.Equal("3D: Off", labels[^2]);
        Assert.Equal("Back to library", labels[^1]);

        while (menu.Selected != MenuRow.Stereo3D)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.StereoChanged, menu.Handle(MenuInput.Right));
        Assert.Equal(StereoMode.Anaglyph, stereo.Mode);
        Assert.Equal("3D: Anaglyph (red/cyan)", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.StereoChanged, menu.Handle(MenuInput.Accept));
        Assert.Equal("3D: Side by side", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.StereoChanged, menu.Handle(MenuInput.Left));
        Assert.Equal(StereoMode.Anaglyph, stereo.Mode);
    }

    [Fact]
    public void DsMenuHasNo3DRow()
    {
        var menu = new PauseMenu(new PlaySpeed(), new DsViewState());
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("3D", StringComparison.Ordinal));
        Assert.Equal(8, menu.Labels().Count);
    }

    [Fact]
    public void StoreDefaultsToOffAndRemembersTheChoice()
    {
        var store = new PlayerSettingsStore(root);
        Assert.Equal(StereoMode.Off, store.ReadStereo());
        Assert.False(File.Exists(store.Path));

        store.SaveStereo(StereoMode.SideBySide);
        Assert.Equal(StereoMode.SideBySide, new PlayerSettingsStore(root).ReadStereo());
        Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(store.Path));

        store.SaveStereo(StereoMode.Anaglyph);
        Assert.Equal(StereoMode.Anaglyph, new PlayerSettingsStore(root).ReadStereo());
    }

    [Fact]
    public void SettingsFileFromTheDiscordEraStillReadsAndKeepsTheOtherChoices()
    {
        var store = new PlayerSettingsStore(root);
        File.WriteAllText(store.Path, "{\"schemaVersion\":4,\"data\":{\"Stereo3D\":\"SideBySide\",\"LivePanel\":true,\"QuickReset\":false,\"DiscordStatus\":true}}");
        Assert.Equal(StereoMode.SideBySide, store.ReadStereo());
        Assert.True(store.ReadLivePanel());
        Assert.False(File.Exists(store.Path + ".corrupt"));
    }

    [Fact]
    public void DamagedSettingsFileReadsAsOffAndIsMovedAside()
    {
        var store = new PlayerSettingsStore(root);
        File.WriteAllText(store.Path, "{ not json");
        Assert.Equal(StereoMode.Off, store.ReadStereo());
        Assert.True(File.Exists(store.Path + ".corrupt"));

        store.SaveStereo(StereoMode.SideBySide);
        Assert.Equal(StereoMode.SideBySide, store.ReadStereo());
    }

    [Fact]
    public void LibraryRootIsTheFolderWithLibraryJsonAboveTheSystemFolder()
    {
        var lib = Path.Combine(root, "Library");
        var system = Directory.CreateDirectory(Path.Combine(lib, "Nintendo3DS")).FullName;
        var rom = Path.Combine(system, "Sun.3ds");
        Assert.Equal(system, LibraryPaths.RootFor(rom));

        File.WriteAllText(Path.Combine(lib, "library.json"), "{}");
        Assert.Equal(lib, LibraryPaths.RootFor(rom));
        Assert.Equal(lib, LibraryPaths.RootFor(Path.Combine(lib, "Red.gb")));
    }

    [Fact]
    public void BackupAndMigrationCoverTheSettingsFile()
    {
        new PlayerSettingsStore(root).SaveStereo(StereoMode.Anaglyph);
        Assert.Contains(Path.Combine(root, PlayerSettingsStore.FileName), LibraryMigrator.ManifestPaths(root));

        var backup = LibraryBackup.Create(root, "v13-6");
        Assert.True(File.Exists(Path.Combine(backup, PlayerSettingsStore.FileName)));
        new PlayerSettingsStore(root).SaveStereo(StereoMode.Off);
        LibraryBackup.Restore(root, backup);
        Assert.Equal(StereoMode.Anaglyph, new PlayerSettingsStore(root).ReadStereo());
    }
}
