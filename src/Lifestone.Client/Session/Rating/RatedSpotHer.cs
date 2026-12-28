using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Rating;

/// <summary>What the spot ranking reads of her beside her fight numbers: who she is, her legs and her cast range's skill.</summary>
/// <param name="Character">Her name.</param>
/// <param name="Level">Her level: it opens or shuts a portal's level limits.</param>
public sealed record RatedBody(string Character, int Level)
{
    /// <summary>Her Run skill, buffs in, or null when not read.</summary>
    public int? RunSkill { get; init; }

    /// <summary>Her Jump skill, buffs in, or null when not read.</summary>
    public int? JumpSkill { get; init; }

    /// <summary>Her War Magic's start level plus its ranks, what ACE's cast range reads (<see cref="FightScenario.CastRange"/>), or null when not read: no kind is then in reach.</summary>
    public uint? WarInitPlusRanks { get; init; }

    /// <summary>The quests whose portals let her through (<see cref="SpotHer.Quests"/>), or null.</summary>
    public IReadOnlySet<string>? Quests { get; init; }

    /// <summary>ACE's Skill.WarMagic, the <c>type</c> of her save's skill row.</summary>
    private const uint WarMagicSkill = MageTemplate.WarMagic;

    /// <summary>Her body from a <c>sheet.json</c> (<c>tools\fight-sim.ps1 sheet --sheet-file</c>): its figures, and her War Magic row of the save it keeps.</summary>
    public static RatedBody FromSheetJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int? Skill(string name)
        {
            foreach (var s in root.GetProperty("skills").EnumerateArray())
            {
                if (s.GetProperty("name").GetString() == name)
                {
                    return s.GetProperty("current").GetInt32();
                }
            }

            return null;
        }

        uint? war = null;
        if (root.TryGetProperty("save", out var save) && save.ValueKind == JsonValueKind.Object && save.GetProperty("tables").TryGetProperty("biota_properties_skill", out var rows))
        {
            foreach (var row in rows.EnumerateArray())
            {
                if (row.GetProperty("type").GetUInt32() == WarMagicSkill)
                {
                    war = (uint)Math.Max(0, row.GetProperty("init_Level").GetInt32() + row.GetProperty("level_From_P_P").GetInt32());
                }
            }
        }

        return new RatedBody(root.GetProperty("character").GetString() ?? "(no name)", root.GetProperty("level").GetInt32())
        {
            RunSkill = Skill("Run"),
            JumpSkill = Skill("Jump"),
            WarInitPlusRanks = war,
            Quests = root.TryGetProperty("portal_quests", out var quests) && quests.ValueKind == JsonValueKind.Array
                ? quests.EnumerateArray().Select(q => q.GetString()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase)
                : null,
        };
    }
}

/// <summary>What the adapter is told from outside the rating: facts no table of a player's install holds yet, and stand-ins a check sets beside the rating's own.</summary>
public sealed record RatedSpotOptions
{
    /// <summary>Her mana back a second at rest in place of the rating's own (<see cref="HerSheet.RestManaPerSecond"/>), or null.</summary>
    public double? RestManaPerSecond { get; init; }

    /// <summary>A kind's death animation in seconds (its motion table's Ready to Dead, <see cref="RatedSpotHer.DeathAnimations"/>), or null when the dats are not at hand.</summary>
    public Func<uint, double?>? DeathAnimSeconds { get; init; }
}

/// <summary>
/// The spot ranking fed by the rating in place of the fight simulator's <c>kills.json</c> and <c>packs.json</c> (docs/rating.md, "The ground rating"): a <see cref="SpotHer"/> whose numbers by kind are <see cref="KindRating"/>'s and
/// <see cref="Incoming"/>'s, whose death chances with one to six of a kind on her are <see cref="GroupRating"/>'s, and whose mixed packs are rated as the ranking asks about them. <see cref="SpotRanking"/> is not changed: it
/// reads the same record.
/// </summary>
public static class RatedSpotHer
{
    /// <summary>Keep ACE's measured fights and charge them for the same recovery and pull policy as a live hunt.</summary>
    public static SpotHer ForSimulation(SpotHer simulation, SpotHer rated)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(rated);
        if (simulation.Character != rated.Character || simulation.Level != rated.Level || simulation.MaxHealth != rated.MaxHealth
            || simulation.RunSkill != rated.RunSkill || simulation.JumpSkill != rated.JumpSkill || simulation.DeathBar != rated.DeathBar)
        {
            throw new ArgumentException("The healed kills and session sheet must describe the same character, level, vitals, movement skills and death limit.", nameof(simulation));
        }

