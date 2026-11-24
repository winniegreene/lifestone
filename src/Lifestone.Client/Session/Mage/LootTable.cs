using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// What she can tell apart of a corpse's item before she picks it up: its weenie class, its item type and whether it glows
/// with magic (docs/loot-table.md, "The key"). The CreateObject of a corpse's item carries these with its Value and Burden
/// (<c>WorldObject_Networking.cs</c> SerializeCreateObject, ACE @95ef426d); the loot factory marks every magic item with
/// <c>UiEffects.Magical</c> (<c>LootGenerationFactory_Magic.cs</c> 18). Cantrips, spells and wield needs take an appraisal.
/// </summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="ItemType">The ItemType bits.</param>
/// <param name="Magic">True when the CreateObject's UiEffects is not 0.</param>
public readonly record struct CorpseLootKey(uint Wcid, uint ItemType, bool Magic)
{
    /// <summary>The key of a corpse's item as its CreateObject shows it.</summary>
    /// <param name="item">The item's world object.</param>
    public static CorpseLootKey Of(WorldObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new CorpseLootKey(item.Weenie.WeenieClassId, item.ItemType, item.Weenie.UiEffects is > 0);
    }

    /// <summary>The key as the table writes it: <c>wcid:0xtype:magic|plain</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Wcid}:0x{ItemType:X}:{(Magic ? "magic" : "plain")}");

    /// <summary>Reads a key written by <see cref="ToString"/>.</summary>
    /// <param name="text">The key's text.</param>
    public static CorpseLootKey Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Split(':');
        if (parts.Length != 3 || !uint.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var wcid)
            || !parts[1].StartsWith("0x", StringComparison.Ordinal) || !uint.TryParse(parts[1].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var type)
            || parts[2] is not ("magic" or "plain"))
        {
            throw new FormatException($"'{text}' is not a corpse loot key (wcid:0xtype:magic|plain)");
        }

        return new CorpseLootKey(wcid, type, parts[2] == "magic");
    }
}

/// <summary>One item ACE's loot generator put on a sampled corpse, as the table writer reads it.</summary>
/// <param name="Corpse">The sampled corpse's number, from 0.</param>
/// <param name="Key">What the corpse shows of it.</param>
/// <param name="Name">Its name.</param>
/// <param name="Value">The whole stack's Value.</param>
/// <param name="Burden">The whole stack's burden.</param>
/// <param name="Payout">What the ground's best buyer pays for it (<see cref="MageLootThresholds.PayoutOf"/>), 0 when no vendor of the ground buys it; a coin stack's Value.</param>
/// <param name="LeftBy">The standing rule that leaves it on the corpse whatever its price (a defence skill, a potion), or null.</param>
public readonly record struct LootSample(int Corpse, CorpseLootKey Key, string Name, long Value, long Burden, long Payout, string? LeftBy = null);

/// <summary>One kind of item of a ground's table: every sample of one <see cref="CorpseLootKey"/>.</summary>
/// <param name="Key">The key.</param>
/// <param name="Name">The name most of its samples carry.</param>
/// <param name="Count">The samples.</param>
/// <param name="PerCorpse">The samples a corpse.</param>
/// <param name="MeanValue">The mean Value.</param>
/// <param name="SdValue">The Value's standard deviation.</param>
/// <param name="MinValue">The lowest Value.</param>
/// <param name="MaxValue">The highest Value.</param>
/// <param name="MeanBurden">The mean burden.</param>
/// <param name="MeanPayout">The mean payout at the ground's best buyer.</param>
/// <param name="SdPayout">The payout's standard deviation.</param>
/// <param name="PayoutPerBurden">The mean payout over the mean burden; infinite for a weightless kind with a payout.</param>
/// <param name="LeftBy">The share of its samples a standing rule leaves whatever the price (0 to 1).</param>
public sealed record LootTableRow(string Key, string Name, int Count, double PerCorpse, double MeanValue, double SdValue, long MinValue, long MaxValue, double MeanBurden, double MeanPayout, double SdPayout, double PayoutPerBurden, double LeftBy);

