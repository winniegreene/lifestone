// The loot table (docs/loot-table.md): ACE's own loot generator, run offline in memory over a creature's corpses.
//
// What it does: boots just enough of ACE (95ef426d, the build in server\runtime\ace\ of the main checkout) to build a creature from its world-database weenie (WorldObjectFactory.CreateNewWorldObject, as a generator does, its
// wielded treasure rolled) and to give it the corpse Creature_Death.cs GenerateTreasure (646-709) gives it: LootGenerationFactory.CreateRandomLootObjects over its DeathTreasure, the wielded treasure of the drop flags, and the
// create list through Creature.CreateListSelect. Each item is read as the corpse's CreateObject shows it (the client's Lifestone.Client.Session.Mage.CorpseLootKey) and priced at the ground's best buyer
// (MageLootThresholds.PayoutOf: ACE's Vendor.cs 591-598). The table is the client's own LootTable, written to cache\loot-table\ of the outermost checkout.
//
// What it never does: write to any database (the world is read through ACE's own cached reads and EF queries, no SaveChanges; the shard's config_properties are read by PropertyManager.GetBool/GetDouble, and
// PropertyManager.Initialize, the only path that writes them back, is never called; no GuidManager.Initialize: AceOffline.InstallMemoryGuids), open a socket, enter an object into a world, or save an object. The dats are
// opened read-only, so it runs beside the live server. Rares are not rolled (Corpse.TryGenerateRare needs a killer).
//
// How to run it: pwsh -File tools\loot-table.ps1 <command> ... (the script builds it when stale and sets the CLAUDE.md dotnet variables).

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Lifestone.LootTable;

internal static class Program
{
    public const string Usage = """
        loot-table: ACE's own loot generator, offline. Every number is the server's.

          creature WCID|NAME [--sell-at GROUND]     one creature's corpses, priced at a ground's vendors (default: no vendor, the whole Value)
          ground   KEY                              a ground of the catalog: its targets' corpses, priced at its vendors
          rank     [--level L] [--dungeon-fit FILE] [--top N]
                                                    every ground of the ladder's rungs (with their alternates) whose band holds L (default: every rung),
                                                    and the --top N open dungeons of a dungeon-fit fit.tsv, priced at the band's first ground's vendors
          floors   --inputs FILE [...]              the [Loot] lines of a settings file from the tables already written (no ACE; 'floors help')

          --corpses N         corpses sampled for each ground or creature (default 3000), split evenly over its creatures
          --seed N            the seed of ACE's rolls (default 0): one seed draws the same corpses in every run
          --out DIR           where the tables go (default cache\loot-table of the outermost checkout)
          --capacity C, --start-burden B, --slots S, --top-percent P, --minutes M, --corpses-per-hour K
                              the reference cycle the report's "worth taking" line is worked out for (docs/loot-table.md, "The reference cycle")
          --ace DIR           the ACE build (default: the one the tool was built against)
        """;

    private static string _aceDir = string.Empty;

    private static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        if (args[0] == "floors")
        {
            if (args.Length > 1 && args[1] is "-h" or "--help" or "help")
            {
                Console.WriteLine(Floors.Usage);
                return 0;
            }

            try
            {
                return Floors.Run(args); // reads files only: ACE is not loaded
            }
            catch (Exception e) when (e is ArgumentException or FormatException or IOException)
            {
                Console.Error.WriteLine(e.Message);
                return 2;
            }
        }

        try
        {
            var options = Options.Parse(args);
            _aceDir = options.AceDir ?? (Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "LifestoneAceDir")?.Value ?? string.Empty);
            if (!File.Exists(Path.Combine(_aceDir, "ACE.Server.dll")))
            {
                Console.Error.WriteLine($"no ACE.Server.dll in '{_aceDir}': pass --ace <folder of the ACE build>");
                return 2;
            }

            // ACE and its dependencies (EF Core, MySqlConnector, log4net, ...) load from the ACE folder, never copied here.
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                var path = Path.Combine(_aceDir, name.Name + ".dll");
                return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
            };
            return Run(options);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    // Kept out of Main so that no ACE type is touched before the resolver is in place.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(Options options)
    {
        AceOffline.Boot(_aceDir);
        var outDir = options.OutDir ?? Path.Combine(Checkout.Outermost(), "cache", "loot-table");
        Directory.CreateDirectory(outDir);
        var jobs = Jobs.For(options);
        var written = new List<(Job Job, Lifestone.Client.Session.Mage.LootTable Table)>();
        foreach (var job in jobs)
        {
            var started = DateTime.UtcNow;
            Lifestone.Client.Session.Mage.LootTable table;
            try
            {
                table = Sampler.Run(job, options);
            }
            catch (ArgumentException e) when (options.Command == "rank")
            {
                Console.Error.WriteLine($"[loot-table] {job.Key}: skipped: {e.Message}");
                continue;
            }

            File.WriteAllText(Path.Combine(outDir, job.Key + ".json"), table.ToJson());
            File.WriteAllText(Path.Combine(outDir, job.Key + ".md"), Report.Ground(job, table, options.Cycle));
            written.Add((job, table));
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[loot-table] {job.Key}: {table.Corpses} corpses, {table.ItemsPerCorpse:0.##} items and {table.PayoutPerCorpse:0} payout a corpse ({(DateTime.UtcNow - started).TotalSeconds:0} s)"));
        }

        if (options.Command == "rank")
        {
            var summary = Report.Summary(written, options);
            File.WriteAllText(Path.Combine(outDir, "summary.md"), summary);
            Console.WriteLine(summary);
            Console.WriteLine($"[loot-table] the tables: {outDir}");
        }
        else
        {
            Console.WriteLine(File.ReadAllText(Path.Combine(outDir, written[0].Job.Key + ".md")));
        }

        return 0;
    }
}

