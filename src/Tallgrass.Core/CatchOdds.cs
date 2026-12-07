using System.Globalization;

namespace Tallgrass.Core;

/// <summary>The three balls every verified generation has with the same rules (Master Ball always catches; the situational balls are left out).</summary>
public enum CatchBall
{
    Poke,
    Great,
    Ultra,
}

/// <summary>What is wrong with the wild Pokemon. <see cref="Other"/> is poison, burn or paralysis (Generation 2 ignores them).</summary>
public enum CatchStatus
{
    None,
    Other,
    Asleep,
}

/// <summary>One row of the odds table: a ball and its chance per throw in the three situations.</summary>
public sealed record CatchOddsRow(string Ball, double Full, double Low, double LowAsleep);

/// <summary>Task V151-3: what the reference card shows for catching one species. <see cref="Rows"/> is null for a generation whose formula is not
/// verified (5 to 7): the card then shows only the <see cref="CatchRate"/> number.</summary>
public sealed record CatchOddsCard(int Generation, int CatchRate, IReadOnlyList<CatchOddsRow>? Rows);

/// <summary>Task V151-3 (plans/V151-3.md): the chance that one Poke Ball, Great Ball or Ultra Ball catches a wild Pokemon, from the rules
/// the games' own code uses. Generations 1 and 2 follow the pokered, pokecrystal and pokegold disassemblies; generations 3 and 4 the
/// pokeemerald and pokeplatinum ones. Generations 5 to 7 are not verified and give no odds. Offline, pure arithmetic: no randomness.</summary>
public static class CatchOdds
{
    /// <summary>The wild Pokemon's maximum HP the table assumes. The chance depends on the HP bar, not on the level, but the games round in
    /// whole HP, so one fixed value keeps the numbers the same every time.</summary>
    public const int ReferenceMaxHp = 100;

    /// <summary>The generations whose formula is verified against a game's own code.</summary>
    public static bool Verified(int generation) => generation is >= 1 and <= 4;

    public static string BallName(CatchBall ball) => ball switch { CatchBall.Poke => "Poké Ball", CatchBall.Great => "Great Ball", _ => "Ultra Ball" };

    /// <summary>The card for a species, or null when the generation has no such Pokemon.</summary>
    public static CatchOddsCard? Card(int generation, int species)
    {
        var rate = PokemonReference.CatchRate(generation, species);
        if (rate is null)
        {
            return null;
        }

        if (!Verified(generation))
        {
            return new CatchOddsCard(generation, rate.Value, null);
        }

        var rows = new List<CatchOddsRow>();
        foreach (var ball in Enum.GetValues<CatchBall>())
        {
            rows.Add(new CatchOddsRow(BallName(ball),
                PerThrow(generation, rate.Value, ball, ReferenceMaxHp, ReferenceMaxHp, CatchStatus.None),
                PerThrow(generation, rate.Value, ball, ReferenceMaxHp, 1, CatchStatus.None),
                PerThrow(generation, rate.Value, ball, ReferenceMaxHp, 1, CatchStatus.Asleep)));
        }

        return new CatchOddsCard(generation, rate.Value, rows);
    }