/// <summary>What a corpse yields above one payout per burden: the items, the burden and the payout a corpse, counting only what she could sell here.</summary>
/// <param name="MinPayoutPerBurden">The step's payout per burden.</param>
/// <param name="ItemsPerCorpse">The items a corpse at or over it.</param>
/// <param name="BurdenPerCorpse">Their burden a corpse.</param>
/// <param name="PayoutPerCorpse">Their payout a corpse.</param>
public sealed record LootTableStep(double MinPayoutPerBurden, double ItemsPerCorpse, double BurdenPerCorpse, double PayoutPerCorpse);

/// <summary>The floor the table sets for the rest of a load cycle (<see cref="LootTable.FloorFor"/>): sell loot whose payout is under the price of its burden and its slot is left on the corpse.</summary>
/// <param name="PerBurden">The price of a burden unit, in payout.</param>
/// <param name="PerSlot">The price of a main-pack slot, in payout.</param>
/// <param name="Why">The numbers it came from, for the log.</param>
public sealed record LootTableFloor(double PerBurden, double PerSlot, string Why)
{
    /// <summary>The floor in one phrase, for the log.</summary>
    public string Price => string.Create(CultureInfo.InvariantCulture, $"payout {PerBurden:0.##} a burden unit plus {PerSlot:0} a slot");
}

/// <summary>
/// A ground's loot table: ACE's own loot generator run over its creatures' corpses, offline (<c>tools\loot-table.ps1</c>;
/// docs/loot-table.md), by the key a corpse shows. The fight's loot rule reads <see cref="FloorFor"/> from it.
/// </summary>
public sealed record LootTable
{
    /// <summary>The steps of <see cref="Steps"/>: Lifestone's own grid of payout per burden, not a game fact.</summary>
    public static readonly IReadOnlyList<double> StepGrid = [0, 1, 2, 3, 5, 7.5, 10, 15, 20, 25, 30, 40, 50, 75, 100, 150, 200, 300, 500, 1000];

    /// <summary>The ground's key.</summary>
    public required string Ground { get; init; }

    /// <summary>The creatures sampled, as <c>wcid name</c>, each an equal share of the corpses.</summary>
    public required IReadOnlyList<string> Creatures { get; init; }

    /// <summary>The corpses sampled.</summary>
    public required int Corpses { get; init; }

    /// <summary>The seed ACE's rolls were drawn from.</summary>
    public required int Seed { get; init; }

    /// <summary>Where the numbers came from, for the reader.</summary>
    public required string Source { get; init; }

    /// <summary>The items a corpse.</summary>
    public required double ItemsPerCorpse { get; init; }

    /// <summary>The payout a corpse, everything sold at the ground's best buyers.</summary>
    public required double PayoutPerCorpse { get; init; }

    /// <summary>The kinds, the highest share of the payout first.</summary>
    public required IReadOnlyList<LootTableRow> Rows { get; init; }

    /// <summary>What a corpse yields at or above each step of <see cref="StepGrid"/>.</summary>
    public required IReadOnlyList<LootTableStep> Steps { get; init; }

    /// <summary>Every sampled item she could sell here (the standing rules' leaves out), as <c>[payout, burden, slot]</c> (slot 1 when it takes a main-pack slot, <see cref="UsesSlot"/>): what <see cref="FloorFor"/> fills the room from.</summary>
    public required IReadOnlyList<long[]> Sold { get; init; }

    /// <summary>
    /// True when an item of this type takes a main-pack slot. Spell components (ItemType 0x1000, <c>ACE.Entity/Enum/ItemType.cs</c> @95ef426d) go to the components pack and merge into its stacks (the pack layout's
    /// <c>PackRules</c>; the live loot lines "taking 'Copper Pea' ... into the side pack" and "merging 'Iron Pea' ... into the held stack"), and money (0x40) merges into the coin she holds, so they take none.
    /// </summary>
    /// <param name="itemType">The item's ItemType.</param>
    public static bool UsesSlot(uint itemType) => (itemType & (0x1000u | 0x40u)) == 0;