/// <summary>The reference load cycle the report's "worth taking" line is worked out for (docs/loot-table.md, "The reference cycle").</summary>
/// <param name="Capacity">Her burden capacity.</param>
/// <param name="StartBurden">Her burden at the cycle's start.</param>
/// <param name="Slots">The main pack's free slots at the start.</param>
/// <param name="TopPercent">The cycle's top line.</param>
/// <param name="Minutes">The cycle's length.</param>
/// <param name="CorpsesPerHour">The corpses looted an hour.</param>
internal sealed record ReferenceCycle(int Capacity = 26850, int StartBurden = 13420, int Slots = 92, int TopPercent = 150, double Minutes = 60, double CorpsesPerHour = 139)
{
    public long RoomBurden => ((long)Capacity * TopPercent / 100) - StartBurden;

    public double Corpses => CorpsesPerHour * Minutes / 60;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"capacity {Capacity}, burden {StartBurden} at the start, {Slots} free slots, top {TopPercent}% after {Minutes:0} min, {CorpsesPerHour:0} corpses an hour: room {RoomBurden} burden and {Slots} slots for {Corpses:0} corpses");
}

/// <summary>The command line.</summary>
internal sealed record Options
{
    public string Command { get; init; } = string.Empty;
    public string? Subject { get; init; }
    public string? SellAt { get; init; }
    public int? Level { get; init; }
    public string? DungeonFit { get; init; }
    public int Top { get; init; } = 10;
    public int Corpses { get; init; } = 3000;
    public int Seed { get; init; }
    public string? OutDir { get; init; }
    public string? AceDir { get; init; }
    public ReferenceCycle Cycle { get; init; } = new();

    public static Options Parse(string[] args)
    {
        var o = new Options { Command = args[0] };
        if (o.Command is not ("creature" or "ground" or "rank"))
        {
            throw new ArgumentException($"unknown command '{o.Command}'\n{Program.Usage}");
        }

        for (var i = 1; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            int Int() => int.Parse(Next(), CultureInfo.InvariantCulture);
            double Real() => double.Parse(Next(), CultureInfo.InvariantCulture);
            o = args[i] switch
            {
                "--sell-at" => o with { SellAt = Next() },
                "--level" => o with { Level = Int() },
                "--dungeon-fit" => o with { DungeonFit = Path.GetFullPath(Next()) },
                "--top" => o with { Top = Int() },
                "--corpses" => o with { Corpses = Int() },
                "--seed" => o with { Seed = Int() },
                "--out" => o with { OutDir = Path.GetFullPath(Next()) },
                "--ace" => o with { AceDir = Path.GetFullPath(Next()) },
                "--capacity" => o with { Cycle = o.Cycle with { Capacity = Int() } },
                "--start-burden" => o with { Cycle = o.Cycle with { StartBurden = Int() } },
                "--slots" => o with { Cycle = o.Cycle with { Slots = Int() } },
                "--top-percent" => o with { Cycle = o.Cycle with { TopPercent = Int() } },
                "--minutes" => o with { Cycle = o.Cycle with { Minutes = Real() } },
                "--corpses-per-hour" => o with { Cycle = o.Cycle with { CorpsesPerHour = Real() } },
                var s when !s.StartsWith("--", StringComparison.Ordinal) && o.Subject is null => o with { Subject = s },
                _ => throw new ArgumentException($"unknown option {args[i]}\n{Program.Usage}"),
            };
        }

        if (o.Command is "creature" or "ground" && o.Subject is null)
        {
            throw new ArgumentException($"{o.Command} needs a {(o.Command == "ground" ? "ground key" : "creature's id or name")}");
        }

        if (o.Corpses < 1)
        {
            throw new ArgumentException("--corpses must be at least 1");
        }

        return o;
    }
}

/// <summary>The checkout the outputs go to: the outermost folder above holding Lifestone.slnx (the main one from a worktree).</summary>
internal static class Checkout
{
    public static string Outermost()
    {
        string? found = null;
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Lifestone.slnx")))
            {
                found = dir.FullName;
            }
        }

        return found ?? throw new ArgumentException("run it from inside a Lifestone checkout, or pass --out");
    }
}
