using System.Globalization;

namespace Lifestone.Client.Session.Mage;

/// <summary>One pair of the owner's loot figures: the least payout an item must fetch and the least payout a burden unit.</summary>
/// <param name="MinPayout">The least payout at the ground's best buyer (<see cref="MageLootThresholds.PayoutOf"/>).</param>
/// <param name="MinPayoutPerBurden">The least payout a burden unit.</param>
public readonly record struct LootFloorPair(long MinPayout, int MinPayoutPerBurden)
{
    /// <summary>The file's text: <c>payout, per burden</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{MinPayout}, {MinPayoutPerBurden}");
}

/// <summary>A <c>[Loot]</c> line: the pair while she visits the buff bot, and the pair once she buffs herself (null: the first throughout).</summary>
/// <param name="WithBot">The pair until the cut-over from the buff bot.</param>
/// <param name="OwnBuffs">The pair once she no longer visits the bot for buffs (<see cref="BuffBotCover.SelfBuffs"/>), or null.</param>
public sealed record LootFloorLine(LootFloorPair WithBot, LootFloorPair? OwnBuffs = null)
{
    /// <summary>The most payout a line takes: a bound against a mistyped figure, not a game fact.</summary>
    public const long MaxPayout = 10_000_000;

    /// <summary>The most payout a burden unit a line takes: a bound against a mistyped figure, not a game fact.</summary>
    public const int MaxPerBurden = 100_000;

    /// <summary>The pair in force: <see cref="OwnBuffs"/> once she buffs herself, when the line has one.</summary>
    /// <param name="selfBuffs">True once she no longer visits the bot for buffs.</param>
    public LootFloorPair PairFor(bool selfBuffs) => selfBuffs && OwnBuffs is { } own ? own : WithBot;

    /// <summary>The file's text: <c>payout, per burden</c>, then <c>| payout, per burden</c> when there is a second pair.</summary>
    public override string ToString() => OwnBuffs is { } own ? $"{WithBot} | {own}" : WithBot.ToString();

    /// <summary>Reads a line's value, or null when it is not one or two pairs of whole numbers in range.</summary>
    /// <param name="text">The value.</param>
    public static LootFloorLine? Parse(string? text)
    {
        var parts = (text ?? string.Empty).Split('|');
        if (parts.Length > 2 || PairOf(parts[0]) is not { } first)
        {
            return null;
        }

        if (parts.Length == 1)
        {
            return new LootFloorLine(first);
        }

        return PairOf(parts[1]) is { } second ? new LootFloorLine(first, second) : null;
    }

    private static LootFloorPair? PairOf(string text)
    {
        var parts = text.Split(',');
        return parts.Length == 2
            && long.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var payout) && payout <= MaxPayout
            && int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var perBurden) && perBurden <= MaxPerBurden
            ? new LootFloorPair(payout, perBurden)
            : null;
    }
}

/// <summary>The <c>[Loot]</c> line in force on a ground (<see cref="MageLootThresholds.OwnerFloor"/>).</summary>
/// <param name="Key">The line's key: the ground's, or <see cref="LootFloors.DefaultKey"/>.</param>
/// <param name="Pair">The pair in force.</param>
/// <param name="OwnBuffs">True when it is the line's second pair, in force once she buffs herself.</param>
public sealed record LootFloorInForce(string Key, LootFloorPair Pair, bool OwnBuffs)
{
    /// <summary>The line in one phrase, for the log.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"her [Loot] line {Key}: payout at least {Pair.MinPayout} and {Pair.MinPayoutPerBurden} a burden unit{(OwnBuffs ? ", the pair once she buffs herself" : string.Empty)}");
}

/// <summary>
/// The owner's loot floors, her settings file's <c>[Loot]</c> section (docs/loot-table.md, "Her loot floors"): one line a ground of a least payout and a least payout a burden unit, worked out offline from the
/// ground's loot table by <c>tools\loot-table.ps1 floors</c>, and the smallest coin pile she picks up. <see cref="Apply"/> is the one place a line becomes the loot rule's figures.
/// </summary>
/// <param name="SmallestCoinPile">The <c>smallest_coin_pile</c>: a coin pile under it is left (0: every pile is taken).</param>
/// <param name="Grounds">The lines by ground key.</param>
/// <param name="Default">The <c>default</c> line, for a ground with none of its own; null for none.</param>
public sealed record LootFloors(long SmallestCoinPile, IReadOnlyDictionary<string, LootFloorLine> Grounds, LootFloorLine? Default)
{
    /// <summary>The key of the line for a ground with no line of its own.</summary>
    public const string DefaultKey = "default";

    /// <summary>The line for <paramref name="ground"/> and its key: its own, else the default; null with neither.</summary>
    /// <param name="ground">The ground's key.</param>
    public (string Key, LootFloorLine Line)? LineFor(string? ground) =>
        ground is not null && Grounds.TryGetValue(ground, out var own) ? (ground, own) : Default is { } fallback ? (DefaultKey, fallback) : null;

