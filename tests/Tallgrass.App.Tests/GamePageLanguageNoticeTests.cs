using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>V200-36: the game page says "live tracking does not support this language yet" for a tracked game in another language, before
/// any run starts; it never blocks Play. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class GamePageLanguageNoticeTests : HeadlessTestBase
{
    private static string LibraryWithPlatinum(string code)
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-lang-").FullName;
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON PL").CopyTo(header, 0x00);
        System.Text.Encoding.ASCII.GetBytes(code).CopyTo(header, 0x0C);
        header[0x15C] = 0x56; header[0x15D] = 0xCF; // logo CRC (RomInfo.Identify's NDS check)
        var source = Path.Combine(dir, "platinum.nds.src");
        File.WriteAllBytes(source, header);
        var library = Path.Combine(dir, "library");
        new LibraryImporter(library).Import(source, _ => false);
        return library;
    }

    private static TextBlock? Notice(MainWindow window) =>
        window.FindControl<StackPanel>("GameDetails")!.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "LanguageNotice");

    [Fact]
    public async Task AGermanCodeShowsTheLanguageNoticeAndPlayStillWorks()
    {
        await Session.Dispatch(() =>
        {
            var library = LibraryWithPlatinum("CPUD");
            Assert.Equal("CPUD", new LibraryImporter(library).ReadManifest().Single().GameCode);
            var launched = new List<LibraryEntry>();
            var window = new MainWindow(library, launched.Add);
            window.Show();
            window.SelectCard(0);
            var notice = Notice(window);
            Assert.NotNull(notice);
            Assert.True(notice.IsVisible);
            Assert.Contains("live tracking does not support this language yet", notice.Text, StringComparison.OrdinalIgnoreCase);
            window.GameContinueButton!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Single(launched);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AKnownCodeShowsNoLanguageNotice()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(LibraryWithPlatinum("CPUE"), _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.NotNull(window.GameContinueButton);
            Assert.Null(Notice(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
