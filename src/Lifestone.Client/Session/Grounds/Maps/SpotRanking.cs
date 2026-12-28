using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Creatures;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>A walk through a dungeon's rooms on the way to another, as <c>SpotRanking.Crossing</c> judged it.</summary>
/// <param name="Metres">The map's walk to the portal, or -1 when no walk she survives was found or the map does not join the two rooms.</param>
/// <param name="Refused">Why she is not judged to survive the walk, or null.</param>
/// <param name="Unread">What the map could not judge, or null: with no walk and no refusal, nothing was judged.</param>
public sealed record MapCrossing(float Metres, string? Refused, string? Unread);

/// <summary>Her numbers against one creature kind, from the fight simulator (<c>fight-sim kills</c>: ACE's combat code offline on her as last saved).</summary>
/// <param name="Wcid">The kind.</param>
/// <param name="Name">Its name.</param>
/// <param name="Xp">The experience a kill gives her.</param>
/// <param name="SecondsPerKill">Her mean seconds a kill with her fastest bolt, or null when she cannot kill it.</param>
/// <param name="ReachMetres">Her cast range with that bolt (ACE's <c>VerifySpellRange</c>), or null. For one who swings, how far off he walks to a creature.</param>
/// <param name="BoltMetresPerSecond">That bolt's speed (its projectile's MaximumVelocity), or null. For one who swings, the speed he walks to it at.</param>
/// <param name="Death">Her chance of dying with one to six of it on her at once; index 0 is one.</param>
/// <param name="Attackable">False for a kind ACE does not let be attacked (PropertyBool Attackable false): it never counts as a hit, and it fights her only when <see cref="FightsUnharmed"/>.</param>
public sealed record SpotKill(uint Wcid, string Name, double Xp, double? SecondsPerKill, double? ReachMetres, double? BoltMetresPerSecond, IReadOnlyList<double> Death, bool Attackable = true)
{
    /// <summary>
    /// True for a kind she cannot attack that ACE still wakes and sends at her: one with a TargetingTactic (<c>Creature.AlertMonster</c>, Creature_Combat.cs:1129-1132 @95ef426d, "the invisible archers in Oswald's Dirk Quest"). A pack
    /// with it is never one she survives: she cannot kill it.
    /// </summary>
    public bool FightsUnharmed { get; init; }

    /// <summary>The spell and chance to land used for this rated kill, for the dungeon-fit export.</summary>
    public string? RatedSpell { get; init; }

    public double? RatedLandChance { get; init; }

    /// <summary>The pause before he walks to it, for one who swings (<see cref="SpotPace.WalkPauseSeconds"/>); null for a bolt, which flies to every creature. He walks to none that comes to him by itself.</summary>
    public double? ApproachPauseSeconds { get; init; }

    /// <summary>Her mean mana a kill, or null when the numbers do not say. Of one who swings, every figure of mana here is his stamina.</summary>
    public double? ManaPerKill { get; init; }

    /// <summary>Her mean health lost a kill with one on her, or null.</summary>
    public double? LossPerKill { get; init; }

    /// <summary>Her health back a second of healing (her heals on this kind), or null.</summary>
    public double? HealthPerSecond { get; init; }

    /// <summary>The mana a point of that healing costs, or null.</summary>
    public double? ManaPerHealth { get; init; }

    /// <summary>Her mana back a second at rest (her own regeneration and the stamina-to-mana dance), or null.</summary>
    public double? ManaPerSecond { get; init; }

    /// <summary>Its death animation's length (Ready to Dead), after which ACE starts the slot's delay, or null.</summary>
    public double? DeathAnimSeconds { get; init; }

    /// <summary>Passive recovery in combat stance. Mana is net of upkeep. Older kill files omit both rates.</summary>
    public double PassiveHealth { get; init; }

    public double PassiveMana { get; init; }

    /// <summary>The usable part of a level-up refill spread over the kills needed for the level.</summary>
    public double LevelMana { get; init; }

    public double LevelHealth { get; init; }

    /// <summary>Only the time still needed after the fight and looting. Casting a transfer or a heal takes its own time.</summary>
    public double? RestSeconds(double standing = 0) => Recovery(standing)?.Seconds;

    internal (double Seconds, double Mana)? Recovery(double standing)
    {
        if (ManaPerKill is not { } mana || ManaPerSecond is not { } manaRate)
        {
            return (0, 0);
        }

        // Health and mana tick through the cast loop (VitalsPolicy.Regen). Do not count the active
        // part of RestMana here, or spend time healing a second time to cover the same loss.
        var elapsed = (SecondsPerKill ?? 0) + standing;
        var loss = Math.Max(0, (LossPerKill ?? 0) - (PassiveHealth * elapsed) - LevelHealth);
        if (loss > 0 && HealthPerSecond is not > 0)
        {
            return null;
        }

        var heal = loss > 0 ? loss / HealthPerSecond!.Value : 0;
        var owed = Math.Max(0, mana + (loss * (ManaPerHealth ?? 0)) - (PassiveMana * (elapsed + heal)) - LevelMana);
        if (manaRate <= 0 && owed > 0)
        {
            return null;
        }

        return (heal + (owed > 0 ? owed / manaRate : 0), owed);
    }
}

/// <summary>
/// Which woken or called creatures a pack counts (docs/dungeon-maps.md, "Reaches her"). Neither matches the live record yet (F-1196): at the cells of the live peaks the line counts 1 to 3 and the rooms 17 to 30, where at most
/// 6 swung at her within 5 s (Tusker Armory and Barracks, Olthoi Brood Hive) and 11 were counted on Dora at her death in the hive.
/// </summary>
public enum PackReachRule
{
    /// <summary>The map's straight chase, or a ranged kind's clear line (<see cref="MapCandidate.Reaches"/>).</summary>
    Line,

    /// <summary>The line, or a walk over the map's ways from its room to hers within ACE's chase range (<c>SpotRanking.Chases</c>).</summary>
    Rooms,
}

/// <summary>Who the spots are ranked for: her name and level, the source of her numbers, the death chance at or under which a pack is one she survives, and her numbers by kind.</summary>
/// <param name="Character">Her name.</param>
/// <param name="Level">Her level.</param>
/// <param name="Source">What gave the numbers.</param>
/// <param name="DeathBar">The death chance at or under which she survives a pack.</param>
/// <param name="Kills">Her numbers by creature kind.</param>
public sealed record SpotHer(string Character, int Level, string Source, double DeathBar, IReadOnlyDictionary<uint, SpotKill> Kills)
{
    // Restrict voluntary shots only. Every spawn still contributes to alerts and pack risk.
    internal IReadOnlySet<uint>? HuntKinds { get; init; }

    internal bool Hunts(uint wcid) => HuntKinds is null || HuntKinds.Contains(wcid);

    /// <summary>Her running jump's flight on level ground, from her Run and Jump skills (<see cref="JumpReach.FlightMetres(Lifestone.Data.Physics.Objects.IPhysicsWeenie)"/>), or null when the numbers do not say.</summary>
    public float? JumpFlightMetres { get; init; }

    /// <summary>Her maximum health (ACE's, buffs in), or null when the numbers do not say.</summary>
    public double? MaxHealth { get; init; }

    /// <summary>Her Run skill, buffs counted, or null when the numbers do not say (her body's legs are then not walked: <see cref="MapWayLegs"/>).</summary>
    public int? RunSkill { get; init; }

    /// <summary>Her Jump skill, buffs counted, or null when the numbers do not say.</summary>
    public int? JumpSkill { get; init; }

    /// <summary>Her run speed in metres a second, from her Run skill as the client runs her (<see cref="Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed"/> times her run rate), or null when the numbers do not say. A tour's walks are timed by it.</summary>
    public double? RunMetresPerSecond { get; init; }

    /// <summary>What a kill costs her beyond its casting and its recovery (<see cref="SpotPace"/>); nothing unless the caller sets it.</summary>
    public SpotPace Pace { get; init; } = SpotPace.None;

    /// <summary>The pace measured of one who fights as she does.</summary>
    public SpotPace LivePace { get; init; } = SpotPace.MeasuredLive;

    /// <summary>These numbers at that pace.</summary>
    public SpotHer AtLivePace() => this with { Pace = LivePace };

    /// <summary>How many of the best spots a round is tried from, the best round kept.</summary>
    public int TourStarts { get; init; } = 1;

    /// <summary>Which creatures of a pack count as reaching her (<see cref="PackReachRule"/>; the spots verb's <c>--pack-reach</c>).</summary>
    public PackReachRule ReachRule { get; init; } = PackReachRule.Line;

