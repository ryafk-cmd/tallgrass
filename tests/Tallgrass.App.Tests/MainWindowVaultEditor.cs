using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowVaultEditorSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V121-7: the Vault editor panel (Edit a copy) in the Vault page, on the same scratch library as the Vault view
/// tests. The Pokemon is Red's Charmander deposited through the page; the Core rules are in VaultEditorTests.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowVaultEditorTests : HeadlessTestBase
{
    [Fact]
    public async Task TheEditButtonIsOnlyThereWhenTheEditorIsOn()
    {
        await Session.Dispatch(() =>
        {
            Assert.False(EditorFixture(editor: false).View.EditButtonShown);
            Assert.True(EditorFixture().View.EditButtonShown);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EditingTheNicknameReRunsTheLegalityCheckAndSavingMakesACopy()
    {
        await Session.Dispatch(async () =>
        {
            var (view, id, library) = EditorFixture();
            var original = File.ReadAllBytes(new VaultStore(library).PathFor(VaultService.List(library).Single()));

            view.PressEdit();
            var panel = view.Editor!;
            Assert.NotNull(panel);
            Assert.False(panel.SaveEnabled, "nothing changed yet");
            panel.SetNickname("EMBER");
            Assert.True(panel.SaveEnabled, string.Join(" | ", panel.LegalityTexts));
            Assert.NotEmpty(panel.LegalityTexts);

            await panel.PressSave();

            Assert.Null(view.Editor);
            var entries = VaultService.List(library);
            Assert.Equal(2, entries.Count);
            var copy = entries.Single(e => e.Id != id);
            Assert.Equal(id, copy.CopiedFrom);
            Assert.Equal("EMBER", copy.Nickname);
            Assert.Equal(original, File.ReadAllBytes(new VaultStore(library).PathFor(entries.Single(e => e.Id == id))));
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda would bind to Dispatch(Action))
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CancelAsksTwiceWhenTheFormIsDirtyAndKeepsTheVaultAsItWas()
    {
        await Session.Dispatch(() =>
        {
            var (view, _, library) = EditorFixture();
            view.PressEdit();
            var panel = view.Editor!;
            panel.SetNickname("EMBER");

            panel.PressCancel();
            Assert.NotNull(view.Editor);
            var firstText = panel.CancelText;
            panel.PressCancel();

            Assert.Null(view.Editor);
            Assert.NotEmpty(firstText);
            Assert.Single(VaultService.List(library));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGenerationOnePokemonSaysItCannotHoldAnItemOrEarnARibbon()
    {
        await Session.Dispatch(() =>
        {
            var (view, _, _) = EditorFixture();
            view.PressEdit();
            var texts = view.Editor!.Texts;

            Assert.Contains("Pokémon in this game cannot hold an item.", texts);
            Assert.Contains("This Pokémon cannot earn a ribbon in its games.", texts);
            Assert.Empty(view.Editor.RibbonNames);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CancelWithNothingChangedClosesAtOnce()
    {
        await Session.Dispatch(() =>
        {
            var (view, _, library) = EditorFixture();
            view.PressEdit();
            view.Editor!.PressCancel();

            Assert.Null(view.Editor);
            Assert.Single(VaultService.List(library));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EditWithNothingSelectedSaysWhatToDo()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewEditorView(library);
            view.PressEdit();

            Assert.Null(view.Editor);
            Assert.Contains("Click a Pokémon in the Vault first", view.StatusText);
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowVaultEditorTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowVaultEditorSupport
{
    internal static readonly DateTimeOffset EditorNow = new(2026, 10, 10, 9, 0, 0, TimeSpan.Zero);

    internal static VaultView NewEditorView(string library, bool editor = true) =>
        new(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, editor: editor, now: () => EditorNow);

    /// <summary>A view with Red's Charmander already in the Vault and selected; returns the view and the entry's id.</summary>
    internal static (VaultView View, string Id, string Library) EditorFixture(bool editor = true)
    {
        var (library, red, _) = Scratch();
        var view = NewEditorView(library, editor);
        view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
        view.MoveTo(new SlotRef(red, 0, 0), new VaultListRef());
        var id = VaultService.List(library).Single().Id;
        view.ClickRef(new VaultItemRef(id));
        return (view, id, library);
    }
}