    /// <summary>"6%", "less than 1%" or "100%": whole percent, never rounded up to a certainty that is not one.</summary>
    public static string Percent(double chance)
    {
        if (double.IsNaN(chance))
        {
            return "unknown";
        }

        if (chance >= 1)
        {
            return "100%";
        }

        if (chance <= 0)
        {
            return "0%";
        }

        var whole = (int)Math.Round(chance * 100);
        if (whole >= 100)
        {
            return "99%";
        }

        return whole < 1 ? "less than 1%" : whole.ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>The chance that one throw catches, 0 to 1, for a verified generation (1 to 4); NaN for any other.</summary>
    public static double PerThrow(int generation, int catchRate, CatchBall ball, int maxHp, int hp, CatchStatus status)
    {
        if (maxHp < 1 || hp < 1 || hp > maxHp || catchRate < 1)
        {
            return double.NaN;
        }

        return generation switch
        {
            1 => Gen1(catchRate, ball, maxHp, hp, status),
            2 => Gen2(catchRate, ball, maxHp, hp, status),
            3 or 4 => Gen34(catchRate, ball, maxHp, hp, status),
            _ => double.NaN,
        };
    }

    // pokered engine/items/item_effects.asm ItemUseBall: Rand1 is uniform in the ball's range (Poke 0-255, Great 0-200, Ultra 0-150); a status
    // takes 12 (poison, burn, paralysis) or 25 (sleep, freeze) off it and Rand1 below that catches outright; Rand1 - Status above the catch
    // rate fails; otherwise W = (MaxHP*255/BallFactor)/max(HP/4,1) (BallFactor 8 for Great, else 12): W over 255 catches, else Rand2 in
    // 0-255 must not exceed W.
    private static double Gen1(int rate, CatchBall ball, int maxHp, int hp, CatchStatus status)
    {
        var range = ball switch { CatchBall.Poke => 255, CatchBall.Great => 200, _ => 150 };
        var subtract = status switch { CatchStatus.Asleep => 25, CatchStatus.Other => 12, _ => 0 };
        var factor = ball == CatchBall.Great ? 8 : 12;
        var w = maxHp * 255 / factor / Math.Max(hp / 4, 1);
        var second = w > 255 ? 1.0 : (w + 1) / 256.0;
        var sum = 0.0;
        for (var rand1 = 0; rand1 <= range; rand1++)
        {
            if (subtract > 0 && rand1 < subtract)
            {
                sum += 1;
                continue;
            }

            if (rand1 - subtract <= rate)
            {
                sum += second;
            }
        }

        return sum / (range + 1);
    }

    // pokecrystal and pokegold engine/items/item_effects.asm PokeBallEffect (identical code in both): the catch rate times the ball (Great
    // +half, Ultra double, each capped at 255); times (3*MaxHP - 2*HP)/(3*MaxHP) in bytes (when 3*MaxHP reaches 256 both are divided by 4
    // and only their low bytes kept, which is why Pokemon over 341 HP are easier than they should be); at least 1; sleep and freeze add 10
    // (poison, burn and paralysis add nothing: the game's own bug); capped at 255; caught when a random byte is not above the result.
    private static double Gen2(int rate, CatchBall ball, int maxHp, int hp, CatchStatus status)
    {
        var a = ball switch { CatchBall.Poke => rate, CatchBall.Great => rate + (rate >> 1), _ => rate * 2 };
        a = Math.Min(a, 255);
        var m3 = 3 * maxHp;
        var h2 = 2 * hp;
        if (m3 >= 256)
        {
            m3 >>= 2;
            h2 >>= 2;
            if ((h2 & 0xFF) == 0)
            {
                h2 = (h2 & ~0xFF) | 1;
            }
        }

        var e = m3 & 0xFF;
        if (e == 0)
        {
            return double.NaN;
        }

        var q = (a * ((e - (h2 & 0xFF)) & 0xFF) / e) & 0xFF;
        if (q == 0)
        {
            q = 1;
        }

        if (status == CatchStatus.Asleep)
        {
            q = Math.Min(q + 10, 255);
        }

        return (q + 1) / 256.0;
    }

    // pokeemerald src/battle_script_commands.c Cmd_handleballthrow and pokeplatinum src/battle/battle_script.c BattleScript_CalcCatchShakes
    // (the same rule): odds = (rate*ball/10) * (3*MaxHP - 2*HP) / (3*MaxHP), ball 10/15/20; x2 asleep or frozen, x1.5 poison, burn or
    // paralysis (whole numbers all the way); 255 or more catches. Otherwise b = 1048560 / sqrt(sqrt(16711680 / odds)) and four checks of a
    // 16-bit random below b must all pass.
    private static double Gen34(int rate, CatchBall ball, int maxHp, int hp, CatchStatus status)
    {
        var mod = ball switch { CatchBall.Poke => 10, CatchBall.Great => 15, _ => 20 };
        var odds = (long)(rate * mod / 10) * (3 * maxHp - 2 * hp) / (3 * maxHp);
        if (status == CatchStatus.Asleep)
        {
            odds *= 2;
        }
        else if (status == CatchStatus.Other)
        {
            odds = odds * 15 / 10;
        }

        if (odds >= 255)
        {
            return 1;
        }

        if (odds < 1)
        {
            return 0;
        }

        var b = 1048560L / ISqrt(ISqrt(16711680L / odds));
        return Math.Pow(Math.Min(b, 65536) / 65536.0, 4);
    }

    private static long ISqrt(long value) => (long)Math.Floor(Math.Sqrt(value));
}