    /// <summary>
    /// What ACE's rows say of a kind's call (<c>Bestiary.Alerting</c>), for one who goes to his creatures: each he goes to, and each that comes to him, is then judged with the pull his hunt counts for it
    /// (docs/rating.md section 16, "On a ground"). Null for one who casts from where she stands.
    /// </summary>
    internal Func<uint, CreatureAlerting>? Calls { get; init; }

    /// <summary>The simulator's death chance for mixed packs she was judged against (<c>fight-sim packs</c>), by <see cref="SpotRanking.PackKey"/>; empty when none was read.</summary>
    public IReadOnlyDictionary<string, double> PackDeaths { get; init; } = new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>
    /// The death chance of a pack (by <see cref="SpotRanking.PackKey"/>, one kind or many) at a pull the place left her that many seconds to wait for, or null when it is not rated; null when the numbers
    /// hold no session (the simulator's files: every fight from full bars). The rating's: a ranked fight starts at her pull's lines, and the seconds a place leaves her idle lift her from them
    /// (docs/rating.md, "A session on a ground").
    /// </summary>
    public Func<string, double, double?>? PackDeathAfterIdle { get; init; }

    // A healed simulation can veto a pull even when the session model thinks it is safe.
    internal SpotHer? SimulatedFights { get; init; }

    // The live bot's choice of target kinds, before sampling its fights in ACE.
    internal SpotHer? TargetPolicy { get; init; }

    /// <summary>
    /// dungeon-fit: the quests whose portals let her through (ACE's Portal.cs:246-255 @95ef426d: she holds the quest and cannot solve it again), and any the simulator was told to treat as held (<c>--quests</c>), compared
    /// as ACE's QuestManager compares names (OrdinalIgnoreCase); null when the numbers do not say (a quest-held way then counts as closed, as before).
    /// </summary>
    public IReadOnlySet<string>? Quests { get; init; }

    /// <summary>
    /// Reads the fight simulator's <c>kills</c> file. A kind written as not attackable is kept as one that never fights, or, with a TargetingTactic, as one that fights unharmed; a kind the simulator could not fight is left out (a pack with
    /// it is not judged safe).
    /// </summary>
    /// <param name="json">The file's text.</param>
    public static SpotHer FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var kills = new Dictionary<uint, SpotKill>();
        foreach (var c in root.GetProperty("creatures").EnumerateArray())
        {
            var wcid = c.GetProperty("wcid").GetUInt32();
            var name = c.TryGetProperty("name", out var n) ? n.GetString() ?? "(no name)" : "(no name)";
            if (c.TryGetProperty("attackable", out var attackable) && attackable.ValueKind == JsonValueKind.False)
            {
                kills[wcid] = new SpotKill(wcid, name, 0, null, null, null, [], Attackable: false)
                {
                    FightsUnharmed = c.TryGetProperty("targeting_tactic", out var tactic) && tactic.ValueKind == JsonValueKind.Number && tactic.GetInt32() != 0,
                };
                continue;
            }

            if (!c.TryGetProperty("xp", out var xp) || !c.TryGetProperty("death", out var death))
            {
                continue; // the simulator could not fight it: no numbers
            }

            double? Maybe(string field) => c.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            kills[wcid] = new SpotKill(wcid, name, xp.GetDouble(), Maybe("seconds_per_kill"), Maybe("reach_m"), Maybe("bolt_m_per_s"), [.. death.EnumerateArray().Select(d => d.GetDouble())])
            {
                ManaPerKill = Maybe("mana_per_kill"),
                LossPerKill = Maybe("loss_per_kill"),
                HealthPerSecond = Maybe("health_per_s"),
                ManaPerHealth = Maybe("mana_per_health"),
                ManaPerSecond = Maybe("mana_per_s"),
                DeathAnimSeconds = Maybe("death_anim_s"),
            };
        }

        float? flight = root.TryGetProperty("run_skill", out var run) && root.TryGetProperty("jump_skill", out var jump)
            ? JumpReach.FlightMetres(new OfflinePlayerWeenie(run.GetInt32(), jump.GetInt32()))
            : null;
        double? runSpeed = root.TryGetProperty("run_skill", out var runSkill) && new OfflinePlayerWeenie(runSkill.GetInt32()).TryGetRunRate(out var rate)
            ? Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed * rate
            : null;
        return new SpotHer(root.GetProperty("character").GetString() ?? "(no name)", root.GetProperty("level").GetInt32(), root.GetProperty("source").GetString() ?? string.Empty, root.GetProperty("death_bar").GetDouble(), kills)
        {
            JumpFlightMetres = flight,
            RunSkill = root.TryGetProperty("run_skill", out var runS) ? runS.GetInt32() : null,
            JumpSkill = root.TryGetProperty("jump_skill", out var jumpS) ? jumpS.GetInt32() : null,
            RunMetresPerSecond = runSpeed,
            MaxHealth = root.TryGetProperty("max_health", out var health) && health.ValueKind == JsonValueKind.Number ? health.GetDouble() : null,
            Quests = root.TryGetProperty("quests", out var quests) && quests.ValueKind == JsonValueKind.Array
                ? quests.EnumerateArray().Select(q => q.GetString()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase)
                : null,
        };
    }

    /// <summary>Reads the fight simulator's <c>packs</c> file: each mixed pack's death chance, by its key.</summary>
    /// <param name="json">The file's text.</param>
    public static Dictionary<string, double> PacksFromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var packs = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.GetProperty("packs").EnumerateArray())
        {
            if (p.TryGetProperty("death", out var death) && death.ValueKind == JsonValueKind.Number)
            {
                packs[p.GetProperty("pack").GetString()!] = death.GetDouble();
            }
        }

        return packs;
    }
}

/// <summary>
/// The best places to fight from in a dungeon, for her (M7 head start, docs/dungeon-maps.md): every candidate (<see cref="SpotFacts"/>) scored by the experience an hour she makes standing there, safely. The rules are ACE
/// @95ef426d's (WorldObject_Generators.cs, GeneratorProfile.cs, WorldObject_Tick.cs, Creature_Death.cs; cited in docs/dungeon-maps.md):
/// <list type="bullet">
/// <item><b>Reached.</b> Her walk in is routed by the spawns (the owner, 2026-11-20), not by a hand list: the shortest walk from the arrival over the ways she can take, a jump her flight clears, a drop whose falling damage does not
/// kill her, and an entry whose pack (the slots that notice her where the way puts her, <see cref="MapWay.Wakes"/>, with the friends they alert) she survives. A spot that walk does not reach scores nothing, and says what stops the
/// shortest walk.</item>
/// <item><b>Hits.</b> The slots with a clear line within her cast range with her fastest bolt for that kind, of kinds she can kill and ACE lets be attacked.</item>
/// <item><b>The pack.</b> Shooting a slot wakes it; with the slots that notice her where she stands, each of them wakes its friends (<see cref="MapSlot.Alerts"/>, one hop) that can see her room (ACE retargets an alerted creature that
/// cannot see its target to its home, Monster_Awareness.cs:143-150). Of those, the ones that reach her come, by <see cref="SpotHer.ReachRule"/>: the map's straight chase or ranged line (<see cref="MapCandidate.Reaches"/>), or with
/// <see cref="PackReachRule.Rooms"/> also a walk over the map's ways from their room to hers within ACE's chase range (<see cref="PackReach.ChaseRangeMetres"/>). Kinds ACE does not let be attacked never fight. A slot is hit only when that pack is one she survives; a spot whose standing pack alone is not is unsafe.
/// A pack of one kind is judged by the simulator's death chance with that many on her (one to six); a mixed pack by the simulator's own mixed fight when its verdict was read (<see cref="SpotHer.PackDeaths"/>), else by the
/// share rule (each kind's count over the most of it she survives, summed, at most one), and it is named to be judged (<c>fight-sim packs</c>). A kind with no numbers, or more than six of one, is not judged safe.</item>
/// <item><b>The hour.</b> A slot is free once its delay has passed after its death animation (strictly), and comes back at its generator's next tick (<see cref="Returns"/>): one kill a <c>R x (floor((k + a + d) / R) + 1)</c> seconds,
/// k her seconds a kill and the last bolt's flight, a the death animation, d the delay. A generator with no tick scores nothing; a generator keeps at most its MaxGeneratedObjects standing; a generator of random rows fills one
/// pick a tick, shared by its rows' Probabilities. Each kill also costs her the rest to get its mana and health back (<see cref="SpotKill.RestSeconds"/>). Her hour holds the kills that pay most a second of her time, first.</item>
/// </list>
/// The best of each room is ranked, by experience an hour, then fewer noticing her where she stands, the narrowest way into the room, then the shorter walk from the arrival.
/// </summary>
public static partial class SpotRanking
{
    /// <summary>The seconds in an hour.</summary>
    private const double Hour = 3600;

