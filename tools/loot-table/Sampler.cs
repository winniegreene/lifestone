// Follows ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Creature_Death.cs GenerateTreasure (646-709) (AGPL-3.0): the three sources of a corpse's items, in its order. No ACE source is copied
// (docs/third-party/fight-sim.md).

using System.Globalization;
using ACE.Database.Models.World;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Factories;
using ACE.Server.Managers;
using ACE.Server.WorldObjects;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using ClientTable = Lifestone.Client.Session.Mage.LootTable;

namespace Lifestone.LootTable;

/// <summary>One table to write: a ground (or a creature, or a dungeon) and the creatures whose corpses it samples, each with its weight.</summary>
/// <param name="Key">The table's file name (a ground's key, <c>creature-&lt;wcid&gt;</c>, <c>dungeon-&lt;key&gt;</c>).</param>
/// <param name="Title">What the table is of, for the report.</param>
/// <param name="Creatures">The creature weenies and their shares of the corpses.</param>
/// <param name="Buyers">The vendors that price the loot; empty prices it at the whole Value.</param>
/// <param name="SoldAt">Whose vendors those are, for the report.</param>
/// <param name="Band">The ladder rung's band, or null.</param>
internal sealed record Job(string Key, string Title, IReadOnlyList<(uint Wcid, string Name, double Weight)> Creatures, IReadOnlyList<LootBuyer> Buyers, string SoldAt, string? Band);

/// <summary>The jobs of a command line.</summary>
internal static class Jobs
{
    public static IReadOnlyList<Job> For(Options options) => options.Command switch
    {
        "creature" => [CreatureJob(options.Subject!, options.SellAt)],
        "ground" => [GroundJob(GroundCatalog.TryGet(options.Subject!) ?? throw new ArgumentException($"no ground '{options.Subject}' in the catalog"), null)],
        _ => RankJobs(options),
    };

    private static Job GroundJob(HuntingGround ground, string? band) => new(
        ground.Key,
        ground.Name,
        ground.Targets.Count > 0 ? [.. ground.Targets.Select(t => (t.Wcid, t.Name, 1.0))] : [.. (ground.Outdoor?.Creatures ?? []).Select(c => (c.Wcid, c.Name, 1.0))], // an outdoor ground names its creature table, not targets
        ground.LootBuyers,
        ground.Key + "'s vendors",
        band);

    private static Job CreatureJob(string subject, string? sellAt)
    {
        var found = FindCreatures(subject);
        if (found.Count != 1)
        {
            throw new ArgumentException(found.Count == 0 ? $"no creature named or numbered '{subject}'" : $"'{subject}' fits {found.Count} creature weenies; name one by its id: {string.Join(", ", found.Select(f => $"{f.Wcid} {f.Name}"))}");
        }

        var ground = sellAt is null ? null : GroundCatalog.TryGet(sellAt) ?? throw new ArgumentException($"no ground '{sellAt}' in the catalog");
        return new Job($"creature-{found[0].Wcid}", $"{found[0].Name} ({found[0].Wcid})", [(found[0].Wcid, found[0].Name, 1.0)], ground?.LootBuyers ?? [], ground is null ? "no vendor: the whole Value" : ground.Key + "'s vendors", null);
    }

    private static List<Job> RankJobs(Options options)
    {
        var ladder = LadderLoader.WarMage;
        var rungs = ladder.Rungs.Where(r => r.GroundKey is not null && (options.Level is not { } l || (r.Band.From <= l && l <= r.Band.To))).ToList();
        var jobs = new List<Job>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        HuntingGround? first = null;
        foreach (var rung in rungs)
        {
            foreach (var key in new[] { rung.GroundKey! }.Concat(rung.Alternates.Select(a => a.GroundKey)))
            {
                if (!seen.Add(key))
                {
                    continue;
                }

                if (GroundCatalog.TryGet(key) is not { } ground)
                {
                    Console.Error.WriteLine($"[loot-table] TODO(loot-table-ground): the rung {rung.Key}'s ground '{key}' has no profile in the catalog; skipped");
                    continue;
                }

                first ??= ground;
                jobs.Add(GroundJob(ground, string.Create(CultureInfo.InvariantCulture, $"{rung.Key} {rung.Band.From}-{rung.Band.To}")));
            }
        }

        if (options.DungeonFit is { } fit)
        {
            jobs.AddRange(DungeonJobs(fit, options.Top, first));
        }

        return jobs;
    }

