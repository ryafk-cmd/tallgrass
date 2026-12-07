using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One ability the species can have: its slot ("Ability 1", "Ability 2", "Hidden ability"), name and whether this Pokemon has it.</summary>
public sealed record AbilityOption(string Slot, int Id, string Name, bool Held);

/// <summary>Task V150-2: what one held Pokemon's ability is and what it could be. <see cref="Ability"/> is empty for Gen 1-2 (no
/// abilities). <see cref="Options"/> lists the species' abilities from <see cref="Game"/>'s table, each name once. <see cref="Capsule"/>
/// says what an Ability Capsule (X and Y onward) would do; <see cref="Patch"/> only names the Ability Patch (Sword and Shield onward,
/// outside Gen 1-7). <see cref="Note"/> is a short line for a case the options cannot show (no abilities yet, no hidden abilities yet,
/// an ability that is not one of the species' own).</summary>
public sealed record AbilityCard(int Species, string PokemonName, int Generation, string Game, string Ability, bool Hidden,
    IReadOnlyList<AbilityOption> Options, string Capsule, string Patch, string Note);

/// <summary>Task V150-2: the Ability card for a Vault Pokemon, read through PKHeX.Core 26.8.26: <c>PKM.Ability</c> and
/// <c>PKM.AbilityNumber</c> (1, 2 or 4 = hidden; PK3 from <c>AbilityBit</c>, PK4 from the PID), and <c>IPersonalAbility12</c> /
/// <c>IPersonalAbility12H</c> (<c>Ability1</c>, <c>Ability2</c>, <c>AbilityH</c>) of the Pokemon's own game's personal table, form
/// aware. Offline; never writes.</summary>
public static class AbilityReader
{
    /// <summary>The card for a held Pokemon, or null for a format outside Gen 1-7 or an empty slot.</summary>
    public static AbilityCard? For(PKM pk)
    {
        var generation = GenerationOf(pk.Context);
        var species = pk.Species;
        if (generation == 0 || species == 0 || species > PokemonReference.MaxSpecies(generation))
        {
            return null;
        }

        var strings = GameInfo.GetStrings("en");
        var name = strings.specieslist[species];
        if (generation <= 2)
        {
            return new AbilityCard(species, name, generation, "", "", false, [], "", "",
                "Abilities arrived in Ruby and Sapphire (Gen 3): a Gen 1 or 2 Pokémon has none in its own game.");
        }

        var (game, table) = TableOf(pk.Version, generation);
        var info = table.GetFormEntry(species, pk.Form);
        var abilities = strings.abilitylist;
        string Name(int id) => id > 0 && id < abilities.Length ? abilities[id] : "";

        var first = info is IPersonalAbility12 two ? two.Ability1 : 0;
        var second = info is IPersonalAbility12 two2 ? two2.Ability2 : 0;
        var hiddenId = generation >= 5 && info is IPersonalAbility12H h ? h.AbilityH : 0;
        var held = pk.Ability;
        var hidden = generation >= 5 && pk.AbilityNumber == 4;

        var options = new List<AbilityOption>();
        void Add(string slot, int id)
        {
            if (id > 0 && Name(id).Length > 0 && options.All(o => o.Id != id))
            {
                options.Add(new AbilityOption(slot, id, Name(id), id == held));
            }
        }

        Add(first == second || second == 0 ? "Only ability" : "Ability 1", first);
        Add("Ability 2", second);
        Add("Hidden ability", hiddenId);

        var note = "";
        if (held > 0 && options.All(o => o.Id != held))
        {
            note = $"{Name(held)} is not one of {name}'s abilities in {game}.";
        }
        else if (generation <= 4)
        {
            note = "Hidden abilities arrived in Black and White (Gen 5).";
        }

        var regularTwo = first != second && second != 0;
        string capsule;
        if (hidden)
        {
            capsule = "An Ability Capsule cannot change a hidden ability.";
        }
        else if (!regularTwo)
        {
            capsule = $"An Ability Capsule does nothing: {name} has one regular ability.";
        }
        else
        {
            var other = held == first ? second : held == second ? first : 0;
            capsule = other == 0
                ? "An Ability Capsule swaps Ability 1 and Ability 2; this Pokémon's ability is neither."
                : $"An Ability Capsule would give {Name(other)}.";
        }

        if (generation <= 5)
        {
            capsule += " Capsules are sold from X and Y on, so only after a move up to Gen 6 or 7.";
        }

        var patch = generation <= 4
            ? "Ability Patch: Sword and Shield onward only, not in Gen 1-7 games."
            : hidden
                ? "Ability Patch: Sword and Shield onward only; it already has its hidden ability."
                : hiddenId == 0 || hiddenId == first || hiddenId == second
                    ? $"Ability Patch: Sword and Shield onward only; {name} has no other hidden ability here."
                    : $"Ability Patch: Sword and Shield onward only, not in Gen 1-7 games (it gives the hidden ability {Name(hiddenId)}).";

        return new AbilityCard(species, name, generation, game, Name(held), hidden, options, capsule, patch, note);
    }

    /// <summary>The card for a Vault entry, or null when its file cannot be read or is outside Gen 1-7.</summary>
    public static AbilityCard? ForVault(string libraryRoot, VaultEntry entry)
    {
        try
        {
            var data = File.ReadAllBytes(new VaultStore(libraryRoot).PathFor(entry));
            var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk is null ? null : For(pk);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static int GenerationOf(EntityContext context) => context switch
    {
        EntityContext.Gen1 => 1,
        EntityContext.Gen2 => 2,
        EntityContext.Gen3 => 3,
        EntityContext.Gen4 => 4,
        EntityContext.Gen5 => 5,
        EntityContext.Gen6 => 6,
        EntityContext.Gen7 => 7,
        _ => 0,
    };

    /// <summary>The personal table of the Pokemon's own game when it belongs to the format's generation, else the generation's last
    /// games (Black 2 and White 2 added hidden abilities; Ultra Sun and Ultra Moon changed a few).</summary>
    private static (string Game, IPersonalTable Table) TableOf(GameVersion version, int generation) => version switch
    {
        GameVersion.R or GameVersion.S when generation == 3 => ("Ruby/Sapphire", PersonalTable.RS),
        GameVersion.FR when generation == 3 => ("FireRed", PersonalTable.FR),
        GameVersion.LG when generation == 3 => ("LeafGreen", PersonalTable.LG),
        GameVersion.D or GameVersion.P when generation == 4 => ("Diamond/Pearl", PersonalTable.DP),
        GameVersion.Pt when generation == 4 => ("Platinum", PersonalTable.Pt),
        GameVersion.B or GameVersion.W when generation == 5 => ("Black/White", PersonalTable.BW),
        GameVersion.X or GameVersion.Y when generation == 6 => ("X/Y", PersonalTable.XY),
        GameVersion.SN or GameVersion.MN when generation == 7 => ("Sun/Moon", PersonalTable.SM),
        _ => generation switch
        {
            3 => ("Emerald", PersonalTable.E),
            4 => ("HeartGold/SoulSilver", PersonalTable.HGSS),
            5 => ("Black 2/White 2", PersonalTable.B2W2),
            6 => ("Omega Ruby/Alpha Sapphire", PersonalTable.AO),
            _ => ("Ultra Sun/Ultra Moon", PersonalTable.USUM),
        },
    };
}