        var kills = new Dictionary<uint, SpotKill>();
        foreach (var (id, fight) in simulation.Kills)
        {
            if (!fight.Attackable)
            {
                kills.Add(id, fight);
            }
            else if (rated.Kills.TryGetValue(id, out var policy) && policy.Attackable)
            {
                // A full-bars success cannot overrule an unsafe pull. The reverse veto
                // also applies to mixed packs and pulls after an idle in SpotRanking.
                kills.Add(id, fight with
                {
                    Death = policy.Death.Zip(fight.Death, Math.Max).ToArray(),
                    HealthPerSecond = policy.HealthPerSecond,
                    ManaPerHealth = policy.ManaPerHealth,
                    ManaPerSecond = policy.ManaPerSecond,
                    PassiveHealth = policy.PassiveHealth,
                    PassiveMana = policy.PassiveMana,
                    LevelHealth = policy.LevelHealth,
                    LevelMana = policy.LevelMana,
                });
            }
        }

        return rated with { Kills = kills, SimulatedFights = simulation, TargetPolicy = rated, Source = simulation.Source + " with " + rated.Source };
    }


    /// <summary>Her retreat line in a ranked fight: none. The simulator's figure the ranking was built on is her death (<c>fight-sim kills</c>: dead, out of mana or stalled), not a retreat.</summary>
    public const double RetreatShare = 0;

    /// <summary>
    /// The one measure of a pack she cannot beat: its death chance with the heals her mana pays (<see cref="GroupRating.DeathTailHealed"/>), rated from the pull lines as the ranking rates it, over
    /// <see cref="GroundPickRule.DeathBar"/> (1 %, the simulator's healed bar: <c>Kills.HealedBar</c> in tools/fight-sim). The walks' walls and the way in's discs read it; the no-heal tail and the won or lost call do not.
    /// </summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="pack">The pack; rated again for the fight in place (<see cref="ForFight"/>).</param>
    /// <param name="times">The creatures' attack times.</param>
    /// <param name="paces">The creatures' paces.</param>
    public static GroupRating Unbeatable(HerSheet her, Span<GroupMember> pack, CreatureAttackTimes times, CreaturePaces paces)
    {
        ForFight(her, pack, times, paces);
        var fight = GroupRating.Of(her, pack, SessionStart.AtPullLines(her, pack, RetreatShare), GroundPickRule.DeathBar);
        if (her.Swing is not { } his || fight.Reason != GroupRating.UnkillableReason)
        {
            return fight;
        }

        // a kind that may hold a shield or a parrying weapon has no figure of a kill, but the most it may hold is known, and so the longest its kill takes
        var armed = her with { Swing = his.Armed() };
        var holding = new GroupMember[pack.Length];
        for (var i = 0; i < pack.Length; i++)
        {
            holding[i] = GroupMember.Of(armed, pack[i].Kind, times, paces, pack[i].Count);
        }

        ForFight(armed, holding, times, paces);
        var longest = GroupRating.Of(armed, holding, SessionStart.AtPullLines(armed, holding, RetreatShare), GroundPickRule.DeathBar);
        return longest.Reason != GroupRating.UnkillableReason ? longest : fight with { DeathTailHealed = WornDown(her, his, pack, times, paces) };
    }

    /// <summary>
    /// The chance that a pack he has no figure of a kill for takes his health in the longest fight he makes of it. A kind that may wear armour has none (<see cref="SwingLine.GearTodo"/>), so how long it lasts is not known; but his
    /// swings last as long as his stamina, and then he has his way home, with nothing evaded. Each is read as the worst armed of its kind, with every debuff on him.
    /// </summary>
    private static double WornDown(HerSheet him, SheetSwing his, ReadOnlySpan<GroupMember> pack, CreatureAttackTimes times, CreaturePaces paces)
    {
        var (on, tired, taken, swing) = (default(Blows), default(Blows), 0.0, 0.0);
        foreach (var m in pack)
        {
            if (m.Count > 0 && (!GroupRating.Shut(in m) || m.Kind.Awareness.TargetingTactic is not (null or 0)))
            {
                on.Add(m.Count, Incoming.Of(him, m.Kind, times, paces));
                tired.Add(m.Count, Incoming.Of(him, m.Kind, times, paces, spent: true));
                taken += m.Count * m.Incoming.StaminaPerSecond;
                swing = Math.Max(swing, his.Book?.On(m.Kind).StaminaPerSecond ?? 0);
            }
        }

        var (start, lost) = (his.AtPull(him, RetreatShare), swing + taken - him.StaminaRegen);
        if (lost <= 0)
        {
            return TailMath.EverReached(on.Rate, on.Variance, on.Third, him.HealthRegen, start.Health); // he swings for ever
        }

        var (seconds, home) = (start.StaminaShare * him.StaminaMax / lost, his.WayHomeSeconds);
        return TailMath.SkewedTail(on.Opening + (on.Rate * seconds) + (tired.Rate * home), (on.Variance * seconds) + (tired.Variance * home), (on.Third * seconds) + (tired.Third * home), start.Health + (him.HealthRegen * (seconds + home)));
    }

    /// <summary>What creatures take of him a second, each the worst armed of its kind.</summary>
    private struct Blows
    {
        public double Rate, Variance, Third, Opening;

        public void Add(int count, in Incoming one)
        {
            var worst = count * Math.Max(1, one.WorstSpawn);
            (Rate, Variance, Third, Opening) = (Rate + (worst * one.PerSecond), Variance + (worst * one.VariancePerSecond), Third + (worst * one.ThirdPerSecond), Opening + (worst * Math.Max(0, one.OpeningLoss)));
        }
    }

    /// <summary>True when <paramref name="fight"/>'s healed death chance is over the bar (<see cref="Unbeatable"/>).</summary>
    public static bool Walls(in GroupRating fight) => fight.DeathTailHealed > GroundPickRule.DeathBar;

    /// <summary>The largest pack of one kind the ranking's one-kind numbers reach (<see cref="SpotKill.Death"/>: one to six).</summary>
    public const int MostOfOneKind = 6;

    /// <summary>
    /// How many of his best spots a round is tried from (<see cref="SpotHer.TourStarts"/>). The round goes on to the nearest stop, so one start may miss the longer round: at 12 the Tusker Cave has 220 kills an hour from the best of 24, and 100
    /// from the best of twelve. Over 120 rounds of his in the catalogue, at 5 to 60, the best of 24 is 0.6 % under the best of every spot in the mean and 6 % at the most.
    /// </summary>
    private const int SwungTourStarts = 24;

    /// <summary>What the ranking reads as the death chance of a fight the rating calls lost without a chance of its own: certain.</summary>
    private const double Lost = 1.0;

    /// <summary>Her numbers against <paramref name="wcids"/> for the spot ranking, at <paramref name="deathBar"/>.</summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="body">Her name, level, legs and range skill.</param>
    /// <param name="wcids">The kinds the maps place.</param>
    /// <param name="times">The dats' attack times.</param>
    /// <param name="paces">The dats' paces.</param>
    /// <param name="tables">The dats' SpellTable, for a bolt's range.</param>
    /// <param name="deathBar">The chance at or under which a pack is one she survives (<see cref="SpotHer.DeathBar"/>).</param>
    /// <param name="options">What the caller knows from outside the rating, or null.</param>
    public static SpotHer Of(HerSheet her, RatedBody body, IEnumerable<uint> wcids, CreatureAttackTimes times, CreaturePaces paces, HerTables tables, double deathBar, RatedSpotOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(wcids);
        ArgumentNullException.ThrowIfNull(tables);
        options ??= new RatedSpotOptions();
        var members = new Dictionary<uint, GroupMember>();
        var kills = new Dictionary<uint, SpotKill>();
        foreach (var wcid in wcids.Distinct())
        {
            if (Bestiary.Find(wcid) is not { } kind)
            {
                continue; // no numbers: a pack with it is not judged safe (SpotRanking.Judge)
            }

            // ACE lets nobody attack it (the bestiary's Attackable): no kill and no fight numbers. It still fights her when ACE wakes it by its TargetingTactic (Creature.AlertMonster, Creature_Combat.cs:1129-1132)
            if (kind.Defence.Attackable == false)
            {
                kills[wcid] = new SpotKill(wcid, kind.Identity.Name, 0, null, null, null, [], Attackable: false) { FightsUnharmed = kind.Awareness.TargetingTactic is not (null or 0) };
                continue;
            }

            var member = ForHunt(her, body, GroupMember.Of(her, kind, times, paces), tables);
            members[wcid] = member;
            kills[wcid] = Kill(her, body, in member, tables, deathBar, options, times, paces);
        }

        float? flight = body is { RunSkill: { } run, JumpSkill: { } jump } ? JumpReach.FlightMetres(new OfflinePlayerWeenie(run, jump)) : null;
        var packs = new RatedPacks(her, members, deathBar, times, paces);
        return new SpotHer(body.Character, body.Level, Source(her, options), deathBar, kills)
        {
            JumpFlightMetres = flight,
            MaxHealth = her.HealthMax,
            RunSkill = body.RunSkill,
            JumpSkill = body.JumpSkill,
            RunMetresPerSecond = her.RunSpeed,
            LivePace = her.Swing is null ? SpotPace.MeasuredLive : SpotPace.MeasuredSwinging,
            TourStarts = her.Swing is null ? 1 : SwungTourStarts,
            Calls = her.Swing is { KeepsToRatedPulls: true } ? Bestiary.Alerting : null,
            Quests = body.Quests,
            PackDeaths = packs,
            PackDeathAfterIdle = packs.AfterIdle,
        };
    }

    /// <summary>What gave the numbers, with every gap named.</summary>
    private static string Source(HerSheet her, RatedSpotOptions options) =>
        $"the rating (KindRating, Incoming, GroupRating) on {her.Name}'s sheet; " + (her.Swing is not null ? "his rests and his heals as he carries and takes them (SheetSwing)" : options.RestManaPerSecond is not null ? "her mana a second at rest given by the caller" : her.Presses.IsDefaultOrEmpty ? HerSheet.ManaDrinksTodo : "her mana a second at rest is her regeneration and her stamina-to-mana presses (RestMana)");

    /// <summary>One kind's numbers as the ranking reads them.</summary>
    public static SpotKill Kill(HerSheet her, RatedBody body, in GroupMember member, HerTables tables, double deathBar, RatedSpotOptions? options = null, CreatureAttackTimes? times = null, CreaturePaces? paces = null)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(tables);
        var kind = member.Kind;
        var death = new double[MostOfOneKind];
        var target = ForHunt(her, body, member, tables);
        Span<GroupMember> pack = [target];
        for (var n = 1; n <= death.Length; n++)
        {
            pack[0] = target with { Count = n };
            ForFight(her, pack, times, paces);
            death[n - 1] = Death(GroupRating.Of(her, pack, SessionStart.AtPullLines(her, pack, RetreatShare), deathBar), deathBar);
        }

        // one on her over its own kill: its debuffs on her, and its own enchantments on itself, stand for the share of those seconds they have landed by (ForFight)
        Span<GroupMember> one = [target with { Count = 1 }];
        ForFight(her, one, times, paces);
        if (her.Swing is { } his)
        {
            return Swung(her, his, in one[0], death, tables, body, options);
        }

        var rating = one[0].Rating;
        var best = rating.Best;
        double? reach = rating.Rated && body.WarInitPlusRanks is { } skill && tables.Spell(best.Bolt.SpellId) is { } info ? FightScenario.CastRange(info, skill) : null;
        double? speed = rating.Rated && WarProjectileRows.TryGet(best.Bolt.SpellId, out var row) ? row.SpeedMetresPerSecond : null;
        // KindRating times a complete cast cycle. ACE's KillTiming.KillSeconds stops at
        // the last release plus flight. Only earlier casts must wait for recoil.
        var seconds = best.SecondsPerKill - CastGesturePlanner.RecoilSeconds;
        // ACE Player_Xp.CheckForLevelup fills the bars. Budget only what she can
        // draw above her pull lines, never a refill during a safety judgment.
        var (levelMana, levelHealth) = (0.0, 0.0);
        if (rating.Rated)
        {
            var share = LevelShare(best.XpPerKill, body.Level, tables);
            if (share > 0)
            {
                var lines = SessionStart.Lines(her, in one[0]);
                levelMana = share * Math.Max(0.0, (double)her.ManaMax - lines.PullMana);
                levelHealth = share * Math.Max(0.0, (double)her.HealthMax - lines.PullHealth);
            }
        }

        var opening = rating.Attack?.Opener is { } spell ? " after " + spell.Name : best.Vulnerable ? " after her vulnerability" : string.Empty;
        return new SpotKill(kind.Wcid, kind.Identity.Name, best.XpPerKill, rating.Rated && seconds > 0 ? seconds : null, reach, speed, death)
        {
            RatedSpell = rating.Rated && seconds > 0 ? best.Bolt.Name + opening : null,
            RatedLandChance = rating.Rated && seconds > 0 ? best.LandChance : null,
            ManaPerKill = rating.Rated ? best.ManaPerKill : null,
            LossPerKill = rating.Rated && seconds > 0 ? one[0].Incoming.PerSecond * seconds : null,
            HealthPerSecond = her.Heal.PerSecond,
            ManaPerHealth = double.IsFinite(her.Heal.ManaPerHealth) ? her.Heal.ManaPerHealth : null,
            ManaPerSecond = options?.RestManaPerSecond ?? her.RestManaPerSecond,
            PassiveMana = her.ManaNetRegen,
            PassiveHealth = her.HealthRegen,
            LevelMana = levelMana,
            LevelHealth = levelHealth,
            DeathAnimSeconds = options?.DeathAnimSeconds?.Invoke(kind.Wcid),
        };
    }

    /// <summary>
    /// One kind's numbers for one who swings. He has to stand at it, so his reach is how far off he looks, and the way to one that does not come to him is walked, at the speed and with the pause measured of his walks
    /// (<see cref="SpotPace.MeasuredSwinging"/>).
    /// What a mage's mana is to her his stamina is to him: his swings, the attacks on him and his kits take it. It comes back at the fight's rate while he fights and walks, and faster while he rests
    /// (<see cref="SheetSwing.RestRates"/>).
    /// </summary>
    private static SpotKill Swung(HerSheet him, SheetSwing his, in GroupMember one, double[] death, HerTables tables, RatedBody body, RatedSpotOptions? options)
    {
        var (kind, best, incoming) = (one.Kind, one.Rating.Best, one.Incoming);
        var kills = one.Rating.Rated;
        var seconds = kills ? best.SecondsPerKill - best.AfterSeconds : 0; // it hits him until the strike that kills it; the swing's end and its bar are his time all the same
        var rest = his.RestRates(him, incoming.PerSecond, incoming.VariancePerSecond, incoming.LargestHit);
        var level = kills ? LevelShare(best.XpPerKill, body.Level, tables) : 0;
        var pull = his.AtPull(him, RetreatShare);
        return new SpotKill(kind.Wcid, kind.Identity.Name, best.XpPerKill, kills ? best.SecondsPerKill : null, kills ? his.SearchMetres : null, kills ? him.RunSpeed * SpotPace.MeasuredSwinging.WalkSpeedShare : null, death)
        {
            ApproachPauseSeconds = SpotPace.MeasuredSwinging.WalkPauseSeconds,
            RatedSpell = kills ? best.Bolt.Name : null,
            RatedLandChance = kills ? best.LandChance : null,
            ManaPerKill = kills ? best.StaminaPerKill + (incoming.StaminaPerSecond * seconds) : null,
            LossPerKill = kills ? incoming.PerSecond * seconds : null,
            HealthPerSecond = rest.HealthPerSecond,
            ManaPerHealth = rest.StaminaPerHealth,
            ManaPerSecond = options?.RestManaPerSecond ?? rest.StaminaPerSecond,
            PassiveMana = him.StaminaRegen,
            PassiveHealth = him.HealthRegen,
            LevelMana = level * him.StaminaMax * (1 - pull.StaminaShare),
            LevelHealth = level * Math.Max(0, him.HealthMax - pull.Health),
            DeathAnimSeconds = options?.DeathAnimSeconds?.Invoke(kind.Wcid),
        };
    }

    /// <summary>The share of a level that <paramref name="experience"/> is; 0 at the last level or with no table.</summary>
    private static double LevelShare(double experience, int level, HerTables tables) =>
        tables.Experience is { } xp && level > 0 && level < xp.LevelCap && xp.XpForLevel(level + 1) - xp.XpForLevel(level) is var cost && cost > 0 ? Math.Clamp(experience / cost, 0, 1) : 0;

    /// <summary>The death chance the ranking reads of a rated fight: the chance her loss reaches the line with the heals her mana pays, and certain for a fight the rating calls lost within the bar's reach.</summary>
    public static double Death(in GroupRating fight, double deathBar) => fight.Won ? fight.DeathTailHealed : fight.DeathTailHealed > deathBar ? fight.DeathTailHealed : Lost;

    private static GroupMember ForHunt(HerSheet her, RatedBody body, GroupMember member, HerTables tables)
    {
        if (member.Rating.Attack.HasValue || her.Bolts.IsDefaultOrEmpty || !her.Bolts.Any(b => tables.Spell(b.SpellId) is not null))
        {
            return member;
        }

        var attack = AttackFor(her, body, member.Kind, tables);
        return member with { Rating = KindRating.Hunt(her, member.Kind, member.Magic, attack) };
    }

    internal static KindRating.HuntLine AttackFor(HerSheet her, RatedBody body, CreatureCapabilities kind, HerTables tables)
    {
        var wcid = kind.Wcid;
        var cap = Math.Min(FightScenario.Levels, SpellPlan.LevelAt(her.WarMagic, tables.FightCastChance));
        var numbers = KindNumbers.For(wcid, kind);
        if (cap < 1 || numbers.MaxHealth is not { } health || numbers.MagicDefence is not { } defence)
        {
            return default;
        }

        var book = her.Bolts.Select(b => b.SpellId).ToHashSet();
        var caster = CasterWar.OfWhole(0, null, element =>
        {
            var i = RatingElements.IndexOf(element);
            return her.Elemental[i] * her.Cleave[i] * her.DamageRating;
        }, her.DamageRating > 1, "rated caster", element => her.Cleave[RatingElements.IndexOf(element)]);
        var lines = CastElement.LinesOn(wcid, tables.Spell, book.Contains, her.WarMagic, tables.FightCastChance, cap, caster: caster);
        if (lines.Count == 0)
        {
            return default;
        }

        var war = body.WarInitPlusRanks ?? 0;
        var levels = her.HuntLevels.IsDefault ? her.Vulnerabilities : her.HuntLevels;
        var snapshot = new FightSnapshot
        {
            WarSkill = her.WarMagic, LifeSkill = her.LifeMagic, ManaConversion = her.PickerConversion ?? her.ManaConversion,
            Health = her.HealthMax, HealthMax = her.HealthMax, Mana = her.ManaMax, ManaMax = her.ManaMax,
            Stamina = her.StaminaMax, StaminaMax = her.StaminaMax, TargetGuid = 1, TargetName = kind.Identity.Name,
            TargetMaxHealth = health, TargetHealthFraction = 1, TargetMagicDefense = defence, LineClear = true,
        };
        var attack = new ForecastAttack(tables.Spell, id => levels.Any(v => v.SpellId == id), tables.Debuffs, tables.FightCastChance, cap);
        var picker = new FightPicker(NullLogSink.Instance, "forecast") { Rows = tables.Debuffs };
        var plan = FightScenario.PlanElement(lines, wcid, caster, war, snapshot, attack, picker,
            castCycle: id => her.CastCycles.GetValueOrDefault(id, double.NaN));
        var pick = plan?.Bolt ?? lines[0];
        if (tables.Spell(pick.SpellId) is not { } info || !WarSpellData.TryGet(pick.SpellId, out var boltRow))
        {
            return default;
        }

        var bolt = FightScenario.WarOptionOf(info, pick.LineName, boltRow, war);
        var options = new List<WarOption> { bolt };
        if (pick.Element == "fire")
        {
            foreach (var (_, row) in WarBoltPick.FireOptions(cap, tables.Spell, book.Contains, her.WarMagic, tables.FightCastChance))
            {
                if (row.Kind != WarKind.Arc && row.Projectiles == 1 && tables.Spell(row.Id) is { } shape)
                {
                    options.Add(FightScenario.WarOptionOf(shape, shape.Name, row, war));
                }
            }
        }

        var opener = levels.FirstOrDefault(v => v.Element == RatingElements.IndexOf(pick.Element));
        attack = attack with
        {
            BoltCycle = her.CastCycles.GetValueOrDefault(info.Id, double.NaN),
            OpenerCycle = her.CastCycles.GetValueOrDefault(opener.SpellId, double.NaN),
        };
        FightScenario.PriceForecast(ref snapshot, in attack, wcid, bolt, pick.Element, caster, her.DamageRating, options, creatureTrained: false, picker);
        var move = picker.Decide(in snapshot, 0);
        var id = move.Kind == FightMoveKind.War ? options.First(o => o.Name == move.Spell).Row.Id : info.Id;
        var selected = her.Bolts.First(b => b.SpellId == id);
        var level = move.Kind == FightMoveKind.Debuff ? FightScenario.ScoredVulnerability(in snapshot, in move) : null;
        return new KindRating.HuntLine(selected, level is { } at ? levels.First(v => v.Element == selected.Element && v.Level == at) : null);
    }

    /// <summary>The kinds' death animations from the dats: ACE's length of the link from Ready to Dead in the NonCombat stance of the kind's motion table (Creature_Death.cs:94-136 @95ef426d), cached by table.</summary>
    public static Func<uint, double?> DeathAnimations(DatAnimationSource animations)
    {
        ArgumentNullException.ThrowIfNull(animations);
        var byTable = new ConcurrentDictionary<uint, double?>();
        return wcid => Bestiary.Find(wcid) is { } kind && (kind.Timing?.MotionTable ?? kind.Movement.MotionTable) is { } table and not 0
            ? byTable.GetOrAdd(table, id => animations.GetMotionTable(id) is { } data ? CastGesturePlanner.AceAnimationLength(data, animations, MotionCommands.NonCombat, MotionCommands.Dead, MotionCommands.Ready) : null)
            : null;
    }

    /// <summary>
    /// The death chance of every pack, rated when the ranking asks: <see cref="SpotRanking.Judge"/> looks a mixed pack up by its key (<see cref="SpotRanking.PackKey"/>), and this dictionary answers every key whose kinds are
    /// rated. It keeps what it has rated, and many threads may ask at once.
    /// </summary>
    private sealed class RatedPacks(HerSheet her, Dictionary<uint, GroupMember> members, double deathBar, CreatureAttackTimes times, CreaturePaces paces) : IReadOnlyDictionary<string, double>
    {
        private readonly ConcurrentDictionary<string, double?> _rated = new(StringComparer.Ordinal);

        /// <summary>The idle seconds past which her bars gain nothing: each bar that regenerates filled from empty.</summary>
        private readonly double _fills = Math.Ceiling(Math.Max(Fill(her.HealthMax, her.HealthRegen), Math.Max(Fill(her.ManaMax, her.ManaNetRegen), Fill(her.StaminaMax, her.StaminaRegen))));

        private static double Fill(double bar, double perSecond) => perSecond > 0 ? bar / perSecond : 0;

        public IEnumerable<string> Keys => _rated.Where(p => p.Value is not null).Select(p => p.Key);

        public IEnumerable<double> Values => _rated.Values.OfType<double>();

        public int Count => _rated.Count(p => p.Value is not null);

        public double this[string key] => TryGetValue(key, out var death) ? death : throw new KeyNotFoundException(key);

        public bool ContainsKey(string key) => TryGetValue(key, out _);

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out double value)
        {
            var rated = _rated.GetOrAdd(key, k => Rate(k, 0));
            value = rated ?? 0;
            return rated is not null;
        }

        /// <summary>
        /// The death chance of the pack of <paramref name="key"/> at a pull the ground left her <paramref name="idleSeconds"/> to wait for (<see cref="SessionStart.AfterIdle"/>), or null when the
        /// key does not parse or names a kind with no rating. The seconds are cut to whole ones, the safe side, and to those that fill her bars, so one pack is rated a bounded number of times.
        /// </summary>
        public double? AfterIdle(string key, double idleSeconds)
        {
            var whole = Math.Min(_fills, Math.Floor(Math.Max(0, idleSeconds)));
            return whole <= 0 ? _rated.GetOrAdd(key, k => Rate(k, 0)) : _rated.GetOrAdd(string.Create(CultureInfo.InvariantCulture, $"{key}@{whole:0}"), _ => Rate(key, whole));
        }

        public IEnumerator<KeyValuePair<string, double>> GetEnumerator() => _rated.Where(p => p.Value is not null).Select(p => new KeyValuePair<string, double>(p.Key, p.Value!.Value)).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>The pack of a key ("236x3,22589x2") rated at a pull after <paramref name="idleSeconds"/> of waiting; null when the key does not parse or names a kind with no rating.</summary>
        private double? Rate(string key, double idleSeconds)
        {
            var parts = key.Split(',', StringSplitOptions.RemoveEmptyEntries);
            var pack = new GroupMember[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                var at = parts[i].IndexOf('x', StringComparison.Ordinal);
                var count = 1;
                if (!uint.TryParse(at < 0 ? parts[i] : parts[i][..at], NumberStyles.None, CultureInfo.InvariantCulture, out var wcid)
                    || (at >= 0 && !int.TryParse(parts[i][(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out count))
                    || !members.TryGetValue(wcid, out var member))
                {
                    return null;
                }

                pack[i] = member with { Count = count };
            }

            ForFight(her, pack, times, paces);
            return pack.Length == 0 ? null : Death(GroupRating.Of(her, pack, SessionStart.AfterIdle(her, pack, RetreatShare, idleSeconds), deathBar), deathBar);
        }
    }

    /// <summary>
    /// Rates again, for this fight, each member whose kind lays debuffs on her (<see cref="Incoming.Laid"/>): over the fight's seconds, the kills of every creature of <paramref name="pack"/> one after
    /// another, with as many casting as the pack holds of the kind. A pack with a kind she does not kill, and a call with no <paramref name="times"/>, keep the members as given: each debuff as standing
    /// from the first second, the safe side. A kind that casts an enchantment on itself (<see cref="TargetMagic.Wards"/>) is rated again the same way: its kill over those seconds, which were summed
    /// with its enchantments standing from the first second. His kills are longer, and such a sum would double some of them: his seconds are summed with each creature's enchantments over its own kill alone.
    /// </summary>
    public static void ForFight(HerSheet her, Span<GroupMember> pack, CreatureAttackTimes? times, CreaturePaces? paces)
    {
        if (times is null || paces is null)
        {
            return;
        }

        var (seconds, lays) = (0.0, false);
        foreach (var member in pack)
        {
            seconds += member.Rating.Rated && member.Rating.Best.Kills ? member.Count * member.Rating.Best.SecondsPerKill : double.PositiveInfinity;
            lays |= member.Incoming.Lays || member.Magic.Wards;
        }

        if (!lays || !double.IsFinite(seconds))
        {
            return;
        }

        if (her.Swing is not null)
        {
            seconds = 0;
            foreach (ref var member in pack)
            {
                var magic = member.Magic;
                member = magic.Wards ? member with { Rating = KindRating.With(her, member.Kind, in magic, new FightExposure(0, 1)) } : member;
                seconds += member.Count * member.Rating.Best.SecondsPerKill;
            }
        }

        for (var i = 0; i < pack.Length; i++)
        {
            if (pack[i].Incoming.Lays)
            {
                var (standing, largest) = (Math.Max(pack[i].Incoming.LaidPerSecond, pack[i].Incoming.PerSecond), Math.Max(pack[i].Incoming.LaidLargestHit, pack[i].Incoming.LargestHit));
                pack[i] = pack[i] with { Incoming = Incoming.Of(her, pack[i].Kind, times, paces, new FightExposure(seconds, pack[i].Count)) with { LaidPerSecond = standing, LaidLargestHit = largest } };
            }

            if (pack[i].Magic.Wards)
            {
                var magic = pack[i].Magic;
                var exposure = new FightExposure(seconds, 1);
                var rating = pack[i].Rating.Attack is { } attack
                    ? KindRating.Hunt(her, pack[i].Kind, in magic, attack, exposure)
                    : KindRating.With(her, pack[i].Kind, in magic, exposure);
                pack[i] = pack[i] with { Rating = rating };
            }
        }
    }
}
