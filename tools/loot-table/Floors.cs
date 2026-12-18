// The floors command (docs/loot-table.md, "Her loot floors"): a [Loot] line for each ground, worked out from the loot tables already written and the rates measured in a run. It reads files only: no ACE, no database,
// no dats, and it writes nothing.

using System.Globalization;
using Lifestone.Client.Session.Mage;

namespace Lifestone.LootTable;

/// <summary>The floors command: reads the tables and the measured inputs, and prints one <c>[Loot]</c> line a ground.</summary>
internal static class Floors
{
    public const string Usage = """
        loot-table floors: the [Loot] lines of a character's settings file, from the loot tables and a run's measured rates.

          floors --inputs FILE [--tables DIR] [--hours H] [--fill-percent P] [--burden-room B] [--rates-of GROUND=MEASURED ...]

          --inputs FILE       a TSV with the columns ground, measured_on, kills_per_hour, kept_to_look_per_corpse, free_main_slots_at_start
          --tables DIR        the tables (<ground>.json) to read (default cache\loot-table of the outermost checkout)
          --hours H           the cycle the main pack fills over (default 1)
          --fill-percent P    how full the main pack gets, in percent (default 80)
          --burden-room B     the burden the sell loot may add (default 20000)
          --rates-of G=M      a ground with no row of its own takes the measured ground M's row; repeat, or join with ','
        """;

    private sealed record Row(string Ground, string MeasuredOn, double KillsPerHour, double KeptToLookPerCorpse, int FreeSlotsAtStart);

    public static int Run(string[] args)
    {
        string? inputs = null;
        string? tables = null;
        var hours = 1.0;
        var fill = 80;
        var burdenRoom = 20000.0;
        var ratesOf = new List<(string Ground, string Measured)>();
        for (var i = 1; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            switch (args[i])
            {
                case "--inputs":
                    inputs = Path.GetFullPath(Next());
                    break;
                case "--tables":
                    tables = Path.GetFullPath(Next());
                    break;
                case "--hours":
                    hours = double.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--fill-percent":
                    fill = int.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--burden-room":
                    burdenRoom = double.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--rates-of":
                    foreach (var pair in Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var at = pair.IndexOf('=', StringComparison.Ordinal);
                        if (at <= 0 || at == pair.Length - 1)
                        {
                            throw new ArgumentException($"--rates-of takes GROUND=MEASURED, not '{pair}'");
                        }

                        ratesOf.Add((pair[..at], pair[(at + 1)..]));
                    }

                    break;
                default:
                    throw new ArgumentException($"unknown option {args[i]}\n{Usage}");
            }
        }

        if (inputs is null)
        {
            throw new ArgumentException($"floors needs --inputs\n{Usage}");
        }

        if (hours <= 0 || fill is < 0 or > 100 || burdenRoom < 0)
        {
            throw new ArgumentException("--hours is above 0, --fill-percent 0 to 100 and --burden-room 0 or more");
        }

        tables ??= Path.Combine(Checkout.Outermost(), "cache", "loot-table");
        var rows = ReadInputs(inputs);
        var order = new List<(string Ground, Row Row)>();
        foreach (var row in rows)
        {
            order.Add((row.Ground, row));
            foreach (var (ground, measured) in ratesOf.Where(r => r.Measured == row.Ground))
            {
                order.Add((ground, row));
            }
        }

        if (ratesOf.FirstOrDefault(r => rows.All(row => row.Ground != r.Measured)) is { Ground: not null } orphan)
        {
            throw new ArgumentException($"--rates-of {orphan.Ground}={orphan.Measured}: {orphan.Measured} has no row in {inputs}");
        }

        var c = CultureInfo.InvariantCulture;
        Console.WriteLine(string.Create(c, $"; [Loot] lines: tools\\loot-table.ps1 floors, the main pack filled to {fill}% over {hours:0.##} h, burden room {burdenRoom:0}; tables {tables}, inputs {inputs}"));
        foreach (var (ground, row) in order)
        {
            var path = Path.Combine(tables, ground + ".json");
            if (!File.Exists(path))
            {
                Console.WriteLine($"; {ground}: no table {path}");
                continue;
            }

            var table = Lifestone.Client.Session.Mage.LootTable.FromJson(File.ReadAllText(path));
            var corpses = row.KillsPerHour * hours;
            var slots = LootFloorSearch.SaleSlots(row.FreeSlotsAtStart, row.KeptToLookPerCorpse, corpses, fill);
            var rates = string.Create(c, $"rates of {row.Ground} ({row.MeasuredOn}: {row.KillsPerHour:0.##} kills an hour, {row.KeptToLookPerCorpse:0.####} kept to look a corpse, {row.FreeSlotsAtStart} free slots)");
            if (LootFloorSearch.Best(table, corpses, slots, burdenRoom) is not { } pick)
            {
                Console.WriteLine(string.Create(c, $"; {ground}: no floor fits {slots:0.##} sale slots over {corpses:0} corpses; {rates}"));
                continue;
            }

            Console.WriteLine(string.Create(c, $"{ground} = {pick.Pair} ; {pick.Items:0.#} items, burden {pick.Burden:0}, payout {pick.Payout:0} over {corpses:0} corpses ({table.Corpses} sampled, seed {table.Seed}); {slots:0.##} sale slots; {rates}"));
        }

        var named = order.Select(o => o.Ground).ToHashSet(StringComparer.Ordinal);
        var without = Directory.Exists(tables) ? Directory.GetFiles(tables, "*.json").Select(Path.GetFileNameWithoutExtension).Where(g => g is not null && !named.Contains(g)).Order(StringComparer.Ordinal).ToList() : [];
        if (without.Count > 0)
        {
            Console.WriteLine($"; no measured rates (no row and no --rates-of): {string.Join(", ", without)}");
        }

        return 0;
    }

    private static List<Row> ReadInputs(string path)
    {
        var lines = File.ReadAllLines(path).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0)
        {
            throw new ArgumentException($"{path} is empty");
        }

        var head = lines[0].Split('\t').Select(h => h.Trim()).ToList();
        int Column(string name) => head.IndexOf(name) is >= 0 and var at ? at : throw new ArgumentException($"{path} has no column {name}");
        var (g, m, k, kept, free) = (Column("ground"), Column("measured_on"), Column("kills_per_hour"), Column("kept_to_look_per_corpse"), Column("free_main_slots_at_start"));
        var rows = new List<Row>();
        foreach (var line in lines.Skip(1))
        {
            var cells = line.Split('\t');
            rows.Add(new Row(
                cells[g].Trim(),
                cells[m].Trim(),
                double.Parse(cells[k], CultureInfo.InvariantCulture),
                double.Parse(cells[kept], CultureInfo.InvariantCulture),
                int.Parse(cells[free], CultureInfo.InvariantCulture)));
        }

        return rows;
    }
}
