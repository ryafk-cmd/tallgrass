using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.VaultViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task LF2-5 step d3: the Game page with a real party of six. No owner save in test-games/ has a party (FireRed's .sav is
/// blank, the Platinum fixture is 4 minutes in), so this builds a Gen 1 save with PKHeX and draws the page at the QA widths; the
/// pictures (test-results/visual/game-party-*.png) are the on-screen check of the 7/5 split and the party detail in the hero.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class GamePagePartyTests : HeadlessTestBase
{
    [Fact]
    public async Task GamePageWithAFullPartyPutsItBesideTheSavesAndTheDetailInTheHero()
    {
        var outDir = QaOutDir();
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            // The synthetic ROM matches no known dump, so it imports as a hack; file it as retail so the hero names the save's place (LF2-5).
            var entry = new LibraryImporter(library).ReadManifest().Single() with { IsHack = false };
            VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
            var rom = Path.Combine(library, entry.LibraryFileName);
            var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
            (ushort Species, byte Level)[] party = [(6, 36), (25, 30), (131, 28), (143, 31), (65, 29), (135, 27)];
            for (var i = 0; i < party.Length; i++)
            {
                sav.SetPartySlotAtIndex(Mon(sav, party[i].Species, party[i].Level, 33), i);
            }

            var bytes = sav.Write().ToArray();
            bytes[0x30C1] = 0xFF; // empty current-box list terminator, so SaveUtil detects the synthetic save (knowledge/ui-map.md)
            bytes[0x260A] = 51; // wCurMap: Viridian Forest
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), bytes);
            var states = LibrarySavePaths.StatesFolderFor(rom, entry.System, false);
            Directory.CreateDirectory(states);
            File.WriteAllBytes(Path.Combine(states, "slot0.state"), [1, 2, 3]);
            Assert.Equal(6, GameParty.FromGame(entry.System, rom).Count);

            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Classic, "1.7.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1500, 900), (1100, 720) })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.SelectCard(0);
                    window.UpdateLayout();
                    Assert.Contains(window.PartyLines, l => l.Contains("Charizard"));
                    Assert.DoesNotContain(window.GameDetails.Children, c => c.Name == "StartZone"); // a party is something to show
                    Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Viridian Forest"); // "Last save" place
                    // V200-14 step 2.3: the party is on the Pokémon tab and the saves on the Saves tab, so each spans the row on its own.
                    Assert.Equal((0, 0), window.GameColumnsOf);

                    Assert.False(window.PartyDetailInHero); // V200-11: the hero's right side is the game's art at every width

                    // The right-hand card of each grid ends flush with its panel (no trailing per-card margin), so it lines up with the hero edge.
                    // V200-6: the state timeline is always on (Classic too), so the saves panel lists the one state there is, Slot0.
                    foreach (var (hostName, cardName, tab) in new[] { ("PartyPanelHost", "Party2", GameTab.Pokemon), ("SavesPanelHost", "Slot0", GameTab.Saves) })
                    {
                        window.SelectGameTab(tab);
                        window.UpdateLayout();
                        var host = window.GameDetails.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == hostName);
                        var card = host.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == cardName);
                        Assert.Equal(host.Bounds.Width, card.TranslatePoint(new Point(card.Bounds.Width, 0), host)!.Value.X, tolerance: 1.5); // layout rounding
                    }

                    // C4: in Light the type names on the party cards read at 4.5:1 on their tinted chip over the darkest card surface (pale
                    // Electric/Ice/Normal were ~1.5:1); in the hero's Dark scope the detail chip keeps the type's own colour.
                    string[] types = ["Fire", "Flying", "Electric", "Water", "Ice", "Normal", "Psychic"];
                    var partyHost = window.GameDetails.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "PartyPanelHost");
                    var chipTexts = partyHost.GetLogicalDescendants().OfType<TextBlock>().Where(t => types.Contains(t.Text)).ToList();
                    Assert.True(chipTexts.Count >= 7);
                    foreach (var text in chipTexts.Where(t => t.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light))
                    {
                        var fg = ((Avalonia.Media.SolidColorBrush)text.Foreground!).Color;
                        var chipBack = ((Avalonia.Media.SolidColorBrush)((Border)text.Parent!).Background!).Color;
                        var under = Contrast.Over($"#{chipBack.A:X2}{chipBack.R:X2}{chipBack.G:X2}{chipBack.B:X2}", "#E3E9E5");
                        Assert.True(Contrast.Ratio($"#{fg.R:X2}{fg.G:X2}{fg.B:X2}", under) >= 4.5, $"{text.Text} chip in Light");
                    }

                    Assert.Equal(theme == ThemeChoice.Light, chipTexts.Any(t => t.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light));

                    window.SelectGameTab(GameTab.Pokemon);
                    SaveQaFrame(window, Path.Combine(outDir, $"game-party-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
