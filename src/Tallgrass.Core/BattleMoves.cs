namespace Tallgrass.Core;

/// <summary>
/// Task V19-4: base power of the damaging moves of Gens 1-3 (move ids 1-354, the Gen 3 values), for the battle helper's damage estimate.
/// A move the estimate cannot size has power 0: status moves, one-hit KOs, fixed-damage moves (Seismic Toss, Dragon Rage), counters, and moves
/// whose power depends on something the helper does not read (Low Kick, Return, Hidden Power, Triple Kick, Flail). Two-hit moves hold their total power.
/// </summary>
public static class BattleMoves
{
    /// <summary>The highest move id of Gen 3.</summary>
    public const int MaxMove = 354;

    // "id:power" pairs of every move with a power above 0.
    private const string Table =
        "1:40 2:50 3:15 4:18 5:80 6:40 7:75 8:75 9:75 10:40 11:55 13:80 15:50 16:40 17:60 19:70 20:15 21:80 22:35 23:65 24:60 25:120 26:70 27:60 " +
        "29:70 30:65 31:15 33:35 34:85 35:15 36:90 37:90 38:120 40:15 41:50 42:14 44:60 51:40 52:40 53:95 55:40 56:120 57:95 58:95 59:120 60:65 " +
        "61:65 62:65 63:150 64:35 65:80 66:80 70:80 71:20 72:40 75:55 76:120 80:70 83:15 84:40 85:95 87:120 88:50 89:100 91:60 93:50 94:90 98:40 99:20 " +
        "120:200 121:100 122:20 123:20 124:65 125:65 126:120 127:80 128:35 129:60 130:100 131:20 132:10 136:85 138:100 140:15 141:20 143:140 145:20 146:70 " +
        "152:90 153:250 154:18 155:100 157:75 158:80 161:80 163:70 165:50 168:40 172:60 173:40 177:100 181:40 183:40 185:60 188:90 189:20 190:65 192:100 " +
        "196:55 198:25 200:90 202:60 205:30 206:40 209:65 210:10 211:70 221:100 223:100 224:120 225:60 228:40 229:20 231:100 232:50 233:70 238:100 239:40 " +
        "242:80 245:80 246:60 247:80 248:80 249:20 250:15 252:40 253:50 257:100 263:70 264:150 265:60 276:120 279:60 280:75 282:20 284:150 290:70 291:60 " +
        "292:15 295:70 296:70 299:85 301:30 302:60 304:90 305:50 306:75 307:150 308:150 309:100 310:30 311:50 314:55 315:140 317:50 318:60 323:150 " +
        "324:75 325:60 326:80 327:85 328:15 330:95 331:10 332:60 333:10 337:80 338:150 340:85 341:55 342:50 343:40 344:120 345:60 348:70 350:25 351:60 " +
        "352:60 353:120 354:140";

    private static readonly int[] Powers = Parse();

    private static int[] Parse()
    {
        var powers = new int[MaxMove + 1];
        foreach (var pair in Table.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(':');
            powers[int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture)] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        }

        return powers;
    }

    /// <summary>Base power of a move in the given generation: 0 when the move is a status move, has no fixed power, or is not a Gen 1-3 move.</summary>
    public static int Power(int moveId, int generation)
    {
        if (moveId is < 1 or > MaxMove)
        {
            return 0;
        }

        // Gen 1 differs from the table (Gen 2 and later), checked against Red's own move table (V164-1): Wing Attack 35, Double-Edge 100,
        // Bite 60 (a Normal move), Dig 100, Self-Destruct 130, Explosion 170.
        if (generation == 1)
        {
            switch (moveId)
            {
                case 17:
                    return 35;
                case 38:
                    return 100;
                case 44:
                    return 60;
                case 91:
                    return 100;
                case 120:
                    return 130;
                case 153:
                    return 170;
            }
        }

        return Powers[moveId];
    }
}