    private static readonly long[] _bursts = new long[Enum.GetValues<BurstMixes>().Length];

    /// <summary>The shots this process judged, by which mixes of their pack it judged (<see cref="PackTick.Bursts"/>): the spots verb prints the ones judged by the swap rule and the ones left out (<c>TODO(maps-burst-mixes)</c>).</summary>
    /// <param name="how">Which mixes.</param>
    public static long BurstsJudged(BurstMixes how) => Interlocked.Read(ref _bursts[(int)how]);
    /// <summary>
    /// How long after a kill a slot stands again: the first tick of the generator's interval <paramref name="tick"/> strictly past <paramref name="seconds"/> (the kill, the death animation and the delay; GeneratorProfile.IsAvailable is
    /// <c>now &gt; NextAvailable</c>, and the generator runs on its tick grid: WorldObject_Tick.cs:40-85).
    /// </summary>
    /// <param name="tick">The generator's RegenerationInterval, above 0.</param>
    /// <param name="seconds">The seconds from the spawn to the slot being free.</param>
    public static double Returns(double tick, double seconds) => tick * (Math.Floor(seconds / tick) + 1);

    /// <summary>The share of her maximum health a fall must leave her: the route's safety margin, so a pack at the landing meets her no weaker than half. Not retail: Lifestone's own.</summary>
    public const double FallHealthShare = 0.5;

    /// <summary>Whether the falling damage of <paramref name="proof"/>'s landing leaves her <see cref="FallHealthShare"/> of <paramref name="maxHealth"/> (true when her health is not known and the fall does no damage).</summary>
    /// <param name="proof">Her body's leg.</param>
    /// <param name="maxHealth">Her maximum health, or null.</param>
    public static bool FallLeavesHer(LegProof proof, double? maxHealth)
    {
        ArgumentNullException.ThrowIfNull(proof);
        return proof.FallDamage <= 0 || (maxHealth is { } health && health - proof.FallDamage >= health * FallHealthShare);
    }

    /// <summary>The damage ACE does to a player landing from a fall of <paramref name="dropMetres"/> from rest (<see cref="FallingDamage.FromHeight"/>).</summary>
    /// <param name="dropMetres">The fall's height.</param>
    public static double FallDamage(double dropMetres) => FallingDamage.FromHeight(dropMetres);

    /// <summary>A pack's key: its kinds and counts, the kinds in order, as <c>236x3,22589x2</c>.</summary>
    /// <param name="pack">The pack's kinds, one a creature.</param>
    public static string PackKey(IEnumerable<uint> pack) =>
        string.Join(",", pack.GroupBy(w => w).OrderBy(g => g.Key).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}x{g.Count()}")));

    /// <summary>The best spots of <paramref name="map"/> for <paramref name="her"/>, best first, one a room, at most <paramref name="most"/>; the map's header names her.</summary>
    /// <param name="map">A map with candidates.</param>
    /// <param name="her">Her numbers.</param>
    /// <param name="most">How many to keep.</param>
    /// <param name="asked">Where to add the keys of the mixed packs judged by the share rule (for <c>fight-sim packs</c>), or null.</param>
    public static DungeonMap Rank(DungeonMap map, SpotHer her, int most = 10, ICollection<string>? asked = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        return Rank(map, her, most, new Context(map, her, asked));
    }

    private static DungeonMap Rank(DungeonMap map, SpotHer her, int most, Context context)
    {
        var best = map.Candidates
            .Select(c => (C: c, Spot: context.Score(c)))
            .Where(s => s.Spot.XpPerHour > 0)
            .GroupBy(s => s.C.Cell)
            .Select(g => g.OrderByDescending(s => s.Spot.XpPerHour).ThenBy(s => s.C.Wakes.Count).First())
            .OrderByDescending(s => s.Spot.XpPerHour)
            .ThenBy(s => s.C.Wakes.Count)
            .ThenBy(s => s.C.Doorways.Count == 0 ? float.MaxValue : s.C.Doorways.Max())
            .ThenBy(s => s.Spot.WalkMetres is { } walked and >= 0 ? walked : float.MaxValue)
            .Take(most)
            .Select((s, i) => s.Spot with { Rank = i + 1 })
            .ToArray();
        var header = map.Header with { RankedFor = new MapRankedFor(her.Character, her.Level, her.Source) };
        return map with { Header = header, BestSpots = best };
    }

