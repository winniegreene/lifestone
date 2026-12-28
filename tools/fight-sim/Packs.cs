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
    /// <summary>The death model of a swordsman's file (docs/fight-sim.md, "The swing").</summary>
    private const string NoHeals = "no heals";

    public static int Run(Options options)
    {
        var list = options.PackList ?? throw new ArgumentException("packs needs --pack-list FILE (the spots verb's packs.txt) and --packs-file FILE");
        var path = options.PacksFile ?? throw new ArgumentException("packs needs --packs-file FILE");
        if (options.Healed && options.HealedFights is null)
        {
            options = options with { HealedFights = Kills.DefaultHealedFights };
        }

        var lines = File.ReadLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var her = World.RestoreHer(options);
        if (Swings.Wields(her))
        {
            return RunSwings(options, her, lines, path);
        }

        var deathModel = options.Healed ? "healed" : "bolts only";
        var kept = options.PacksReuse && File.Exists(path) ? KeptRows(path, deathModel) : [];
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
                if (Build(wcid) is not { } monster)
                {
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
                Console.Error.WriteLine(Unfought(wcid, e));
            }

            kinds[wcid] = kind;
            var now = Ranking.HerState(her);
            if (now != herState)
            {
                drift.Add(Line($"her state changed while weenie {wcid} was sampled: {Ranking.Changed(herState, now)}; restored afresh"));
                her = World.RestoreHer(options);
                herState = Ranking.HerState(her);
            }

            return kind;
        }

        var parsed = Parse(lines.Where(l => !kept.ContainsKey(l)));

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
                rows.Add(NotFought(line));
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
        return Write(path, her, options, model, deathModel, drift, rows, kept.Count);
    }

    /// <summary>A swordsman's packs (docs/fight-sim.md, "The swing"): each kind fought with his best swing at it, the pack raced with no heals.</summary>
    private static int RunSwings(Options options, Player him, string[] lines, string path)
    {
        var kept = options.PacksReuse && File.Exists(path) ? KeptRows(path, NoHeals) : [];
        var parsed = Parse(lines.Where(l => !kept.ContainsKey(l)));
        var fighter = SwingFighter.Of(him);
        var state = Ranking.HerState(him);
        var drift = new List<string>();
        var foes = new Dictionary<uint, SwingFoe?>();
        foreach (var wcid in parsed.SelectMany(p => p.Parts).Select(p => p.Wcid).Distinct().Order())
        {
            foes[wcid] = SwingAt(him, wcid, options, fighter);
            var now = Ranking.HerState(him);
            if (now != state)
            {
                drift.Add(Line($"her state changed while weenie {wcid} was sampled: {Ranking.Changed(state, now)}; restored afresh"));
                him = World.RestoreHer(options);
                state = Ranking.HerState(him);
            }
        }

        var rows = new List<object>(kept.Values);
        foreach (var (line, parts) in parsed)
        {
            if (parts.Any(p => foes[p.Wcid] is null))
            {
                rows.Add(NotFought(line));
                continue;
            }

            var race = SwingFights.Race(SwingFights.Order(parts.SelectMany(p => Enumerable.Repeat(foes[p.Wcid]!, p.Count))));
            rows.Add(new { pack = line, death = race.Dies, mean_loss = double.IsFinite(race.Loss) ? race.Loss : (double?)null });
        }

        var gaps = SwingReport.NoHeals;
        if (foes.Values.Any(f => f is not null && f.On.ItsBlows(f.Swing, false).Race.Notes.Contains(SwingReport.Debuffed)))
        {
            gaps += "; " + SwingReport.Debuffed;
        }

        Console.WriteLine(gaps);
        return Write(path, him, options, Line($"no heals: SwingFights.Race, {SwingFights.Fights} fights a pack with his stamina and his own regeneration counted, {SwingReport.Held(him)} in his hands, {SwingReport.Tried(options)}; {gaps}"), NoHeals, drift, rows, kept.Count);
    }

    /// <summary>A kind of a swordsman's packs with his best swing at it, or any swing when none hurts it (a pack he never clears); null when it cannot be fought.</summary>
    private static SwingFoe? SwingAt(Player him, uint wcid, Options options, SwingFighter fighter)
    {
        try
        {
            if (Build(wcid) is not { } monster)
            {
                return null;
            }

            using var on = new SwingsOn(him, monster, options, options.Casts, fighter);
            var foe = on.Read();
            monster.Destroy(false);
            return foe;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.Error.WriteLine(Unfought(wcid, e));
            return null;
        }
    }

    private static List<(string Line, List<(uint Wcid, int Count)> Parts)> Parse(IEnumerable<string> lines) =>
        [.. lines.Select(line => (line, line.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(part => part.Split('x'))
            .Select(bits => (uint.Parse(bits[0], CultureInfo.InvariantCulture), bits.Length > 1 ? int.Parse(bits[1], CultureInfo.InvariantCulture) : 1)).ToList()))];

    /// <summary>The creature, or null, and said, when it has no combat table: ACE's Creature.GetCombatManeuver then logs "CombatTable is null" and returns nothing, so it has no attacks to fight with (a Storage Crate, weenie 87150).</summary>
    private static Creature? Build(uint wcid)
    {
        var monster = World.BuildCreature(wcid);
        monster.GetCombatTable(); // as Blows.Ready loads it
        if (monster.CombatTable is not null)
        {
            return monster;
        }

        Console.Error.WriteLine(Line($"TODO(fight-sim-creature-{wcid}): weenie {wcid} '{monster.Name}' has no combat table, so it cannot fight; every pack that holds it is left out of the packs file"));
        monster.Destroy(false);
        return null;
    }

    private static string Unfought(uint wcid, Exception e) => Line($"TODO(fight-sim-creature-{wcid}): ACE could not fight weenie {wcid} offline ({e.GetType().Name}: {e.Message.Split('\n')[0]})");

    private static object NotFought(string pack) => new { pack, error = "a kind the simulator could not fight" };

    private static int Write(string path, Player her, Options options, string model, string deathModel, List<string> drift, List<object> rows, int kept)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(new { character = her.Name, level = her.Level ?? 0, source = Line($"fight-sim packs --her {her.Name}{(options.InHand is null ? string.Empty : " --in-hand " + options.InHand)} ({model}; each creature's attacks over {options.Fights} fights of {options.FightSeconds:0} s on {Blows.Spawns} spawns, ACE's rolls seeded, seed {options.Seed})"), death_model = deathModel, her_restored = drift, packs = rows }, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var line in drift)
        {
            Console.WriteLine("TODO(fight-sim-her-drift): " + line);
        }

        Console.WriteLine(Line($"packs: {her.Name} level {her.Level}: {rows.Count} packs written to {path} ({kept} kept, {rows.Count - kept} fought); her restored afresh {drift.Count} times"));
        return 0;
    }

    /// <summary>The rows of an existing packs file, by pack, when it was written under the same death model (a file of the other model is fought again in full).</summary>
    private static Dictionary<string, object> KeptRows(string path, string deathModel)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var model = doc.RootElement.TryGetProperty("death_model", out var m) ? m.GetString() : "bolts only";
        if (model != deathModel)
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
