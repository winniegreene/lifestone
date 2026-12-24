using System.Globalization;
using System.Text.Json;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>
/// M7 maps (docs/dungeon-maps.md): her chance of dying against each mixed pack of the list (the world walk's spots verb writes the packs its ranking judges, one a line, as <c>236x3,22589x2</c>), for the maps' spot ranking to
/// read in place of its share rule. Each kind is fought with the rank's own choice of her bolt (<see cref="Ranking.Choose"/>) and its attacks sampled as the rank samples them; the pack is <see cref="Commands.MixedDeathChance"/>.
/// With <c>--healed</c> (dungeon-fit, docs/dungeon-fit.md) the figure the ranking reads is the share of fights with her heals not won (<see cref="InFight.Run"/>: dead, out of mana or stalled), the client's war pick bolting;
/// the bolts-only figure is kept beside it. With <c>--packs-reuse</c> the rows an existing file holds are kept and only the packs it lacks are fought. Writes one JSON file.
/// </summary>
internal static class Packs
{
    public static int Run(Options options)
    {
        var list = options.PackList ?? throw new ArgumentException("packs needs --pack-list FILE (the spots verb's packs.txt) and --packs-file FILE");
        var path = options.PacksFile ?? throw new ArgumentException("packs needs --packs-file FILE");
        if (options.Healed && options.HealedFights is null)
        {
            options = options with { HealedFights = Kills.DefaultHealedFights };
        }

        var lines = File.ReadLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var kept = options.PacksReuse && File.Exists(path) ? KeptRows(path, options) : [];
        var her = World.RestoreHer(options);
        var herHealth = (int)her.Health.MaxValue;
        var herState = Ranking.HerState(her);
        var drift = new List<string>();

        // Each kind once: her bolts on it, its sampled attacks; every kind meets the same her (restored afresh after one that leaves her changed, as kills does).
        var kinds = new Dictionary<uint, (Commands.PackMember Member, Creature Monster, Strike Pick, BlowReport Blows, FightPlan? Plan)?>();
        (Commands.PackMember Member, Creature Monster, Strike Pick, BlowReport Blows, FightPlan? Plan)? KindOf(uint wcid)
        {
            if (kinds.TryGetValue(wcid, out var known))
            {
                return known;
            }

            (Commands.PackMember, Creature, Strike, BlowReport, FightPlan?)? kind = null;
            try
            {
                var monster = World.BuildCreature(wcid);
                monster.GetCombatTable(); // as Blows.SampleSpawn loads it
                if (monster.CombatTable is null)
                {
                    // ACE's Creature.GetCombatManeuver logs "CombatTable is null" and returns nothing for it: it has no attacks to fight with (a Storage Crate, weenie 87150).
                    Console.Error.WriteLine(Line($"TODO(fight-sim-creature-{wcid}): weenie {wcid} '{monster.Name}' has no combat table, so it cannot fight; every pack that holds it is left out of the packs file"));
                    monster.Destroy(false);
                    kinds[wcid] = null;
                    return null;
                }

                var bolts = Strikes.ClientBolts(her, options.With, null, monster, options.InHand, options.Distance); // the client's war pick at this creature (WarCap.LiveSpells)
                var (best, pick, plan) = options.Healed ? Ranking.ChooseWithPlan(her, monster, bolts, options) : Ranking.ChooseBoth(her, monster, bolts, options) is var (b, p) ? (b, p, (FightPlan?)null) : default;
                if (best is { } chosen && pick is { } picked)
                {
                    var blows = Blows.Sample(monster, her, options.Fights, options.FightSeconds, applyDebuffs: true);
                    kind = (new Commands.PackMember(chosen.Strike, (int)monster.Health.MaxValue, Commands.RegenPerTick(monster), blows, chosen.Kill.MeanSeconds) { Ends = KillEndsOn.Of(her, monster, options.Ends) }, monster, picked.Strike, blows, plan);
                }
                else
                {
                    monster.Destroy(false);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.Error.WriteLine(Line($"TODO(fight-sim-creature-{wcid}): ACE could not fight weenie {wcid} offline ({e.GetType().Name}: {e.Message.Split('\n')[0]})"));
            }

            kinds[wcid] = kind;
            var now = Ranking.HerState(her);
            if (now != herState)
            {
                drift.Add(Line($"her state changed while weenie {wcid} was sampled: maximum health {herState.Health} -> {now.Health}, stamina {herState.Stamina} -> {now.Stamina}, mana {herState.Mana} -> {now.Mana}, enchantments {herState.Enchantments} -> {now.Enchantments}; restored afresh"));
                her = World.RestoreHer(options);
                herState = Ranking.HerState(her);
            }

            return kind;
        }

        var todo = lines.Where(l => !kept.ContainsKey(l)).ToArray();
        var parsed = new List<(string Line, List<(uint Wcid, int Count)> Parts)>();
        foreach (var line in todo)
        {
            parsed.Add((line, [.. line.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(part => part.Split('x')).Select(bits => (uint.Parse(bits[0], CultureInfo.InvariantCulture), bits.Length > 1 ? int.Parse(bits[1], CultureInfo.InvariantCulture) : 1))]));
        }

        // Every kind first, so the fights with her heals meet one her (HerFight reads her once).
        foreach (var wcid in parsed.SelectMany(p => p.Parts).Select(p => p.Wcid).Distinct().Order())
        {
            KindOf(wcid);
        }

        var herFight = options.Healed ? HerFight.Of(her, options.CastOverhead, World.TriedIds(options.With)).Playing(options.Ends, options.StartHealth, options.StartStamina, options.StartMana, options.Starts) : null;
        var foes = new Dictionary<uint, FoeFight>();
        var rows = new List<object>(kept.Values);
        var done = 0;
        foreach (var (line, parts) in parsed)
        {
            if (++done % 200 == 0)
            {
                Console.Error.WriteLine(Line($"  {done} of {parsed.Count} packs..."));
            }

            if (parts.Any(p => kinds[p.Wcid] is null))
            {
                rows.Add(new { pack = line, error = "a kind the simulator could not fight" });
                continue;
            }

            var members = parts.SelectMany(p => Enumerable.Repeat(kinds[p.Wcid]!.Value.Member, p.Count)).ToList();
            var (dies, loss) = Commands.MixedDeathChance(members, options.CastOverhead, herHealth, 1000);
            if (herFight is null)
            {
                rows.Add(new { pack = line, death = dies, mean_loss = double.IsFinite(loss) ? loss : (double?)null });
                continue;
            }

            var pack = new List<FoeFight>();
            foreach (var (wcid, count) in parts)
            {
                if (!foes.TryGetValue(wcid, out var foe))
                {
                    var kind = kinds[wcid]!.Value;
                    foe = foes[wcid] = FoeFight.Of(herFight, kind.Monster, kind.Pick, kind.Blows, kind.Plan);
                }

                pack.AddRange(Enumerable.Repeat(foe, count));
            }

            var healed = InFight.Run(herFight, pack, FightMode.Heals, options.HealedFights!.Value, 20261119 + pack.Count);
            rows.Add(new
            {
                pack = line,
                death = healed.NotWon, // what the spot ranking reads: the share of fights with her heals not won
                death_bolts_only = dies,
                dies_healed = healed.Dies,
                out_of_mana_healed = healed.OutOfMana,
                mean_loss = double.IsFinite(loss) ? loss : (double?)null,
            });
        }

        foreach (var kind in kinds.Values)
        {
            kind?.Monster.Destroy(false);
        }

        var model = options.Healed ? Line($"healed: the share of {options.HealedFights} fights with her heals not won (InFight.Run), the bolts-only race (Commands.MixedDeathChance, 1000 fights) beside it") : "bolts only: Commands.MixedDeathChance, 1000 fights a pack";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(new { character = her.Name, level = her.Level ?? 0, source = Line($"fight-sim packs --her {her.Name}{(options.InHand is null ? string.Empty : " --in-hand " + options.InHand)} ({model}; each creature's attacks over {options.Fights} fights of {options.FightSeconds:0} s on {Blows.Spawns} spawns, ACE's rolls seeded, seed {options.Seed})"), death_model = options.Healed ? "healed" : "bolts only", her_restored = drift, packs = rows }, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var line in drift)
        {
            Console.WriteLine("TODO(fight-sim-her-drift): " + line);
        }

        Console.WriteLine(Line($"packs: {her.Name} level {her.Level}: {rows.Count} packs written to {path} ({kept.Count} kept, {parsed.Count} fought); her restored afresh {drift.Count} times"));
        return 0;
    }

    /// <summary>The rows of an existing packs file, by pack, when it was written under the same death model (a file of the other model is fought again in full).</summary>
    private static Dictionary<string, object> KeptRows(string path, Options options)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var model = doc.RootElement.TryGetProperty("death_model", out var m) ? m.GetString() : "bolts only";
        if (model != (options.Healed ? "healed" : "bolts only"))
        {
            Console.WriteLine(Line($"packs: {path} was written under the death model '{model}': every pack is fought again"));
            return [];
        }

        var rows = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.GetProperty("packs").EnumerateArray())
        {
            rows[p.GetProperty("pack").GetString()!] = p.Clone();
        }

        return rows;
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