    /// <summary>
    /// <paramref name="thresholds"/> with these floors laid over them: the smallest coin pile, and on a ground with a line, its pair in place of the payout floor and the value per burden floor, and the payout a burden unit
    /// in force. With no line the thresholds' own floors stand. Every other figure is left as it is.
    /// </summary>
    /// <param name="thresholds">The rule's figures.</param>
    /// <param name="ground">The ground's key.</param>
    /// <param name="selfBuffs">True once she no longer visits the buff bot for buffs (<see cref="BuffBotCover.SelfBuffs"/>).</param>
    public MageLootThresholds Apply(MageLootThresholds thresholds, string? ground, bool selfBuffs)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        var laid = thresholds with { SmallestCoinPile = SmallestCoinPile };
        if (LineFor(ground) is not { } line)
        {
            return laid;
        }

        var pair = line.Line.PairFor(selfBuffs);
        return laid with
        {
            MinPayout = pair.MinPayout,
            MinValuePerBurden = 0,
            MinPayoutPerBurden = pair.MinPayoutPerBurden,
            OwnerFloor = new LootFloorInForce(line.Key, pair, selfBuffs && line.Line.OwnBuffs is not null),
        };
    }
}

/// <summary>What one ground's floor search picked (<see cref="LootFloorSearch.Best"/>): the pair and what it keeps over the corpses.</summary>
/// <param name="Pair">The least payout and the least payout a burden unit.</param>
/// <param name="Items">The sold items it keeps over the corpses, slot-using ones only.</param>
/// <param name="Burden">Their burden.</param>
/// <param name="Payout">Their payout.</param>
public sealed record LootFloorPick(LootFloorPair Pair, double Items, double Burden, double Payout);

/// <summary>
/// The offline search behind a <c>[Loot]</c> line (<c>tools\loot-table.ps1 floors</c>; docs/loot-table.md, "Her loot floors"): over a ground's loot table, the least payout and least payout a burden unit, each on its grid, that keep the
/// most payout whose items fit the sale slots and whose burden fits the burden room.
/// </summary>
public static class LootFloorSearch
{
    /// <summary>The least payout's grid step: Lifestone's own, not a game fact.</summary>
    public const int PayoutStep = 250;

    /// <summary>The least payout a burden unit's grid: Lifestone's own, not a game fact.</summary>
    public static readonly IReadOnlyList<int> PerBurdenGrid = [0, 5, 10, 15, 20, 25, 30, 40, 50];

    /// <summary>The main-pack slots a cycle's salvage takes for new bags (the owner's ruling of 2026-12-17).</summary>
    public const int SalvageBagSlots = 2;

    /// <summary>
    /// The main-pack slots left for sell loot: the free slots at the cycle's start, less the share of the main pack (<see cref="GearKit.PackCapacity"/>) the fill leaves empty (rounded up), the finds kept to look at, and
    /// <see cref="SalvageBagSlots"/>.
    /// </summary>
    /// <param name="freeSlotsAtStart">The main pack's free slots when the cycle begins.</param>
    /// <param name="keptToLookPerCorpse">The finds kept to look at a corpse (great cantrips, scrolls, wear upgrades), measured.</param>
    /// <param name="corpses">The cycle's corpses.</param>
    /// <param name="fillPercent">How full the main pack may get, in percent.</param>
    public static double SaleSlots(int freeSlotsAtStart, double keptToLookPerCorpse, double corpses, int fillPercent) =>
        freeSlotsAtStart - Math.Ceiling(GearKit.PackCapacity * (100 - fillPercent) / 100.0) - (keptToLookPerCorpse * corpses) - SalvageBagSlots;

    /// <summary>
    /// The pair that keeps the most payout over <paramref name="corpses"/> corpses of <paramref name="table"/> with at most <paramref name="saleSlots"/> items and <paramref name="burdenRoom"/> burden, or null when none fits.
    /// Only the sold samples that take a main-pack slot count (<see cref="LootTable.Sold"/>, the third field 1). For each payout a burden unit the lowest fitting least payout is taken; a tie in payout goes to the higher payout a
    /// burden unit.
    /// </summary>
    /// <param name="table">The ground's loot table.</param>
    /// <param name="corpses">The corpses of the cycle.</param>
    /// <param name="saleSlots">The slots for sell loot (<see cref="SaleSlots"/>).</param>
    /// <param name="burdenRoom">The burden the sell loot may add.</param>
    public static LootFloorPick? Best(LootTable table, double corpses, double saleSlots, double burdenRoom)
    {
        ArgumentNullException.ThrowIfNull(table);
        var scale = corpses / table.Corpses;
        var sold = table.Sold.Where(s => s.Length >= 3 && s[2] == 1).ToList();
        var top = sold.Count == 0 ? 0 : sold.Max(s => s[0]); // the least payout's grid runs to the table's best item
        LootFloorPick? best = null;
        foreach (var perBurden in PerBurdenGrid)
        {
            var passing = sold.Where(s => s[0] >= perBurden * s[1]).OrderByDescending(s => s[0]).ToList();
            var (count, burden, payout) = (passing.Count, passing.Sum(s => s[1]), passing.Sum(s => s[0]));
            var under = passing.Count - 1;
            for (long floor = 0; floor <= top; floor += PayoutStep)
            {
                while (under >= 0 && passing[under][0] < floor)
                {
                    (count, burden, payout) = (count - 1, burden - passing[under][1], payout - passing[under][0]);
                    under--;
                }

                if (count * scale <= saleSlots && burden * scale <= burdenRoom)
                {
                    if (best is null || payout * scale >= best.Payout)
                    {
                        best = new LootFloorPick(new LootFloorPair(floor, perBurden), count * scale, burden * scale, payout * scale);
                    }

                    break;
                }
            }
        }

        return best;
    }
}
