using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V146-5: the forms collection. The table in Data/forms.json against PKHeX.Core's own form counts, ownership by form
/// (not by species), the Living Dex filters, and a Vault Pokemon's form read from its file.</summary>
public class DexFormsTests
{
    private static DexHolding Held(int species, int form, string where = "Platinum", bool shiny = false, bool legal = true) =>
        new(species, shiny, legal, where, Form: form);

    private static LivingDexInput Input(params DexHolding[] held) => new(held, []);

    [Fact]
    public void EveryFormInTheTableIsOnePKHeXKnowsAndNames()
    {
        Assert.NotEmpty(DexForms.Entries);
        foreach (var f in DexForms.Entries)
        {
            Assert.InRange(f.Species, 1, 649);
            Assert.InRange(f.Form, 0, PersonalTable.USUM[(ushort)f.Species].FormCount - 1);
            Assert.False(string.IsNullOrWhiteSpace(f.FormName), $"#{f.Species} form {f.Form} has no name");
        }

        Assert.Equal(DexForms.Entries.Count, DexForms.Entries.Select(f => (f.Species, f.Form)).Distinct().Count());
    }

    [Fact]
    public void UnownHasAll28LettersAndTheNamedExamplesAreThere()
    {
        var unown = DexForms.Entries.Where(f => f.Species == 201).ToList();
        Assert.Equal(28, unown.Count);
        Assert.Equal("A", unown[0].FormName);
        Assert.Equal("?", unown[27].FormName);
        Assert.Contains(DexForms.Entries, f => f.Name == "Burmy Sandy");
        Assert.Contains(DexForms.Entries, f => f.Name == "Deerling Winter");
        Assert.Contains(DexForms.Entries, f => f.Name == "Rattata Alola");
        Assert.DoesNotContain(DexForms.Entries, f => f.Species == 19 && f.Form == 0); // the plain form is the National Dex row
        Assert.DoesNotContain(DexForms.Entries, f => f.Species == 105 && f.Form == 2); // totem Marowak is not collectible
        Assert.DoesNotContain(DexForms.Entries, f => f.Species is 351 or 421 or 487 or 492 or 493 or 555 or 647 or 648 or 649); // battle and item forms
    }

    [Fact]
    public void OwnedIsCountedByFormNotBySpecies()
    {
        var report = DexForms.Build(Input(Held(201, 26, "Vault"), Held(422, 1), Held(422, 1, "HeartGold")));
        Assert.Equal(DexForms.Entries.Count, report.Total);
        Assert.Equal(2, report.Owned);
        var bang = report.Rows.Single(r => r.Form.Species == 201 && r.Form.Form == 26);
        Assert.True(bang.Owned);
        Assert.Equal("#201 Unown ! - owned (Vault)", bang.Text);
        Assert.False(report.Rows.Single(r => r.Form.Species == 201 && r.Form.Form == 0).Owned);
        Assert.Equal(["HeartGold", "Platinum"], report.Rows.Single(r => r.Form.Name == "Shellos East").Where);
        Assert.StartsWith("#422 Shellos West - missing (find it in ", report.Rows.Single(r => r.Form.Name == "Shellos West").Text);
        Assert.Equal($"Forms: 2 of {report.Total} ({report.Percent}%)", report.Summary);
    }

    [Fact]
    public void ASpeciesGroupSaysEachSharedAnswerOnce()
    {
        var report = DexForms.Build(Input(Held(201, 26, "Vault"), Held(201, 0, "Vault"), Held(422, 1)));
        var unown = report.Rows.Where(r => r.Form.Species == 201).ToList();
        Assert.Equal("#201 Unown · 2 of 28", DexForms.Heading(unown));
        var lines = DexForms.WhereLines(unown);
        Assert.Equal(3, lines.Count); // owned A and !, missing B-Z (Gen 2 on), missing ? (Gen 3 on)
        Assert.Equal("A, !: owned (Vault)", lines[0]);
        Assert.StartsWith("B to Z: find in Gold and Silver, ", lines[1]); // a long run in a row is shortened
        Assert.Contains("Heat, Wash, Frost, Fan, Mow: find in Platinum, X and Y, Ultra Sun and Ultra Moon",
            DexForms.WhereLines([.. report.Rows.Where(r => r.Form.Species == 479)])); // a short one is not
        Assert.StartsWith("?: find in FireRed and LeafGreen", lines[2]);
        var west = report.Rows.Single(r => r.Form.Name == "Shellos West").Form.Games;
        Assert.Equal(["East: owned (Platinum)", "West: find in " + string.Join(", ", west)], DexForms.WhereLines([.. report.Rows.Where(r => r.Form.Species == 422)]));
    }

    [Fact]
    public void SpeciesWithoutCountedFormsAndFilteredPokemonAreNotOwnedForms()
    {
        var report = DexForms.Build(Input(Held(25, 0), Held(201, 0, shiny: true), Held(201, 1, legal: false)), shinyOnly: false, legalOnly: true);
        Assert.Equal(1, report.Owned);
        Assert.Equal(0, DexForms.Build(Input(Held(201, 1)), shinyOnly: true).Owned);
    }

    [Fact]
    public void AVaultPokemonOfAFormSpeciesGetsItsFormFromTheFile()
    {
        var root = Directory.CreateTempSubdirectory("tallgrass-dexforms-").FullName;
        try
        {
            var vault = new VaultStore(root).FolderPath;
            Directory.CreateDirectory(vault);
            var pk = new PK4 { Species = 422, Form = 1, CurrentLevel = 20, OriginalTrainerName = "RYAN", Version = GameVersion.Pt };
            pk.RefreshChecksum();
            File.WriteAllBytes(Path.Combine(vault, "shellos.pk4"), CollectionExport.PartyBytes(pk));

            var input = LivingDexService.Load(root, []);
            var held = Assert.Single(input.Holdings);
            Assert.Equal((422, 1, "Vault"), (held.Species, held.Form, held.Where));
            Assert.True(DexForms.Build(input).Rows.Single(r => r.Form.Name == "Shellos East").Owned);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