    /// <summary>
    /// The slots of the pack the ranking judges where she stands at <paramref name="spot"/>: the creatures that notice her there and the friends they alert, of them the ones that reach her (<see cref="PackReachRule"/>), as
    /// <c>StandWith</c> judges them before it scores a hit. Not the spot's <see cref="MapSpot.Wakes"/>, which counts the ones that reach her and the ones that do not.
    /// </summary>
    /// <param name="map">The map the spot was ranked on.</param>
    /// <param name="her">The numbers it was ranked for.</param>
    /// <param name="spot">One of its ranked spots.</param>
    public static IReadOnlyList<int> StandingPack(DungeonMap map, SpotHer her, MapSpot spot)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(spot);
        var candidate = map.Candidates.First(c => c.Id == spot.Candidate);
        return [.. new Context(map, her, null).Standing(candidate).Order()];
    }

    /// <summary>One candidate of <paramref name="map"/> scored for <paramref name="her"/>, ranked or not (its <see cref="MapSpot.Reason"/> says why it pays or does not): for the tests.</summary>
    /// <param name="map">A map with candidates.</param>
    /// <param name="her">Her numbers.</param>
    /// <param name="candidate">One of its candidates.</param>
    internal static MapSpot Score(DungeonMap map, SpotHer her, MapCandidate candidate) => new Context(map, her, null).Score(candidate);

    /// <summary>The same score, with the slots in a clear line whose shot is left out because a pack it brings is one she is not judged to survive, or has more mixes than are judged (<c>TODO(maps-burst-mixes)</c>), added to <paramref name="unsafeShots"/>.</summary>
    internal static MapSpot Score(DungeonMap map, SpotHer her, MapCandidate candidate, ICollection<int> unsafeShots) => new Context(map, her, null).Score(candidate, unsafeShots);

    /// <summary>
    /// A walk through <paramref name="map"/>'s rooms on the way to another dungeon, judged as her walk in is (the ways she can take, a jump her flight clears, a drop that does not kill her, every pack where a way puts her):
    /// from where a portal put her (<paramref name="fromCell"/>) to the room of the portal she takes on (<paramref name="toCell"/>). The pack where she lands is judged when the map read one there: its arrival's, or an inner portal's
    /// destination's.
    /// </summary>
    /// <param name="map">A map with its ways' packs.</param>
    /// <param name="her">Her numbers.</param>
    /// <param name="fromCell">Where she lands.</param>
    /// <param name="fromPoint">Its point.</param>
    /// <param name="toCell">The room of the portal she takes on.</param>
    /// <param name="toPoint">The portal's point.</param>
    internal static MapCrossing Crossing(DungeonMap map, SpotHer her, uint fromCell, Vector3 fromPoint, uint toCell, Vector3 toPoint)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        return new Context(map, her, null).Cross(fromCell, fromPoint, toCell, toPoint);
    }

    /// <summary>The most of each kind she survives at once: the largest count from one to six whose death chance is at or under the bar, 0 when even one is not.</summary>
    /// <param name="kill">Her numbers against the kind.</param>
    /// <param name="bar">The bar.</param>
    public static int MostAtOnce(SpotKill kill, double bar)
    {
        ArgumentNullException.ThrowIfNull(kill);
        var most = 0;
        for (var n = 1; n <= kill.Death.Count; n++)
        {
            if (kill.Death[n - 1] <= bar)
            {
                most = n;
            }
            else
            {
                break;
            }
        }

        return most;
    }

    /// <summary>Whether the fight shoots a kind: one ACE lets be attacked, that she can kill, and that she wins against alone within the bar (a generated ground's target rule, docs/session.md section 217.1).</summary>
    /// <param name="kill">Her numbers against the kind.</param>
    /// <param name="bar">The bar.</param>
    public static bool IsTarget(SpotKill kill, double bar)
    {
        ArgumentNullException.ThrowIfNull(kill);
        return kill.Attackable && kill.SecondsPerKill is not null && MostAtOnce(kill, bar) >= 1;
    }

    /// <summary>Whether she survives a pack of these kinds at once (the rules above).</summary>
    /// <param name="pack">The slots' kinds.</param>
    /// <param name="her">Her numbers.</param>
    public static bool Survives(IEnumerable<uint> pack, SpotHer her) => Judge(pack, her) is null;

    /// <summary>Why she does not survive a pack of these kinds at once, or null when she does.</summary>
    /// <param name="pack">The slots' kinds.</param>
    /// <param name="her">Her numbers.</param>
    /// <param name="asked">Where to add a mixed pack's key when the share rule judged it, or null.</param>
    public static string? Judge(IEnumerable<uint> pack, SpotHer her, ICollection<string>? asked = null) => JudgeAfter(pack, her, asked, 0);

    /// <summary>The same, at a pull the place left her <paramref name="idleSeconds"/> to wait for: read only by numbers that hold a session (<see cref="SpotHer.PackDeathAfterIdle"/>).</summary>
    private static string? JudgeAfter(IEnumerable<uint> pack, SpotHer her, ICollection<string>? asked, double idleSeconds)
    {
        ArgumentNullException.ThrowIfNull(her);
        var fighting = new List<uint>();
        var unknown = new List<uint>();
        var unharmed = new List<SpotKill>();
        foreach (var wcid in pack)
        {
            if (!her.Kills.TryGetValue(wcid, out var kill))
            {
                unknown.Add(wcid);
            }
            else if (kill.Attackable)
            {
                fighting.Add(wcid);
            }
            else if (kill.FightsUnharmed)
            {
                unharmed.Add(kill);
            }

            // else a kind ACE does not let be attacked and does not wake: it never fights
        }

        if (unknown.Count > 0)
        {
            return $"the simulator has no numbers for creature {string.Join(", ", unknown.Distinct().Order())}";
        }

        if (unharmed.Count > 0)
        {
            return $"{unharmed[0].Name} ({unharmed[0].Wcid}) cannot be attacked but attacks her (its TargetingTactic)";
        }

        var kinds = fighting.GroupBy(w => w).ToArray();
        if (kinds.Length == 0)
        {
            return null;
        }

        // A pack the one-kind numbers do not cover (more than one kind, or more of one kind than they reach) is the simulator's own fight when its verdict was read.
        var key = PackKey(fighting);
        if (her.SimulatedFights is { } sim)
        {
            var single = kinds.Length == 1 && fighting.Count <= sim.Kills[fighting[0]].Death.Count;
            if (single || sim.PackDeaths.ContainsKey(key))
            {
                if (Judge(fighting, sim) is { } rejection)
                {
                    return rejection;
                }
            }
            else
            {
                asked?.Add(key);
            }
        }

        if (idleSeconds > 0 && her.PackDeathAfterIdle is { } session && session(key, idleSeconds) is { } rested)
        {
            return rested <= her.DeathBar ? null : string.Create(CultureInfo.InvariantCulture, $"the fight against {key} after {idleSeconds:0} s idle kills her {rested:P1} of the time");
        }

        var oversize = kinds.FirstOrDefault(k => k.Count() > her.Kills[k.Key].Death.Count);
        if ((kinds.Length > 1 || oversize is not null) && her.PackDeaths.TryGetValue(key, out var judged))
        {
            return judged <= her.DeathBar ? null : string.Create(CultureInfo.InvariantCulture, $"the simulator's fight against {key} kills her {judged:P1} of the time");
        }

        if (oversize is not null)
        {
            asked?.Add(key); // judged by the simulator on the next pass (fight-sim packs); not safe till then
            return string.Create(CultureInfo.InvariantCulture, $"{oversize.Count()} {her.Kills[oversize.Key].Name} at once: more than her one-kind numbers reach, not yet fought as a pack");
        }

        var share = 0.0;
        foreach (var kind in kinds)
        {
            var kill = her.Kills[kind.Key];
            var most = MostAtOnce(kill, her.DeathBar);
            if (most == 0)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{kind.Count()} {kill.Name} at once are more than she survives");
            }

            share += kind.Count() / (double)most;
        }

        if (kinds.Length > 1)
        {
            asked?.Add(key);
        }

        return share <= 1.0 + 1e-9 ? null : string.Create(CultureInfo.InvariantCulture, $"the pack is {share:0.##} times what she survives");
    }

    /// <summary>One map's ranking: its slots, generators, the rooms' sight and her numbers.</summary>
    private sealed partial class Context(DungeonMap map, SpotHer her, ICollection<string>? asked)
    {
        private readonly Dictionary<int, MapSlot> _slots = map.Slots.DistinctBy(s => s.Id).ToDictionary(s => s.Id);
        private readonly Dictionary<uint, MapGenerator> _generators = map.Generators.DistinctBy(g => g.Guid).ToDictionary(g => g.Guid);
        private readonly Dictionary<uint, HashSet<uint>> _visible = map.Rooms.DistinctBy(r => r.Cell).ToDictionary(r => r.Cell, r => r.Visible.ToHashSet());
        private readonly Dictionary<uint, double> _weights = map.Slots.Where(s => s.Random).GroupBy(s => s.Generator).ToDictionary(g => g.Key, g => g.Sum(s => s.Probability!.Value));
        private readonly Dictionary<(uint Room, string Wakes), bool> _safe = [];
        private readonly Dictionary<int, Stand> _stands = [];
        private Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)>? _walk;
        private string? _arrivalWhy;
        private HashSet<int> _absent = [];

        /// <summary>The ways a door shuts to her (<see cref="ShutDoors"/>): her walk does not take them.</summary>
        public IReadOnlySet<MapWay> Shut { get; init; } = new HashSet<MapWay>();

        /// <summary>The slots behind a door she cannot open (<see cref="ShutDoors"/>): judged as not standing, so no shot and no pack counts them.</summary>
        public IReadOnlySet<int> Behind
        {
            get => _absent;
            init => _absent = [.. value];
        }

        /// <summary>Judges the map with the slots of <paramref name="generators"/> not standing (a route's goal after an event stopped them, <see cref="RouteEvents"/>); null or empty for every slot. Forgets what was judged before.</summary>
        private void SetAbsent(IReadOnlySet<uint>? generators)
        {
            var absent = generators is { Count: > 0 } ? map.Slots.Where(s => generators.Contains(s.Generator)).Select(s => s.Id).ToHashSet() : [];
            if (absent.SetEquals(_absent))
            {
                return;
            }

            (_absent, _walk, _arrivalWhy) = (absent, null, null);
            _safe.Clear();
            _stands.Clear();
            _standsAfter.Clear();
            _comes.Clear();
            _pulls.Clear();
            _standing = null;
        }

        /// <summary>
        /// Her walk in: the map's walk (<see cref="SpotFacts.Distances"/>) from the arrival over the ways and portals she can take (<see cref="Opens"/>); empty when the arrival's own pack is one she does not survive. Worked out once.
        /// A way of a map read before the wakes (<see cref="MapWay.Wakes"/> null) meets no pack.
        /// </summary>
        private Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> Walk()
        {
            if (_walk is not null)
            {
                return _walk;
            }

            if (map.ArrivalWakes is { Count: > 0 } here && PackOf(here, map.Header.Arrival, map.Header.ArrivalPoint, map.ArrivalReaches) is { Count: > 0 } met && Judge(met.Select(s => _slots[s].Wcid), her, asked) is { } why)
            {
                _arrivalWhy = why;
                return _walk = [];
            }

            return _walk = SpotFacts.Distances(map, [(map.Header.Arrival, map.Header.ArrivalPoint)], reverse: false, Opens, p => Safe(p.Wakes, p.Destination, p.DestinationPoint, p.Reaches));
        }

        /// <summary>
        /// The route check's body (<see cref="MapWayLegs.Prove"/>): her proof of a way that is no walk, or null for none. Set, a leg her body refuses is no way of hers, and a fall must leave her
        /// <see cref="FallHealthShare"/> of her health.
        /// </summary>
        public Func<MapWay, LegProof?>? Legs { get; set; }

        /// <summary>Whether her walk takes <paramref name="way"/>: a jump her flight clears, a drop whose falling damage does not kill her (<see cref="FallDamage"/>), an entry whose pack she survives; with <see cref="Legs"/>, a leg her body walks.</summary>
        private bool Opens(MapWay way)
        {
            if (Shut.Contains(way))
            {
                return false;
            }

            if (Legs is { } legs && MapWayLegs.IsLeg(way) && legs(way) is { } proof && (!proof.Walked || !FallLeaves(proof)))
            {
                return false;
            }

            if (Legs is not null && MapWayLegs.IsLeg(way) && map.Rooms.Count > 0 && !RoomCells.Contains(way.From))
            {
                return false; // a leg out of a cell with no floor (a shaft's air the room graph joins by a doorway) starts where no walk stands her: TODO(maps-floorless-walks)
            }

            if (Legs is null && way.Kind is MapWayLegs.RunningJumpKind or MapWayLegs.StandingJumpKind)
            {
                return false; // found by the search's own body (DatSpotWorld.ReachBodyRunSkill): a way of hers only when her body walks it
            }

            if (way.NeedMetres is { } need and > 0f && (her.JumpFlightMetres is not { } flight || flight < need))
            {
                return false;
            }

            if (way.DropMetres is { } fall && FallDamage(fall) is var hurt and > 0 && (her.MaxHealth is not { } health || hurt >= health))
            {
                return false;
            }

            return Safe(way.Wakes, way.To, way.Push, way.Reaches);
        }

        /// <summary>Why <see cref="Opens"/> refuses <paramref name="way"/>, rule by rule in its order, or null when it takes it: the route check names the limit with it.</summary>
        private string? Refusal(MapWay way)
        {
            if (Shut.Contains(way))
            {
                return "a door she cannot open shuts it";
            }

            if (Legs is { } legs && MapWayLegs.IsLeg(way) && legs(way) is { } proof && (!proof.Walked || !FallLeaves(proof)))
            {
                return proof.Walked ? $"her body walks it, but the fall leaves her under {FallHealthShare:P0} of her health" : $"her body refuses it: {proof.Why}";
            }

            if (Legs is not null && MapWayLegs.IsLeg(way) && map.Rooms.Count > 0 && !RoomCells.Contains(way.From))
            {
                return string.Create(CultureInfo.InvariantCulture, $"it starts in 0x{way.From:X8}, a cell with no floor of its own, where no walk stands her (TODO(maps-floorless-walks))");
            }

            if (Legs is null && way.Kind is MapWayLegs.RunningJumpKind or MapWayLegs.StandingJumpKind)
            {
                return "a jump of the search's body, and her body's walk of it is not known (no dats)";
            }

            if (way.NeedMetres is { } need and > 0f && (her.JumpFlightMetres is not { } flight || flight < need))
            {
                return string.Create(CultureInfo.InvariantCulture, $"it needs a flight of {need:0.##} m, which hers ({her.JumpFlightMetres:0.##} m) does not clear");
            }

            if (way.DropMetres is { } fall && FallDamage(fall) is var hurt and > 0 && (her.MaxHealth is not { } health || hurt >= health))
            {
                return string.Create(CultureInfo.InvariantCulture, $"a drop of {fall:0.#} m: ACE's falling damage {hurt:0} kills her");
            }

            return Safe(way.Wakes, way.To, way.Push, way.Reaches) ? null : $"the pack coming into 0x{way.To:X8}: {Judge(PackOf(way.Wakes!, way.To, way.Push, way.Reaches).Select(s => _slots[s].Wcid), her, asked)}";
        }

        private bool FallLeaves(LegProof proof) => FallLeavesHer(proof, her.MaxHealth);

        /// <summary>True when the walk in is judged by the caller (the route check's own walk, with its doors, levers and plates): a spot is then judged on where she stands and the shots in line only.</summary>
        public bool WalkInJudged { get; init; }

        /// <summary>The map's rooms (cells with a floor).</summary>
        private HashSet<uint> RoomCells => _roomCells ??= [.. map.Rooms.Select(r => r.Cell)];

        private HashSet<uint>? _roomCells;

        /// <summary>
        /// Whether she survives the pack that notices her entering <paramref name="room"/> (<paramref name="wakes"/> and the friends they alert, of them the ones that reach her there: <paramref name="reaches"/>, <see cref="Judge"/>); true for
        /// none. A fresh pack: no generator's tick spaces it.
        /// </summary>

        private bool Safe(IReadOnlyList<int>? wakes, uint room, Vector3 at, IReadOnlyList<int>? reaches)
        {
            if (wakes is not { Count: > 0 })
            {
                return true;
            }

            var key = (room, string.Create(CultureInfo.InvariantCulture, $"{at.X},{at.Y},{at.Z}|") + string.Join(",", wakes) + "|" + (reaches is null ? "*" : string.Join(",", reaches)));
            if (!_safe.TryGetValue(key, out var safe))
            {
                var pack = PackOf(wakes, room, at, reaches);
                _safe[key] = safe = pack.Count == 0 || Judge(pack.Select(s => _slots[s].Wcid), her, asked) is null;
            }

            return safe;
        }

        /// <summary>The walk of <see cref="SpotRanking.Crossing"/>.</summary>
        public MapCrossing Cross(uint fromCell, Vector3 fromPoint, uint toCell, Vector3 toPoint)
        {
            // A landing within a metre of a point the map read the pack at: the arrival, or an inner portal's destination.
            const float Landed = 1f;
            string? unread = null;
            IReadOnlyList<int>? wakes = null, reaches = null;
            if (fromCell == map.Header.Arrival && Vector3.Distance(fromPoint, map.Header.ArrivalPoint) <= Landed)
            {
                (wakes, reaches) = (map.ArrivalWakes, map.ArrivalReaches);
                unread = map.ArrivalWakes is null ? "the map read no pack at its arrival" : null;
            }
            else if (map.Inner.FirstOrDefault(p => p.Destination == fromCell && Vector3.Distance(p.DestinationPoint, fromPoint) <= Landed && p.Wakes is not null) is { } inner)
            {
                (wakes, reaches) = (inner.Wakes, inner.Reaches);
            }
            else
            {
                unread = $"the map read no pack where she lands (0x{fromCell:X8} is not its arrival)";
            }

            if (wakes is { Count: > 0 } && PackOf(wakes, fromCell, fromPoint, reaches) is { Count: > 0 } met && Judge(met.Select(s => _slots[s].Wcid), her) is { } landWhy)
            {
                return new MapCrossing(-1f, $"where she lands in 0x{fromCell:X8}: {landWhy}", unread);
            }

            var start = new[] { (fromCell, fromPoint) };
            var safe = SpotFacts.Distances(map, start, reverse: false, Opens, p => Safe(p.Wakes, p.Destination, p.DestinationPoint, p.Reaches));
            if (safe.ContainsKey(toCell))
            {
                return new MapCrossing(SpotFacts.Walked(safe, toCell, toPoint), null, unread);
            }

            var any = SpotFacts.Distances(map, start, reverse: false);
            if (!any.ContainsKey(toCell))
            {
                return new MapCrossing(-1f, null, $"the map's ways do not join 0x{fromCell:X8} to 0x{toCell:X8}, so the walk between them is not judged");
            }

            // The shortest walk with every way open: the first way on it she does not take says why, and no way round is safe either.
            var rooms = new List<uint>();
            for (uint? at = toCell; at is { } here && rooms.Count <= any.Count; at = any[here].From)
            {
                rooms.Add(here);
            }

            rooms.Reverse();
            for (var i = 1; i < rooms.Count; i++)
            {
                if (map.Ways.Where(w => w.From == rooms[i - 1] && w.To == rooms[i]).ToArray() is { Length: > 0 } ways && !ways.Any(Opens))
                {
                    var way = ways[0];
                    var why = way.NeedMetres is { } need and > 0f && (her.JumpFlightMetres is not { } flight || flight < need) ? string.Create(CultureInfo.InvariantCulture, $"a jump needing {need:0.##} m")
                        : way.DropMetres is { } fall && FallDamage(fall) > 0 && (her.MaxHealth is not { } health || FallDamage(fall) >= health) ? string.Create(CultureInfo.InvariantCulture, $"a drop of {fall:0.#} m")
                        : way.Wakes is { Count: > 0 } ? Judge(PackOf(way.Wakes, way.To, way.Push, way.Reaches).Select(s => _slots[s].Wcid), her) ?? "a pack she is not judged to survive" : "a way she does not take";
                    return new MapCrossing(-1f, $"the shortest walk meets {why} entering 0x{rooms[i]:X8}, and every way round meets one too", unread);
                }
            }

            return new MapCrossing(-1f, "every walk to the portal's room meets a pack she is not judged to survive, a jump her flight does not clear or a drop that kills her", unread);
        }

        /// <summary>The rooms of her walk to <paramref name="cell"/>, the arrival's first.</summary>
        private IReadOnlyList<uint> RouteTo(uint cell)
        {
            var walk = Walk();
            var route = new List<uint>();
            for (uint? at = cell; at is { } here && walk.ContainsKey(here) && route.Count <= walk.Count; at = walk[here].From)
            {
                route.Add(here);
            }

            route.Reverse();
            return route;
        }

        /// <summary>Why her walk does not reach <paramref name="c"/>, from what stops the shortest walk in (the candidate's own facts, <see cref="MapCandidate.ApproachPacks"/>); <paramref name="survives"/> false for a pack or a fall.</summary>
        private string Unreached(MapCandidate c, out bool survives)
        {
            survives = false;
            if (_arrivalWhy is { } at)
            {
                return $"unsafe at the arrival: {at}";
            }

            if (c.JumpNeedMetres is { } need && (her.JumpFlightMetres is not { } flight || flight < need))
            {
                survives = true;
                return string.Create(CultureInfo.InvariantCulture, $"behind a jump needing {need:0.##} m, which her flight ({(her.JumpFlightMetres is { } f ? $"{f:0.##} m" : "not known")}) does not clear");
            }

            if (c.DropMetres is { } fall && FallDamage(fall) is var hurt and > 0 && (her.MaxHealth is not { } health || hurt >= health))
            {
                return string.Create(CultureInfo.InvariantCulture, $"the walk in drops {fall:0.#} m: ACE's falling damage {hurt:0} {(her.MaxHealth is { } h ? $"kills her ({h:0} health)" : "and her health is not known")}");
            }

            foreach (var met in c.ApproachPacks ?? [])
            {
                if (met.Count > 0 && Judge(PackOf(met, c.Cell, c.Point).Select(s => _slots[s].Wcid), her, asked) is { } why)
                {
                    return $"unsafe on the walk in, every way round too: the shortest meets {why}";
                }
            }

            return "no walk in she survives: every way into its rooms meets a pack she does not, a jump her flight does not clear or a drop that kills her";
        }

        /// <summary>Whether two cells see each other by the rooms' lists, either way; true when neither is a room the map holds (counted: the safe side).</summary>
        private bool Sees(uint a, uint b)
        {
            if (a == b)
            {
                return true;
            }

            var known = false;
            if (_visible.TryGetValue(a, out var fromA))
            {
                known = true;
                if (fromA.Contains(b))
                {
                    return true;
                }
            }

            if (_visible.TryGetValue(b, out var fromB))
            {
                known = true;
                if (fromB.Contains(a))
                {
                    return true;
                }
            }

            return !known;
        }

        public IReadOnlyCollection<int> Standing(MapCandidate c) => PackOf(c.Wakes, c.Cell, c.Point, c.Reaches);

        private readonly Dictionary<int, HashSet<int>> _comes = [];

        /// <summary>
        /// The slots whose creatures come to him where he stands at <paramref name="c"/>: those that notice him there and the friends they alert, of them the ones with a walk to his room. Not only those the straight chase brings
        /// (<see cref="MapCandidate.Reaches"/>): a step up on the line stops that sweep, and no creature.
        /// </summary>
        private HashSet<int> Comes(MapCandidate c) => _comes.TryGetValue(c.Id, out var known) ? known : _comes[c.Id] = PackOf(c.Wakes, c.Cell, c.Point, c.Reaches, PackReachRule.Rooms);

        /// <summary>
        /// The woken slots and the friends they alert that can see her room, of them the ones that reach her at <paramref name="at"/>: by the map's straight chase or ranged line (<paramref name="reaches"/>:
        /// <see cref="MapCandidate.Reaches"/>, <see cref="MapWay.Reaches"/>; null, a map read before the chase: every one), or by a walk to her room (<see cref="Chases"/>).
        /// </summary>
        private HashSet<int> PackOf(IEnumerable<int> woken, uint room, Vector3 at, IReadOnlyList<int>? reaches = null) => PackOf(woken, room, at, reaches, her.ReachRule);

        private HashSet<int> PackOf(IEnumerable<int> woken, uint room, Vector3 at, IReadOnlyList<int>? reaches, PackReachRule rule)
        {
            var pack = new HashSet<int>(woken);
            pack.ExceptWith(_absent);
            foreach (var w in pack.ToArray())
            {
                foreach (var friend in _slots[w].Alerts ?? [])
                {
                    if (!_absent.Contains(friend) && Sees(_slots[friend].Cell, room))
                    {
                        pack.Add(friend);
                    }
                }
            }

            if (reaches is not null)
            {
                pack.RemoveWhere(s => !reaches.Contains(s) && (rule == PackReachRule.Line || !Chases(_slots[s], room, at)));
            }

            return pack;
        }

        /// <summary>The way kinds no creature takes: ACE's monsters do not jump.</summary>
        private static readonly HashSet<string> JumpKinds = new(["jump", "plate-jump", "leap", "running-jump", "standing-jump"], StringComparer.Ordinal);

        private readonly Dictionary<uint, HashSet<uint>> _chaseFrom = [];
        private ILookup<uint, uint>? _creatureWaysInto;

        /// <summary>
        /// Whether a woken creature of <paramref name="slot"/> walks to her at <paramref name="at"/> in <paramref name="room"/>: its room is one of the map's, a walk over the ways joins it to hers, and it is within ACE's chase range
        /// of her. ACE gives a chase up only at <c>MaxChaseRange</c> (Monster_Navigation.cs Movement) and starts a stalled chase again on its next tick (Monster_Tick.cs:130-131 StartTurn after a FailProgressCount cancel), so a
        /// straight line that meets a wall does not keep it home.
        /// </summary>
        private bool Chases(MapSlot slot, uint room, Vector3 at)
        {
            var from = slot.StandsIn ?? slot.Cell;
            return RoomCells.Contains(from) && ChaseFrom(room).Contains(from) && Vector3.Distance(slot.Point, at) < PackReach.ChaseRangeMetres;
        }

        /// <summary>The rooms from which a creature walks into <paramref name="room"/> over the map's ways: no jump, a drop only downward, no way a door shuts (<see cref="Shut"/>); the room among them.</summary>
        private HashSet<uint> ChaseFrom(uint room)
        {
            if (_chaseFrom.TryGetValue(room, out var known))
            {
                return known;
            }

            _creatureWaysInto ??= map.Ways.Where(w => !JumpKinds.Contains(w.Kind) && w.NeedMetres is not > 0f && !Shut.Contains(w)).ToLookup(w => w.To, w => w.From);
            var seen = new HashSet<uint> { room };
            var queue = new Queue<uint>([room]);
            while (queue.TryDequeue(out var here))
            {
                foreach (var from in _creatureWaysInto[here])
                {
                    if (seen.Add(from))
                    {
                        queue.Enqueue(from);
                    }
                }
            }

            return _chaseFrom[room] = seen;
        }

        /// <summary>
        /// The packs of <paramref name="pack"/> that can be on her at once while she holds the spot (the owner, 2026-11-21: the packs as they really reach her; the rule is <see cref="PackTick.Bursts"/>'s): a slot she kills comes back on its
        /// generator's first tick past its delay (<see cref="Returns"/>), so the ones she kills within one tick come back together, and no more than that. She kills one at a time; the most she kills within <paramref name="tick"/> seconds
        /// is the count of the pack's quickest kills that fit in it (her seconds a kill, <see cref="SpotKill.SecondsPerKill"/>), and the one that spills past the tick comes with them. A larger pack is every mix of that many by kind, the
        /// slot she shoots always one of them; she must survive each. Live, 2026-11-20 and 21 (cache/m7/maps/live-vs-sim.md): one generator of tick 60 s and her 13 to 14 s a kill give 5, the most that ever attacked her at once in the
        /// Quarters, the Armory and the Barracks.
        /// </summary>
        private IReadOnlyList<IReadOnlyCollection<int>> Bursts(HashSet<int> pack, int target, double tick, out BurstMixes how)
        {
            // The tick rule's one owner (PackTick, D139): the live fight's read counts with PackTick.Most too.
            double Seconds(int s) => her.Kills.TryGetValue(_slots[s].Wcid, out var k) && k.SecondsPerKill is { } spk && spk > 0 ? spk : double.PositiveInfinity;
            IReadOnlyList<double> Figures(uint wcid) => her.Kills.TryGetValue(wcid, out var k) ? k.Death : [];
            return PackTick.Bursts(pack, target, tick, Seconds, s => _slots[s].Wcid, Figures, (a, b) => a.CompareTo(b), out how);
        }

        /// <summary>
        /// What she meets standing at a candidate: why it scores nothing (<see cref="Stand.Why"/>), or the slots she kills from it, each with how often it comes back and her time a kill, before the generators' caps
        /// (<see cref="Cap"/>) and before her hour is filled. Judged once a candidate.
        /// </summary>
        private Stand StandAt(MapCandidate c)
        {
            if (_stands.TryGetValue(c.Id, out var known))
            {
                return known;
            }

            // Judge at the pull's lines, then again after any idle, even while collecting packs.
            var atLines = StandWith(c, 0);
            var idle = her.PackDeathAfterIdle is null ? 0 : IdleSecondsAKill(c);
            return _stands[c.Id] = idle >= 1 ? StandWith(c, idle) with { IdleSeconds = idle, AtLines = atLines } : atLines;
        }

        /// <summary>
        /// A place judged again for a round that leaves her <paramref name="idle"/> seconds a kill, fewer than standing there does: whole seconds, the safe side, and under one the pull's lines. Kept
        /// by place and seconds.
        /// </summary>
        private Stand StandAfter(Stand stand, double idle)
        {
            var whole = Math.Floor(Math.Max(0, idle));
            if (whole < 1)
            {
                return stand.AtLines ?? stand;
            }

            if (!_standsAfter.TryGetValue((stand.C.Id, whole), out var judged))
            {
                _standsAfter[(stand.C.Id, whole)] = judged = StandWith(stand.C, whole);
            }

            return judged;
        }

        private readonly Dictionary<(int Candidate, double Idle), Stand> _standsAfter = [];

        /// <summary>
        /// The seconds a kill the place leaves her idle, at the least: her hour less her time on every slot in a clear line she can kill (its casts, its rest and what lies between two kills, as
        /// <see cref="Score(MapCandidate, ICollection{int}?)"/> fills her hour), over the kills of that hour. Every such slot is counted, one whose shot is later refused too: fewer kills leave her more idle,
        /// so this is the safe side. A pull holds one kill at the least, so a pull has had this long.
        /// </summary>
        private double IdleSecondsAKill(MapCandidate c)
        {
            var hits = new List<Hit>();
            foreach (var line in c.Lines.Where(l => l.Clear && !_absent.Contains(l.Slot)))
            {
                if (HitOf(c, line) is { } hit)
                {
                    hits.Add(hit.Hit);
                }
            }

            Cap(hits);
            var (left, kills) = (Hour, 0.0);
            foreach (var hit in hits.OrderByDescending(h => h.Xp / Math.Max(h.Busy, 1e-9)))
            {
                var n = Math.Min(hit.KillsPerHour, left / Math.Max(hit.Busy, 1e-9));
                if (n <= 0)
                {
                    break;
                }

                (left, kills) = (left - (n * hit.Busy), kills + n);
            }

            return kills > 0 ? Math.Max(0, left) / kills : 0;
        }

        /// <summary>The slot of a clear line from <paramref name="c"/> as a kill of her hour (how often it comes back, her time on it, its experience) with its generator's tick, or null when she does not kill it from here.</summary>
        private (Hit Hit, MapSlot Slot, double Tick)? HitOf(MapCandidate c, MapLine line)
        {
            var slot = _slots[line.Slot];
            if (!her.Hunts(slot.Wcid) || !her.Kills.TryGetValue(slot.Wcid, out var kill) || !kill.Attackable || kill.SecondsPerKill is not { } spk || kill.ReachMetres is not { } reach || line.Metres > reach
                || !_generators.TryGetValue(slot.Generator, out var generator) || generator.TickSeconds is not { } tick || tick <= 0 || (slot.DelaySeconds ?? generator.DelaySeconds) is not { } delay)
            {
                return null;
            }

            // A bolt flies to every creature. One who swings walks to it, but not to one that comes to him by itself: it is on its way while he fights the one before it.
            var walked = kill.ApproachPauseSeconds;
            var flight = kill.BoltMetresPerSecond is { } speed and > 0 && (walked is null || !Comes(c).Contains(slot.Id)) ? (line.Metres / speed) + (walked ?? 0) : 0;
            if (kill.RestSeconds(her.Pace.StandSecondsPerKill + flight) is not { } rest)
            {
                return null;
            }

            var seconds = spk + flight;
            return (new Hit(slot, Hour / Returns(tick, seconds + (kill.DeathAnimSeconds ?? 0) + delay), seconds + rest + her.Pace.StandSecondsPerKill, kill.Xp, flight), slot, tick);
        }

        /// <summary><see cref="StandAt"/> with the packs her shots bring judged at a pull after <paramref name="idle"/> seconds of waiting (0: at the pull's lines).</summary>
        private Stand StandWith(MapCandidate c, double idle)
        {
            Stand Nothing(bool survives, string why, IReadOnlyList<int>? unsafeShots = null) => new Stand(c, why, survives, [], unsafeShots ?? [], 0, -1f);

            // Every pack the spot asks about is judged before the spot is (so one pass names every pack the simulator must fight): her walk in's (Walk), where she stands, then each hit's below.
            var walk = Walk();
            var unreachedSurvives = false;
            var walkWhy = walk.ContainsKey(c.Cell) || WalkInJudged ? null : Unreached(c, out unreachedSurvives);
            if (walkWhy is not null && unreachedSurvives && asked is null)
            {
                return Nothing(true, walkWhy);
            }

            var walked = walkWhy is null ? SpotFacts.Walked(walk, c.Cell, c.Point) : -1f;

            var standing = PackOf(c.Wakes, c.Cell, c.Point, c.Reaches);
            var both = string.Create(CultureInfo.InvariantCulture, $"where she stands {PackOf(c.Wakes, c.Cell, c.Point, c.Reaches, PackReachRule.Line).Count} by the line, {PackOf(c.Wakes, c.Cell, c.Point, c.Reaches, PackReachRule.Rooms).Count} by the rooms ({her.ReachRule.ToString().ToLowerInvariant()} judged)");
            var standWhy = Judge(standing.Select(s => _slots[s].Wcid), her, asked) ?? ComerWhy(c);
            if ((walkWhy is not null || standWhy is not null) && asked is null)
            {
                return walkWhy is not null ? Nothing(unreachedSurvives, walkWhy) : Nothing(false, $"unsafe where she stands: {standWhy}; {both}");
            }

            var hits = new List<Hit>();
            var unsafeShots = new List<int>();
            var worst = standing.Count;

            // the health a second of the hardest pack the place brings at once: where she stands, and each mix a shot she takes can bring
            double OnHer(IEnumerable<int> pack) => pack.Sum(s => her.Kills.TryGetValue(_slots[s].Wcid, out var k) && k.Attackable && k is { LossPerKill: { } loss, SecondsPerKill: { } each and > 0 } ? loss / each : 0);
            var hardest = OnHer(standing);
            foreach (var line in c.Lines.Where(l => l.Clear && !_absent.Contains(l.Slot)))
            {
                if (HitOf(c, line) is not { } found)
                {
                    continue;
                }

                var (hit, slot, tick) = found;
                if (PullOf(slot.Id).Why is not null)
                {
                    continue; // his hunt leaves it alone, so it brings nothing (FightOptions.MostTogether)
                }

                var bursts = Bursts(PackOf(c.Wakes.Append(slot.Id), c.Cell, c.Point, c.Reaches is null ? null : [.. c.Reaches, slot.Id]), slot.Id, tick, out var how);
                Interlocked.Increment(ref _bursts[(int)how]);
                if (how == BurstMixes.Cut)
                {
                    unsafeShots.Add(slot.Id);
                    continue; // TODO(maps-burst-mixes): more mixes can come back at once than PackTick.MostMixes, even of those no swap makes harder; not judged, so the slot is not hit (the spots verb prints the count)
                }

                // Every mix that can be on her at once is judged, and in a pass that collects the packs to fight every one is judged, so that pass asks the simulator for every mix it lacks. The slot is hit only when she survives
                // them all.
                string? burstWhy = null;
                foreach (var group in bursts)
                {
                    var why = JudgeAfter(group.Select(s => _slots[s].Wcid), her, asked, idle);
                    burstWhy ??= why;
                    if (burstWhy is not null && asked is null)
                    {
                        break;
                    }
                }

                if (burstWhy is not null)
                {
                    unsafeShots.Add(slot.Id);
                    continue;
                }

                worst = Math.Max(worst, bursts[0].Count);
                hardest = Math.Max(hardest, bursts.Max(OnHer));
                hits.Add(hit);
            }

            if (walkWhy is not null)
            {
                return Nothing(unreachedSurvives, walkWhy, unsafeShots);
            }

            if (standWhy is not null)
            {
                return Nothing(false, $"unsafe where she stands: {standWhy}; {both}", unsafeShots);
            }

            // The fight shoots whatever target is in a clear line, so one shot that brings a pack she is not judged to survive makes the place unsafe to fight from. A kind she does not win against alone is no target: the
            // fight leaves it be (a ground's avoid role).
            var risky = unsafeShots.Select(id => _slots[id]).Where(s => her.Hunts(s.Wcid) && IsTarget(her.Kills[s.Wcid], her.DeathBar)).ToArray();
            if (risky.Length > 0)
            {
                var kinds = string.Join(", ", risky.GroupBy(s => s.Name, StringComparer.Ordinal).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"));
                return Nothing(false, $"unsafe to fight from: a bolt at {risky.Length} of the {c.Lines.Count(l => l.Clear)} creatures in a clear line brings a pack she is not judged to survive ({kinds}), and the fight shoots what is in line", unsafeShots);
            }

            // The session (docs/rating.md, "A session on a ground"): the slots that notice her where she stands come back at her whether she is ready or not, so she gets a kill's mana back with a pack
            // on her. With the hardest pack the place brings at once on her, a second of her rest nets its mana less what healing that pack's damage takes. When her time on the forced kills alone, each
            // with that recovery, is more than the hour holds, they return faster than she kills them from such a pack: it only grows, and the place is not one she survives.
            var forced = hits.Where(h => standing.Contains(h.Slot.Id)).Select(h => new Hit(h.Slot, h.KillsPerHour, h.Busy, h.Xp, h.Flight)).ToList();
            Cap(forced);
            var forcedSeconds = 0.0;
            foreach (var h in forced)
            {
                var kill = her.Kills[h.Slot.Wcid];
                var (atRest, pricePerHealth) = (kill.ManaPerSecond ?? 0, kill.ManaPerHealth ?? 0);
                var cost = kill.Recovery(her.Pace.StandSecondsPerKill + h.Flight)!.Value.Mana;
                var net = atRest - (hardest * pricePerHealth);
                var recovery = cost <= 0 || atRest <= 0 ? 0 : net > 0 ? (cost / net) - (cost / atRest) : double.PositiveInfinity; // beyond the rest at her full rate the hit's time holds
                forcedSeconds += h.KillsPerHour * (h.Busy + recovery);
            }

            if (forcedSeconds > Hour)
            {
                return Nothing(false, string.Create(CultureInfo.InvariantCulture, $"unsafe where she stands: the {forced.Count} that notice her here come back {forced.Sum(h => h.KillsPerHour):0} times an hour; with the hardest pack the place brings on her ({hardest:0.##} health a second) killing them and getting her mana and health back takes {(double.IsFinite(forcedSeconds) ? forcedSeconds.ToString("0", CultureInfo.InvariantCulture) : "more than any")} s of it: the pack grows faster than she kills it"), unsafeShots);
            }

            return new Stand(c, hits.Count == 0 ? "no slot she can kill and survive is in a clear line" : null, true, hits, unsafeShots, worst, walked) { Both = both };
        }

        public MapSpot Score(MapCandidate c, ICollection<int>? unsafeShots = null)
        {
            var stand = StandAt(c);
            foreach (var shot in stand.UnsafeShots)
            {
                unsafeShots?.Add(shot);
            }

            if (stand.Why is { } why)
            {
                return new MapSpot(0, c.Id, c.Cell, c.Point, [], c.Wakes, stand.Survives, 0, why);
            }

            // Her hour: the kills that pay most a second of her time (casting, resting and what lies between two kills) first, the last one in part.
            var hits = stand.Hits.Select(h => new Hit(h.Slot, h.KillsPerHour, h.Busy, h.Xp)).ToList();
            Cap(hits);
            var left = Hour;
            var xpPerHour = 0.0;
            var used = new List<Hit>();
            foreach (var hit in hits.OrderByDescending(h => h.Xp / Math.Max(h.Busy, 1e-9)))
            {
                var kills = Math.Min(hit.KillsPerHour, left / Math.Max(hit.Busy, 1e-9));
                if (kills <= 0)
                {
                    break;
                }

                xpPerHour += kills * hit.Xp;
                left -= kills * hit.Busy;
                used.Add(hit);
            }

            var dropped = hits.Count - used.Count;
            var walked = stand.Walked;
            var kinds = string.Join(", ", used.GroupBy(h => h.Slot.Name, StringComparer.Ordinal).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"));
            var reason = string.Create(CultureInfo.InvariantCulture,
                $"hits {used.Count} slots ({kinds}){(dropped > 0 ? $"; {dropped} more in line pay too little a second" : string.Empty)}; {c.Wakes.Count} notice her here; the largest pack she meets is {stand.Worst}, which she survives (its pack {stand.Both}); {xpPerHour:N0} XP an hour, her time {100 * (Hour - left) / Hour:0}% busy{(stand.IdleSeconds > 0 ? $", her shots' packs judged after {stand.IdleSeconds:0} s idle a kill" : string.Empty)}; {walked:0} m from the arrival{(c.FromArrival >= 0 && walked > c.FromArrival + 1f ? $" ({walked - c.FromArrival:0} m more than the shortest, round packs she does not survive)" : string.Empty)}");
            return new MapSpot(0, c.Id, c.Cell, c.Point, [.. used.Select(h => h.Slot.Id)], c.Wakes, Survives: true, Math.Round(xpPerHour), reason, RouteTo(c.Cell), walked) { IdleSeconds = stand.IdleSeconds };
        }

        /// <summary>
        /// A generator brings back at most its cap standing at once (MaxGeneratedObjects), and a generator of random rows one pick a tick, shared by its rows' Probabilities (SelectAProfile: one weighted pick a tick,
        /// WorldObject_Generators.cs:108-178): each hit's kills are cut to its share.
        /// </summary>
        private void Cap(List<Hit> hits)
        {
            foreach (var group in hits.GroupBy(h => h.Slot.Generator).ToArray())
            {
                var generator = _generators[group.Key];
                if (generator.MaxCreate is { } most and > 0)
                {
                    var cap = most * group.Max(h => h.KillsPerHour);
                    var total = group.Sum(h => h.KillsPerHour);
                    if (total > cap)
                    {
                        foreach (var h in group)
                        {
                            h.KillsPerHour *= cap / total;
                        }
                    }
                }

                if (_weights.TryGetValue(group.Key, out var weight) && weight > 0 && generator.TickSeconds is { } tick and > 0)
                {
                    foreach (var h in group)
                    {
                        h.KillsPerHour = Math.Min(h.KillsPerHour, Hour / tick * h.Slot.Probability!.Value / weight);
                    }
                }
            }
        }
    }

    /// <summary>One candidate as she meets it (<c>Context.StandAt</c>): why it scores nothing, or the slots she kills from it.</summary>
    /// <param name="C">The candidate.</param>
    /// <param name="Why">Why the place scores nothing, or null when it has hits.</param>
    /// <param name="Survives">False when a pack she is not judged to survive is the reason.</param>
    /// <param name="Hits">The slots she kills from it, before the generators' caps and her hour.</param>
    /// <param name="UnsafeShots">The slots in a clear line whose shot brings a pack she is not judged to survive, or more mixes than are judged.</param>
    /// <param name="Worst">The largest pack she meets there.</param>
    /// <param name="Walked">The metres of her walk in, or -1 when none reaches it.</param>
    private sealed record Stand(MapCandidate C, string? Why, bool Survives, IReadOnlyList<Hit> Hits, IReadOnlyList<int> UnsafeShots, int Worst, float Walked)
    {
        /// <summary>The pack where she stands by each reach rule, and which one was judged: the reason prints it.</summary>
        public string Both { get; init; } = string.Empty;

        /// <summary>The seconds a kill the place leaves her idle, which the packs of her shots were judged after (docs/rating.md, "A session on a ground"); 0: every pack judged at the pull's lines.</summary>
        public double IdleSeconds { get; init; }

        /// <summary>The same place with every pack judged at the pull's lines, when <see cref="IdleSeconds"/> is over 0.</summary>
        public Stand? AtLines { get; init; }
    }

    /// <summary>One slot she would kill from a spot: how often it comes back, her time a kill (casting, resting and <see cref="SpotPace.StandSecondsPerKill"/>) and its experience.</summary>
    private sealed class Hit(MapSlot slot, double killsPerHour, double busy, double xp, double flight = 0)
    {
        public double Flight { get; } = flight;

        public MapSlot Slot { get; } = slot;

        public double KillsPerHour { get; set; } = killsPerHour;

        public double Busy { get; } = busy;

        public double Xp { get; } = xp;
    }
}