    /// <summary>The open dungeons of a dungeon-fit <c>fit.tsv</c> (its <c>fights</c> column: "25 Blighted Putrid Moarsman, 3 Undead Lieutenant"), each creature weighted by its count.</summary>
    private static IEnumerable<Job> DungeonJobs(string fitTsv, int top, HuntingGround? sellAt)
    {
        var lines = File.ReadAllLines(fitTsv);
        var header = lines[0].Split('\t');
        int Col(string name) => Array.IndexOf(header, name) is var i and >= 0 ? i : throw new ArgumentException($"{fitTsv} has no '{name}' column");
        var (open, dungeon, key, fights) = (Col("open"), Col("dungeon"), Col("key"), Col("fights"));
        foreach (var row in lines.Skip(1).Select(l => l.Split('\t')).Where(r => r[open] == "True").Take(top))
        {
            var creatures = new List<(uint, string, double)>();
            foreach (var part in row[fights].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var space = part.IndexOf(' ', StringComparison.Ordinal);
                var count = double.Parse(part[..space], CultureInfo.InvariantCulture);
                var name = part[(space + 1)..];
                var weenies = FindCreatures(name).Where(c => c.Name == name).ToList();
                if (weenies.Count == 0)
                {
                    Console.Error.WriteLine($"[loot-table] TODO(loot-table-name): no creature weenie named '{name}' ({row[dungeon]}); skipped");
                    continue;
                }

                // a name several weenies carry: each an equal share of its count (the fit names creatures, not weenies)
                creatures.AddRange(weenies.Select(w => (w.Wcid, w.Name, count / weenies.Count)));
            }

            if (creatures.Count > 0)
            {
                yield return new Job("dungeon-" + row[key], row[dungeon] + " (dungeon-fit)", creatures, sellAt?.LootBuyers ?? [], sellAt is null ? "no vendor: the whole Value" : sellAt.Key + "'s vendors", null);
            }
        }
    }

    /// <summary>The creature weenies (WeenieType Creature) named <paramref name="subject"/>, or numbered by it.</summary>
    public static IReadOnlyList<(uint Wcid, string Name)> FindCreatures(string subject)
    {
        using var world = new WorldDbContext();
        var creatures = from w in world.Weenie
                        where w.Type == (int)WeenieType.Creature
                        join n in world.WeeniePropertiesString on w.ClassId equals n.ObjectId
                        where n.Type == (ushort)PropertyString.Name
                        select new { w.ClassId, n.Value };
        if (uint.TryParse(subject, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wcid))
        {
            return [.. creatures.Where(c => c.ClassId == wcid).AsEnumerable().Select(c => (c.ClassId, c.Value))];
        }

        return [.. creatures.Where(c => c.Value == subject).AsEnumerable().Select(c => (c.ClassId, c.Value))];
    }
}

/// <summary>Draws a job's corpses from ACE's own code and builds the client's table of them.</summary>
internal static class Sampler
{
    /// <summary>ACE's skill ids of the three defences (ACE.Entity/Enum/Skill.cs @95ef426d): a piece needing one is never picked up (the owner, 2026-11-22; KeepAsideRule.DefenceSkillNeeded).</summary>
    private static readonly Skill[] Defences = [Skill.MeleeDefense, Skill.MissileDefense, Skill.MagicDefense];

