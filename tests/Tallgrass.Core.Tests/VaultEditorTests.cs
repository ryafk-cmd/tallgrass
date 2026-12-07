using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V121-6: the Vault editor works on a COPY. The Pokemon are legal wild encounters made by PKHeX's own encounter
/// generator (Gold Sentret, Ruby Poochyena, Platinum Starly), stored the way Deposit stores them.</summary>
public class VaultEditorTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 10, 9, 0, 0, TimeSpan.FromHours(11));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-vaultedit-").FullName;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>The first wild encounter PKHeX finds for <paramref name="species"/> in <paramref name="version"/>, as an English
    /// Pokemon caught by trainer TESTER.</summary>
    internal static PKM Wild(PKM template, ushort species, GameVersion version)
    {
        template.Species = species;
        var encounter = EncounterMovesetGenerator.GenerateEncounters(template, ReadOnlyMemory<ushort>.Empty, [version])
            .First(e => e.GetType().Name.StartsWith("EncounterSlot", StringComparison.Ordinal));
        var trainer = new SimpleTrainerInfo(version) { OT = "TESTER", TID16 = 12345, SID16 = 54321, Language = (int)LanguageID.English };
        var pk = encounter.ConvertToPKM(trainer);
        pk.ResetPartyStats();
        return pk;
    }

    private static PKM Sentret() => Wild(new PK2(), 161, GameVersion.GD);

    private static PKM Poochyena() => Wild(new PK3(), 263, GameVersion.R);

    private static PKM Starly() => Wild(new PK4(), 396, GameVersion.Pt);

    /// <summary>Stores <paramref name="pk"/> as a Vault entry exactly as Deposit does (party-size decrypted file + index line).</summary>
    private string Store(PKM pk)
    {
        var store = new VaultStore(root);
        Directory.CreateDirectory(store.FolderPath);
        var index = store.ReadIndex();
        var entry = VaultService.Describe(pk, Path.Combine(root, "Game.gba"), T0);
        entry.Id = VaultService.NewId(index);
        entry.FileName = $"{entry.Id}.{entry.Format}";
        var bytes = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(bytes);
        File.WriteAllBytes(store.PathFor(entry), bytes);
        index.Entries.Add(entry);
        store.SaveIndex(index);
        return entry.Id;
    }

    private static byte[] Bytes(PKM pk)
    {
        var bytes = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(bytes);
        return bytes;
    }

    private PKM Load(VaultEntry entry)
    {
        var data = File.ReadAllBytes(new VaultStore(root).PathFor(entry));
        return EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None))!;
    }

    private VaultEntry Entry(string id) => VaultService.List(root).Single(e => e.Id == id);

    [Fact]
    public void TheTestPokemonStartLegal()
    {
        foreach (var pk in new[] { Sentret(), Poochyena(), Starly() })
        {
            var report = LegalityReport.For(pk);
            Assert.True(report.Legal, $"{pk.GetType().Name}: {string.Join(" / ", report.Problems)}");
        }
    }

    [Fact]
    public void SavingACopyLeavesTheOriginalByteIdenticalAndKeepsTheFormat()
    {
        var id = Store(Poochyena());
        var original = Entry(id);
        var originalFile = new VaultStore(root).PathFor(original);
        var before = File.ReadAllBytes(originalFile);

        var result = VaultEditor.SaveCopy(root, id, new VaultEditRequest(Nickname: "Biter"), T0.AddMinutes(5));

        Assert.True(result.Ok, result.Message);
        Assert.Equal(before, File.ReadAllBytes(originalFile));
        var copy = result.Entry!;
        Assert.NotEqual(id, copy.Id);
        Assert.Equal(id, copy.CopiedFrom);
        Assert.Equal(original.Format, copy.Format);
        Assert.Equal(original.Generation, copy.Generation);
        Assert.Equal("Game", copy.FromGame);
        Assert.Equal("Biter", copy.Nickname);
        Assert.True(copy.Legal, copy.LegalityNote);
        Assert.Equal(2, VaultService.List(root).Count);
        var listed = Entry(id);
        Assert.Equal(original.Nickname, listed.Nickname);
        Assert.Equal("", listed.CopiedFrom);

        var saved = Load(copy);
        Assert.IsType<PK3>(saved);
        Assert.Equal("Biter", saved.Nickname);
        Assert.True(saved.IsNicknamed);
    }

    [Fact]
    public void PreviewWritesNothing()
    {
        var id = Store(Starly());
        var files = Directory.GetFiles(new VaultStore(root).FolderPath).Select(File.ReadAllBytes).ToList();

        var preview = VaultEditor.Preview(root, id, new VaultEditRequest(Nickname: "Wing"));

        Assert.True(preview.Ok, preview.Message);
        Assert.Equal("Wing", preview.Edited!.Nickname);
        Assert.True(preview.Legality!.Legal, string.Join(" / ", preview.Legality.Problems));
        Assert.Equal(files, Directory.GetFiles(new VaultStore(root).FolderPath).Select(File.ReadAllBytes).ToList());
    }

    [Fact]
    public void ApplyNeverChangesTheOriginalObject()
    {
        var pk = Starly();
        var before = Bytes(pk);
        var learnt = VaultEditor.Open(root, Store(pk)).Form!.MoveChoices.First(c => !pk.HasMove((ushort)c.Id));

        var result = VaultEditor.Apply(pk, new VaultEditRequest("Wing", Moves: [learnt.Id]));

        Assert.True(result.Ok, result.Message);
        Assert.Equal(before, Bytes(pk));
        Assert.NotSame(pk, result.Edited);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EachFieldRoundTripsThroughASavedCopy(int generation)
    {
        var pk = generation switch { 2 => Sentret(), 3 => Poochyena(), _ => Starly() };
        var id = Store(pk);
        var form = VaultEditor.Open(root, id).Form!;
        Assert.True(form.Legality.Legal, string.Join(" / ", form.Legality.Problems));
        Assert.True(form.CanHoldItem);
        Assert.Equal(0, form.HeldItem);
        var item = form.Items.First(i => i.Id != 0);
        var moves = form.MoveChoices.Select(c => c.Id).Where(m => !form.Moves.Contains(m)).Take(1).Concat(form.Moves.Where(m => m != 0)).Take(4).ToList();
        var ribbon = form.Ribbons.Count > 0 ? form.Ribbons[0] : null;
        var ribbons = ribbon is null ? null : new Dictionary<string, int> { [ribbon.Name] = ribbon.Max };

        var result = VaultEditor.SaveCopy(root, id, new VaultEditRequest("Pal", item.Id, moves, ribbons), T0);

        Assert.True(result.Ok, result.Message);
        var saved = Load(result.Entry!);
        Assert.Equal(pk.GetType(), saved.GetType());
        Assert.Equal("Pal", saved.Nickname);
        Assert.Equal(item.Id, saved.HeldItem);
        Assert.Equal(moves, saved.Moves.Where(m => m != 0).Select(m => (int)m).ToList());
        Assert.Equal(moves, result.Entry!.Moves.Where(m => m != 0).ToList());
        int[] pp = [saved.Move1_PP, saved.Move2_PP, saved.Move3_PP, saved.Move4_PP];
        Assert.All(saved.Moves.Select((m, i) => (m, i)).Where(x => x.m != 0), x => Assert.True(pp[x.i] > 0));
        Assert.Equal(generation >= 3, ribbon is not null);
        if (ribbon is not null)
        {
            var reopened = VaultEditor.Open(root, result.Entry!.Id).Form!;
            Assert.Equal(ribbon.Max, reopened.Ribbons.Single(r => r.Name == ribbon.Name).Value);
        }
    }

    [Fact]
    public void Gen3ContestRibbonsTakeACountFromZeroToFour()
    {
        var id = Store(Poochyena());
        var contest = VaultEditor.Open(root, id).Form!.Ribbons.First(r => r.Max == 4);

        var ok = VaultEditor.Preview(root, id, new VaultEditRequest(Ribbons: new Dictionary<string, int> { [contest.Name] = 3 }));
        var tooMany = VaultEditor.Preview(root, id, new VaultEditRequest(Ribbons: new Dictionary<string, int> { [contest.Name] = 5 }));

        Assert.True(ok.Ok, ok.Message);
        Assert.Equal((byte)3, ok.Edited!.GetType().GetProperty(contest.Name)!.GetValue(ok.Edited));
        Assert.False(tooMany.Ok);
        Assert.Contains("0 to 4", tooMany.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIllegalMoveIsSavedAsAFlaggedCopy()
    {
        var id = Store(Poochyena());
        var form = VaultEditor.Open(root, id).Form!;
        var allowed = form.MoveChoices.Select(c => c.Id).ToHashSet();
        var illegal = Enumerable.Range(1, 354).First(m => !allowed.Contains(m));

        var result = VaultEditor.SaveCopy(root, id, new VaultEditRequest(Moves: [illegal]), T0);

        Assert.True(result.Ok, result.Message);
        Assert.False(result.Entry!.Legal);
        Assert.NotEqual("legal", result.Entry.LegalityNote);
        Assert.Contains(result.Entry, VaultService.List(root), new IdComparer());
        Assert.True(Entry(id).Legal);
    }

    [Fact]
    public void AChangedMoveSlotLosesItsPpUps()
    {
        var pk = Poochyena();
        pk.Move1_PPUps = 3;
        pk.Move2_PPUps = 3;
        pk.HealPP();
        var moves = pk.Moves.Select(m => (int)m).ToArray();
        var replacement = VaultEditor.Open(root, Store(pk)).Form!.MoveChoices.First(c => !moves.Contains(c.Id)).Id;
        moves[1] = replacement;

        var edited = VaultEditor.Apply(pk, new VaultEditRequest(Moves: moves)).Edited!;

        Assert.Equal(3, edited.Move1_PPUps);
        Assert.Equal(0, edited.Move2_PPUps);
        Assert.Equal(edited.GetMovePP(edited.Move1, 3), edited.Move1_PP);
    }

    [Fact]
    public void AnEmptyNicknameGivesTheSpeciesNameBack()
    {
        var pk = Starly();
        pk.SetNickname("Wing");
        var id = Store(pk);
        Assert.Equal("Wing", VaultEditor.Open(root, id).Form!.Nickname);

        var edited = VaultEditor.Preview(root, id, new VaultEditRequest(Nickname: "")).Edited!;

        Assert.False(edited.IsNicknamed);
        Assert.Equal("Starly", edited.Nickname, ignoreCase: true);
    }

    [Fact]
    public void RefusalsSayWhyAndWriteNothing()
    {
        var gen3 = Store(Poochyena());
        var gen4 = Store(Starly());
        var files = Directory.GetFiles(new VaultStore(root).FolderPath).Length;
        var move = (int)Poochyena().Move1;

        Assert.Contains("at most 10", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Nickname: "Mightyenaaaa"), T0).Message, StringComparison.Ordinal);
        Assert.Contains("cannot write", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Nickname: "犬"), T0).Message, StringComparison.Ordinal);
        Assert.Contains("at least one", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Moves: [0, 0, 0, 0]), T0).Message, StringComparison.Ordinal);
        Assert.Contains("twice", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Moves: [move, move]), T0).Message, StringComparison.Ordinal);
        Assert.Contains("at most four", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Moves: [1, 2, 3, 4, 5]), T0).Message, StringComparison.Ordinal);
        Assert.Contains("does not exist", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Moves: [9999]), T0).Message, StringComparison.Ordinal);
        Assert.Contains("no ribbon", VaultEditor.SaveCopy(root, gen3, new VaultEditRequest(Ribbons: new Dictionary<string, int> { ["RibbonMadeUp"] = 1 }), T0).Message, StringComparison.Ordinal);
        Assert.Contains("cannot be held", VaultEditor.SaveCopy(root, gen4, new VaultEditRequest(HeldItem: 450), T0).Message, StringComparison.Ordinal);
        Assert.Contains("cannot be held", VaultEditor.SaveCopy(root, gen4, new VaultEditRequest(HeldItem: 99999), T0).Message, StringComparison.Ordinal);
        Assert.Contains("no Pokémon with id", VaultEditor.SaveCopy(root, "missing", new VaultEditRequest(Nickname: "X"), T0).Message, StringComparison.Ordinal);

        Assert.Equal(files, Directory.GetFiles(new VaultStore(root).FolderPath).Length);
        Assert.Equal(2, VaultService.List(root).Count);
    }

    [Fact]
    public void AGen1PokemonCannotHoldAnItemAndAnEggCannotBeEdited()
    {
        var gen1 = new PK1 { Species = 25, CurrentLevel = 7, OriginalTrainerName = "RED", TID16 = 17088 };
        gen1.SetMoves([84, 45]);
        gen1.ResetPartyStats();
        var egg = Starly();
        egg.IsEgg = true;

        var item = VaultEditor.Apply(gen1, new VaultEditRequest(HeldItem: 1));
        var form = VaultEditor.Open(root, Store(gen1)).Form!;

        Assert.False(item.Ok);
        Assert.Contains("Gen 1", item.Message, StringComparison.Ordinal);
        Assert.False(form.CanHoldItem);
        Assert.Empty(form.Items);
        Assert.Equal(VaultEditor.EggMessage, VaultEditor.Apply(egg, new VaultEditRequest(Nickname: "X")).Message);
        Assert.False(VaultEditor.Open(root, Store(egg)).Ok);
    }

    [Fact]
    public void AKeptMoveKeepsItsCurrentPpAndANewMoveStartsFull()
    {
        var pk = Poochyena();
        pk.Move1_PP = 1;
        var moves = pk.Moves.Select(m => (int)m).ToArray();
        var replacement = VaultEditor.Open(root, Store(pk)).Form!.MoveChoices.First(c => !moves.Contains(c.Id)).Id;
        moves[1] = replacement;

        var edited = VaultEditor.Apply(pk, new VaultEditRequest(Moves: moves)).Edited!;

        Assert.Equal(1, edited.Move1_PP);
        Assert.Equal(edited.GetMovePP((ushort)replacement, 0), edited.Move2_PP);
    }

    [Fact]
    public void AGen1PokemonSavesAnEditedCopyWithItsOriginalUntouched()
    {
        var pk = Wild(new PK1(), 19, GameVersion.RD);
        var id = Store(pk);
        var original = Entry(id);
        var form = VaultEditor.Open(root, id).Form!;
        Assert.True(form.Legality.Legal, string.Join(" / ", form.Legality.Problems));
        Assert.False(form.CanHoldItem);
        Assert.Empty(form.Ribbons);
        var move = form.MoveChoices.Select(c => c.Id).First(m => !form.Moves.Contains(m));

        var result = VaultEditor.SaveCopy(root, id, new VaultEditRequest("Ratty", Moves: [form.Moves[0], move]), T0);

        Assert.True(result.Ok, result.Message);
        var saved = Load(result.Entry!);
        Assert.IsType<PK1>(saved);
        Assert.Equal("Ratty", saved.Nickname);
        Assert.Equal([form.Moves[0], move], saved.Moves.Where(m => m != 0).Select(m => (int)m));
        Assert.Equal(id, result.Entry!.CopiedFrom);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(original), System.Text.Json.JsonSerializer.Serialize(Entry(id)));
    }

    [Fact]
    public async Task SaveCopyWhileAnotherVaultMoveRunsRefusesAndWritesNothing()
    {
        var id = Store(Poochyena());
        var files = Directory.GetFiles(new VaultStore(root).FolderPath).Length;
        using var held = new ManualResetEventSlim();
        using var taken = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            using var gate = LibraryGuard.TryEnter();
            Assert.NotNull(gate);
            taken.Set();
            held.Wait();
        });
        taken.Wait();

        LibraryGuard.WaitHook = TimeSpan.FromMilliseconds(100);
        var busy = VaultEditor.SaveCopy(root, id, new VaultEditRequest(Nickname: "Biter"), T0);
        LibraryGuard.WaitHook = null;
        held.Set();
        await holder;

        Assert.False(busy.Ok);
        Assert.Equal(LibraryGuard.BusyMessage, busy.Message);
        Assert.Equal(files, Directory.GetFiles(new VaultStore(root).FolderPath).Length);
        Assert.True(VaultEditor.SaveCopy(root, id, new VaultEditRequest(Nickname: "Biter"), T0).Ok);
    }

    [Fact]
    public void AnIndexThatCannotBeWrittenLeavesNoOrphanFile()
    {
        var id = Store(Poochyena());
        var store = new VaultStore(root);
        var files = Directory.GetFiles(store.FolderPath).Select(Path.GetFileName).Order().ToList();
        AtomicFile.BeforeReplace.Value = path =>
        {
            if (string.Equals(path, store.IndexPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("simulated index write failure");
            }
        };
        VaultMoveResult result;
        try
        {
            result = VaultEditor.SaveCopy(root, id, new VaultEditRequest(Nickname: "Biter"), T0);
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
        }

        Assert.False(result.Ok);
        Assert.Contains("nothing was changed", result.Message, StringComparison.Ordinal);
        Assert.Equal(files, Directory.GetFiles(store.FolderPath).Select(Path.GetFileName).Order().ToList());
    }

    [Fact]
    public void OpenAndPreviewNeverRewriteTheIndexButListRepairsIt()
    {
        var keep = Store(Poochyena());
        var lost = Store(Starly());
        var store = new VaultStore(root);
        File.Delete(store.PathFor(Entry(lost)));
        var before = File.ReadAllBytes(store.IndexPath);

        Assert.True(VaultEditor.Open(root, keep).Ok);
        Assert.True(VaultEditor.Preview(root, keep, new VaultEditRequest(Nickname: "Biter")).Ok);
        Assert.Equal(before, File.ReadAllBytes(store.IndexPath));

        Assert.Single(VaultService.List(root));
        Assert.NotEqual(before, File.ReadAllBytes(store.IndexPath));
    }

    private sealed class IdComparer : IEqualityComparer<VaultEntry>
    {
        public bool Equals(VaultEntry? x, VaultEntry? y) => x?.Id == y?.Id;

        public int GetHashCode(VaultEntry obj) => obj.Id.GetHashCode(StringComparison.Ordinal);
    }
}
