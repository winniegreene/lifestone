using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

namespace Lifestone.WorldWalk;

/// <summary>
/// The spots verb fed by the rating (docs/rating.md, "The ground rating"; <c>tools\dungeon-fit.ps1 -Rating</c>): her numbers for the ranking come from her <c>sheet.json</c> through <see cref="RatedSpotHer"/> in place of the
/// fight simulator's kills and packs files. The kinds are the maps run's <c>wcids.txt</c>.
/// </summary>
internal static class SpotRated
{
    /// <summary>Her numbers for the ranking, from the sheet of <c>--rating-sheet</c>; null with the reason printed when an input is missing.</summary>
    public static SpotHer? Her(WorldWalkOptions options)
    {
        var sheet = options.RatingSheet!;
        var list = Path.Combine(options.Out, "wcids.txt");
        if (!File.Exists(sheet) || !File.Exists(list) || !DatSet.Exists(options.DatDir))
        {
            Console.Error.WriteLine($"spots --rating-sheet needs the sheet file, the maps run's wcids.txt in --out and the dats (--dat-dir); missing: {(!File.Exists(sheet) ? sheet : !File.Exists(list) ? list : "the dats")}");
            return null;
        }

        var clock = Stopwatch.StartNew();
        using var dats = DatSet.Open(options.DatDir);
        var json = File.ReadAllText(sheet);
        using var doc = JsonDocument.Parse(json);
        var account = doc.RootElement.TryGetProperty("save", out var save) && save.ValueKind == JsonValueKind.Object ? save.GetProperty("account_name").GetString() ?? string.Empty : string.Empty;
        var tables = HerTables.FromDats(dats, account);
        var her = HerSheetFile.FromJson(json, tables);
        var body = RatedBody.FromSheetJson(json);
        var wcids = File.ReadLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => uint.Parse(l, CultureInfo.InvariantCulture)).Distinct().Order().ToArray();
        var times = CreatureAttackTimes.For(dats);
        var paces = CreaturePaces.For(dats);
        var read = clock.Elapsed.TotalSeconds;
        clock.Restart();
        var rated = RatedSpotHer.Of(her, body, wcids, times, paces, tables, options.DeathBar, new RatedSpotOptions
        {
            DeathAnimSeconds = RatedSpotHer.DeathAnimations(new DatAnimationSource(dats)),
        });
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spots: the rating in place of the simulator: {her.Name}'s sheet and the dats read in {read:0.0} s, {rated.Kills.Count} of {wcids.Length} kinds rated in {clock.Elapsed.TotalMilliseconds:0} ms; a pack is safe at a death chance of {options.DeathBar:0.###} or under"));
        foreach (var todo in her.Todos)
        {
            Console.WriteLine("spots: " + todo);
        }

        if (options.RatedKillsOut is { } path)
        {
            WriteKills(path, her, rated, wcids);
        }

        return rated;
    }

    /// <summary>Her rated numbers in the shape of the simulator's kills file, for dungeon-fit's report (its "bolts land" column reads <c>land</c> and <c>magic_defense</c>).</summary>
    private static void WriteKills(string path, HerSheet her, SpotHer rated, IReadOnlyList<uint> wcids)
    {
        var rows = new List<object>();
        foreach (var wcid in wcids)
        {
            if (!rated.Kills.TryGetValue(wcid, out var kill) || Bestiary.Find(wcid) is not { } kind)
            {
                rows.Add(new { wcid, error = $"TODO(rating-kind-{wcid}): the bestiary holds no kind for weenie {wcid}" });
                continue;
            }

            if (!kill.Attackable)
            {
                rows.Add(new { wcid, name = kill.Name, attackable = false, targeting_tactic = kind.Awareness.TargetingTactic ?? 0 });
                continue;
            }

            var best = KindRating.Of(her, kind).Best;
            rows.Add(new
            {
                wcid,
                name = kill.Name,
                level = kind.Identity.Level,
                xp = kill.Xp,
                spell = kill.SecondsPerKill is null ? "none" : best.Bolt.Name + (best.Vulnerable ? " after her vulnerability" : string.Empty),
                magic_defense = kind.Defence.MagicDefence,
                land = kill.SecondsPerKill is null ? (double?)null : best.LandChance,
                seconds_per_kill = kill.SecondsPerKill,
                reach_m = kill.ReachMetres,
                bolt_m_per_s = kill.BoltMetresPerSecond,
                death = kill.Death,
                mana_per_kill = kill.ManaPerKill,
                loss_per_kill = kill.LossPerKill,
                health_per_s = kill.HealthPerSecond,
                mana_per_health = kill.ManaPerHealth,
                mana_per_s = kill.ManaPerSecond,
                death_anim_s = kill.DeathAnimSeconds,
            });
        }

        var file = new
        {
            character = rated.Character,
            level = rated.Level,
            run_skill = rated.RunSkill,
            jump_skill = rated.JumpSkill,
            max_health = rated.MaxHealth,
            source = rated.Source,
            death_model = "rating: GroupRating's chance her loss reaches 0 health with the heals her mana pays, 1 for a fight it calls lost",
            death_bar = rated.DeathBar,
            quests = rated.Quests?.Order(StringComparer.OrdinalIgnoreCase).ToArray() ?? [],
            her_restored = Array.Empty<string>(),
            creatures = rows,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
    }
}