    /// <summary>The table of <paramref name="samples"/>, drawn from <paramref name="corpses"/> corpses.</summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="creatures">The creatures sampled.</param>
    /// <param name="corpses">The corpses sampled (at least 1).</param>
    /// <param name="seed">The seed.</param>
    /// <param name="source">Where the samples came from.</param>
    /// <param name="samples">Every generated item.</param>
    public static LootTable Build(string ground, IReadOnlyList<string> creatures, int corpses, int seed, string source, IReadOnlyList<LootSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThan(corpses, 1);
        var total = samples.Sum(s => (double)s.Payout);
        var rows = samples.GroupBy(s => s.Key).Select(g =>
        {
            var n = g.Count();
            var meanValue = g.Average(s => (double)s.Value);
            var meanPayout = g.Average(s => (double)s.Payout);
            var meanBurden = g.Average(s => (double)s.Burden);
            return new LootTableRow(
                g.Key.ToString(),
                g.GroupBy(s => s.Name).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key,
                n,
                n / (double)corpses,
                meanValue,
                Sd(g.Select(s => (double)s.Value), meanValue),
                g.Min(s => s.Value),
                g.Max(s => s.Value),
                meanBurden,
                meanPayout,
                Sd(g.Select(s => (double)s.Payout), meanPayout),
                meanBurden <= 0 ? (meanPayout > 0 ? double.PositiveInfinity : 0) : meanPayout / meanBurden,
                g.Count(s => s.LeftBy is not null) / (double)n);
        }).OrderByDescending(r => r.MeanPayout * r.Count).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();

        var sold = samples.Where(s => s.Payout > 0 && s.LeftBy is null).ToList();
        var steps = StepGrid.Select(step =>
        {
            var above = sold.Where(s => PayoutPerBurden(s.Payout, s.Burden) >= step).ToList();
            return new LootTableStep(step, above.Count / (double)corpses, above.Sum(s => (double)s.Burden) / corpses, above.Sum(s => (double)s.Payout) / corpses);
        }).ToList();

        return new LootTable
        {
            Ground = ground,
            Creatures = creatures,
            Corpses = corpses,
            Seed = seed,
            Source = source,
            ItemsPerCorpse = samples.Count / (double)corpses,
            PayoutPerCorpse = total / corpses,
            Rows = rows,
            Steps = steps,
            Sold = [.. sold.Select(s => new[] { s.Payout, s.Burden, UsesSlot(s.Key.ItemType) ? 1L : 0L })],
        };
    }

    /// <summary>The payout per burden unit: infinite for a weightless item that pays, 0 for one that does not.</summary>
    /// <param name="payout">The payout.</param>
    /// <param name="burden">The burden.</param>
    public static double PayoutPerBurden(long payout, long burden) => payout <= 0 ? 0 : burden <= 0 ? double.PositiveInfinity : payout / (double)burden;

    /// <summary>
    /// The floor for the rest of a load cycle (docs/loot-table.md, "The rule"). The room left is shared out over <paramref name="corpsesLeft"/> corpses as a burden and a slot budget a corpse, b and s. Each sold sample is scored by
    /// its payout over the share of the two budgets it uses, <c>payout / (burden / b + slot / s)</c>, and the samples are taken best first, as many as the budgets of the table's own corpses hold. The score of the first that does not
    /// fit is the line T: an item is worth its room when its payout reaches <c>T / b</c> a burden unit plus <c>T / s</c> a slot (<see cref="LootTableFloor"/>). Sell loot under that line would be dropped again before the trip for a
    /// better find of this ground. Null when every sample fits (no floor is needed) or no corpse is left.
    /// </summary>
    /// <param name="roomBurden">The burden she may still add before the cycle's line at its end.</param>
    /// <param name="roomSlots">The main pack's free slots.</param>
    /// <param name="corpsesLeft">The corpses she is expected to loot before the trip.</param>
    public LootTableFloor? FloorFor(long roomBurden, int roomSlots, double corpsesLeft)
    {
        if (corpsesLeft <= 0 || Sold.Count == 0)
        {
            return null;
        }

        // A budget of nothing is held to a tiny one, so its price is very high rather than a division by zero.
        var b = Math.Max(1e-6, roomBurden / corpsesLeft);
        var s = Math.Max(1e-6, roomSlots / corpsesLeft);
        double Score(long[] x) => x[0] / ((x[1] / b) + (x[2] / s));
        var order = Sold.Where(x => x[0] > 0 && (x[1] > 0 || x[2] > 0)).Select(x => (Item: x, Score: Score(x))).OrderByDescending(x => x.Score).ToList();
        double burdenLeft = b * Corpses, slotsLeft = s * Corpses;
        var taken = 0;
        foreach (var (item, score) in order)
        {
            if (item[1] > burdenLeft || item[2] > slotsLeft)
            {
                return new LootTableFloor(score / b, score / s, string.Create(
                    CultureInfo.InvariantCulture,
                    $"the loot table of {Ground} ({Corpses} corpses of ACE's generator, seed {Seed}): {corpsesLeft:0.#} corpse(s) left before the trip share the room (burden {roomBurden}, {roomSlots} slot(s)) as {b:0.#} burden and {s:0.###} slot a corpse; the best {taken} of the table's {order.Count} sold items fill it, the line {score:0} (payout {score / b:0.##} a burden unit plus {score / s:0} a slot)"));
            }

            burdenLeft -= item[1];
            slotsLeft -= item[2];
            taken++;
        }

        return null;
    }