    public static ClientTable Run(Job job, Options options)
    {
        if (job.Creatures.Count == 0)
        {
            throw new ArgumentException($"TODO(loot-table-no-creatures): {job.Key} names no creature (no targets, no outdoor creature table)");
        }

        var thresholds = new MageLootThresholds { Buyers = job.Buyers };
        var dropFlags = PropertyManager.GetBool("creatures_drop_createlist_wield").Item ? DestinationType.WieldTreasure : DestinationType.Treasure; // Creature_Death.cs 667
        var weightSum = job.Creatures.Sum(c => c.Weight);
        var samples = new List<LootSample>();
        var corpse = 0;
        for (var c = 0; c < job.Creatures.Count; c++)
        {
            var (wcid, _, weight) = job.Creatures[c];
            var corpses = Math.Max(1, (int)Math.Round(options.Corpses * weight / weightSum));
            AceOffline.Seed(unchecked((options.Seed * 1_000_003) + (int)wcid)); // one seed, one creature: the same corpses in every run and in any job
            for (var i = 0; i < corpses; i++, corpse++)
            {
                if (WorldObjectFactory.CreateNewWorldObject(wcid) is not Creature creature)
                {
                    throw new ArgumentException($"weenie {wcid} is not a creature");
                }

                foreach (var wo in CorpseOf(creature, dropFlags))
                {
                    samples.Add(Sample(corpse, wo, thresholds));
                }
            }
        }

        var source = $"tools\\loot-table.ps1 (ACE 95ef426d: Creature_Death.cs GenerateTreasure 646-709, LootGenerationFactory.CreateRandomLootObjects; payout Vendor.cs 591-598 at {job.SoldAt})";
        return ClientTable.Build(job.Key, [.. job.Creatures.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Wcid} {c.Name} x{c.Weight / weightSum:0.###}"))], corpse, options.Seed, source, samples);
    }

    /// <summary>The corpse's items, as Creature_Death.cs GenerateTreasure (646-709) puts them there.</summary>
    private static IEnumerable<WorldObject> CorpseOf(Creature creature, DestinationType dropFlags)
    {
        if (creature.DeathTreasure is { } treasure)
        {
            foreach (var wo in LootGenerationFactory.CreateRandomLootObjects(treasure))
            {
                yield return wo;
            }
        }

        foreach (var item in creature.Inventory.Values.Concat(creature.EquippedObjects.Values).Where(i => (i.DestinationType & dropFlags) != 0).ToList())
        {
            if (item.Bonded != BondedStatus.Destroy)
            {
                yield return item;
            }
        }

        if (creature.Biota.PropertiesCreateList is { } list)
        {
            var createList = list.Where(i => (i.DestinationType & DestinationType.Contain) != 0 || ((i.DestinationType & DestinationType.Treasure) != 0 && (i.DestinationType & DestinationType.Wield) == 0)).ToList();
            foreach (var entry in Creature.CreateListSelect(createList))
            {
                if (WorldObjectFactory.CreateNewWorldObject(entry) is { } wo)
                {
                    yield return wo;
                }
            }
        }
    }

    private static LootSample Sample(int corpse, WorldObject wo, MageLootThresholds thresholds)
    {
        var key = new CorpseLootKey(wo.WeenieClassId, (uint)wo.ItemType, wo.UiEffects is { } effects && effects != 0);
        var value = (long)(wo.Value ?? 0);
        var payout = wo.WeenieType == WeenieType.Coin ? value : thresholds.PayoutOf((uint)wo.ItemType, value);
        return new LootSample(corpse, key, wo.Name ?? string.Empty, value, wo.EncumbranceVal ?? 0, value <= 0 ? 0 : payout, LeftBy(wo));
    }

    /// <summary>The standing rule that leaves the item whatever its price (MageLootRules.Plan's), or null.</summary>
    private static string? LeftBy(WorldObject wo)
    {
        var wieldSkill = wo.WieldRequirements is WieldRequirement.Skill or WieldRequirement.RawSkill or WieldRequirement.Training && wo.WieldSkillType is { } s && Defences.Contains((Skill)s);
        if (wieldSkill || (wo.ItemSkillLimit is { } limit && Defences.Contains(limit)))
        {
            return "needs a defence skill (the owner, 2026-11-22)";
        }

        if (MageLootRules.IsPotion((uint)wo.ItemType, wo.WeenieType == WeenieType.Food ? MageLootRules.ConsumableFlag : 0))
        {
            return "a potion: left when she does not drink it (m6-loot-potions-unused), and a drink she uses while the stamina dance covers her mana (m6-loot-drinks-ditched)";
        }

        return null;
    }
}