    /// <summary>True when an item paying <paramref name="payout"/> is under <paramref name="floor"/>: its payout does not reach the floor's price of its burden and its slot.</summary>
    /// <param name="floor">The floor.</param>
    /// <param name="payout">The item's payout.</param>
    /// <param name="burden">Its burden.</param>
    /// <param name="itemType">Its ItemType (<see cref="UsesSlot"/>).</param>
    public static bool Under(LootTableFloor floor, long payout, long burden, uint itemType)
    {
        ArgumentNullException.ThrowIfNull(floor);
        return payout < (floor.PerBurden * Math.Max(0, burden)) + (UsesSlot(itemType) ? floor.PerSlot : 0);
    }

    /// <summary>The table as JSON (the file <c>cache\loot-table\&lt;ground&gt;.json</c>).</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>A table written by <see cref="ToJson"/>.</summary>
    /// <param name="json">The file's text.</param>
    public static LootTable FromJson(string json) => JsonSerializer.Deserialize<LootTable>(json, JsonOptions) ?? throw new FormatException("the loot table file is empty");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private static double Sd(IEnumerable<double> values, double mean)
    {
        var list = values.ToList();
        return list.Count < 2 ? 0 : Math.Sqrt(list.Sum(v => (v - mean) * (v - mean)) / (list.Count - 1));
    }
}

/// <summary>Where the ground tables live: the host reads the text of a ground's table file (the client does no file I/O of its own: hosts supply bytes and streams).</summary>
public interface ILootTableFiles
{
    /// <summary>The text of the ground's table, or null when there is none.</summary>
    /// <param name="ground">The ground's key.</param>
    string? ReadText(string ground);

    /// <summary>Where the ground's table is read from, for the log.</summary>
    /// <param name="ground">The ground's key.</param>
    string Where(string ground);
}

/// <summary>
/// The ground tables the tool wrote (<see cref="Directory"/> of the repository), read once a ground through the files the host supplies (<see cref="Use"/>). A ground with no file, or a session whose host supplied none, has no table,
/// and the caller names <see cref="MissingTodo"/> once.
/// </summary>
public static class LootTableStore
{
    /// <summary>The name a ground with no table carries in the log.</summary>
    public const string MissingTodo = "TODO(loot-table-missing)";

    /// <summary>Where <c>tools\loot-table.ps1</c> writes the tables, under the repository.</summary>
    public const string Directory = "cache/loot-table";

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (LootTable? Table, string Why)> Cache = new(StringComparer.Ordinal);
    private static ILootTableFiles? _files;

    /// <summary>The host's files (its start-up sets them once); every table read before is forgotten.</summary>
    /// <param name="files">The files, or null for none.</param>
    public static void Use(ILootTableFiles? files)
    {
        _files = files;
        Cache.Clear();
    }

    /// <summary>The ground's table, or null with why not.</summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="why">Where the table was read, or why there is none.</param>
    public static LootTable? For(string ground, out string why)
    {
        var files = _files;
        if (files is null)
        {
            why = $"{MissingTodo}: the host supplied no loot table files";
            return null;
        }

        var entry = Cache.GetOrAdd(ground, g =>
        {
            var where = files.Where(g);
            try
            {
                return files.ReadText(g) is not { } text
                    ? (null, $"{MissingTodo}: no {where}; run pwsh -File tools\\loot-table.ps1 ground {g}")
                    : (LootTable.FromJson(text), $"read {where}");
            }
            catch (Exception e) when (e is JsonException or FormatException or IOException or UnauthorizedAccessException)
            {
                return (null, $"{MissingTodo}: {where} did not read: {e.Message}");
            }
        });
        why = entry.Why;
        return entry.Table;
    }
}
