using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The fight compares the highest castable bolt in each line with and without its available vulnerabilities. The line is read when a target is begun
/// (<see cref="ElementFor"/>), never per frame; a change takes the new line's level as the bolt in hand (range and mana read again, the war options built again) and is one line in the log. The fight starts on the ground's planned line
/// (its <c>spell_plan</c> family) when the book holds a castable level of it, else on the Flame Bolt (<see cref="StartElement"/>).
/// <para>The fire line's other shapes (the streak, the volley, the blast, the ring: the profile's war options) are fire too: they are offered only while the bolt in hand is the fire line (<see cref="WarBuildOptions"/>).</para>
/// <para>A creature that every line she can cast does nothing to (every castable element resisted whole) is logged once a kind, loud: the bolt still goes (the server's line names the 0), and the ground's check names it before the fight
/// (<see cref="GroundWants.Check"/>).</para>
/// </summary>
public sealed partial class FightScenario
{
    private string _boltElement = "fire";
    private string _boltLineName = ArenaProfile.WarLineName;
    private readonly HashSet<uint> _elementNoted = [];

    /// <summary>The element of the bolt line in hand (a key of <see cref="SpellPlan.BoltLineNames"/>).</summary>
    public string BoltElementName => _boltElement;

    /// <summary>The name of the bolt line in hand.</summary>
    public string BoltLineName => _boltLineName;

    private SpellInfo? SpellOrNull(uint id) => _spells.TryGetValue(id, out var info) ? info : null;

    /// <summary>The fight may cast <paramref name="id"/>: the book holds it (the arena run has no book) and the fight has not dropped it.</summary>
    private bool BoltUsable(Spellbook? book, uint id) => (book is not { IsKnown: true } || book.Knows(id)) && !_droppedSpells.Contains(id);

    /// <summary>The line that hits <paramref name="wcid"/> hardest from her book now, or null (no War Magic read, or no castable level of any line).</summary>
    private BoltPick? BestBoltOn(GameState state, uint wcid)
    {
        // M6 16 E5e3: the one function a creature, which the wear judge's element asks of every creature of the ground (CastElement.OnGround) on the terms stated below (StartElement)
        return CombatTargets.BestBolt(state, wcid, SpellOrNull, _droppedSpells.Contains, _buffOptions.CastChance, LevelCapFor(state.Self.Qualities), _boltElement);
    }

    /// <summary>The mean plain hit of the best line on <paramref name="wcid"/> (0 when every castable line is resisted whole), or null when no line can be cast: the ground's check (<see cref="GroundWants.Check"/>).</summary>
    private double? HardestOn(GameState state, uint wcid) => BestBoltOn(state, wcid)?.Expected;

    /// <summary>
    /// The fight's first line (<see cref="BeginFight"/>): the ground's planned line for her level when it is a bolt line whose book holds a castable level, else the Flame Bolt (the ladder's line). Nothing for a named spell or the arena's
    /// stand-in.
    /// </summary>
    private void StartElement(IGameSessionView session)
    {
        if (_options.ArenaHere || _options.SpellId != 0)
        {
            return;
        }

        var state = session.State;
        CastElement.For(state).StateFight(_ground.Key, _buffOptions.CastChance, LevelCapFor(state.Self.Qualities)); // M6 16 E5e3: the terms the wear judge's element is read on (the caster she holds is the one for the line she casts)
        if (_ground.PlanFor(state.Self.Qualities.Level) is not { } row || BoltElement.ElementOf(row.Family) is not { } element || element == _boltElement)
        {
            return;
        }

        if (!GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var skill, out _))
        {
            return;
        }

        var book = state.Self.Spellbook;
        var ids = WarSpellData.BoltLineIds[element];
        var cap = Math.Min(LevelCapFor(state.Self.Qualities), Levels);
        if (WarBoltPick.TopLevel(ids, cap, id => BoltUsable(book, id) ? SpellOrNull(id) : null, skill, _buffOptions.CastChance) >= 0)
        {
            LoadLine(element);
            _log.Info(LogCategory, $"element: the fight starts on {_boltLineName}, the ground's plan for level {state.Self.Qualities.Level} ({row.Family} {Numerals[Math.Clamp(row.SpellLevel, 1, Levels) - 1]}); each target is checked for a faster bolt and vulnerability combination");
            return;
        }

        _log.Warn(LogCategory, $"element: the ground's plan names {row.Family} for level {state.Self.Qualities.Level} and the book holds no level of it castable at chance {_buffOptions.CastChance}: the fight starts on {_boltLineName}; each target is checked for a faster bolt and vulnerability combination (the learn plan buys the planned line)");
    }

    /// <summary>The bolt line of <paramref name="element"/> into the level slots (I to VII).</summary>
    private void LoadLine(string element)
    {
        var ids = WarSpellData.BoltLineIds[element];
        for (var i = 0; i < Levels; i++)
        {
            _levelIds[i] = ids[i];
        }

        (_boltElement, _boltLineName) = (element, SpellPlan.BoltLineNames[element]);
        _warBuiltFor = (-1, 0, 0, 0, 0, 0, 0, (0, 0)); // the war options are built again on the line in hand
        if (_hookSession is { } session)
        {
            ElementsUsed.For(session.State).Note(element); // M6 14: the caster keep keeps the best caster of each line the fight uses
        }
    }

    internal readonly record struct ElementPlan(BoltPick Bolt, double Seconds, string? Opener);

    // The same comparison for a hunt, a fight on the road, and an offline forecast.
    // Lines come in bare damage order, including the in-hand tie break. Keep that
    // order if no useful vulnerability is available or already on the target.
    internal static ElementPlan? PlanElement(IReadOnlyList<BoltPick> lines, uint wcid, CasterWar caster,
        uint warRanks, FightSnapshot target, ForecastAttack attack, FightPicker picker,
        double clock = 0, bool opens = true, Func<uint, double>? castCycle = null)
    {
        if (lines.Count == 0 || lines[0].Expected <= 0 || target.TargetMaxHealth <= 0 || target.TargetHealthFraction <= 0)
        {
            return null;
        }

        ElementPlan? best = null;
        var useful = false;
        PrepareForecast(ref target, in attack, wcid, creatureTrained: false, opens);
        foreach (var line in lines)
        {
            if (line.Expected <= 0 || attack.Spell(line.SpellId) is not { } spell || !WarSpellData.TryGet(line.SpellId, out var row))
            {
                continue;
            }

            var bolt = WarOptionOf(spell, line.LineName, row, warRanks);
            if (bolt.ReachMetres < target.Distance)
            {
                continue;
            }

            var s = target;
            var forecast = castCycle is null ? attack : attack with { BoltCycle = castCycle(spell.Id) };
            PriceForecastBolt(ref s, in forecast, wcid, bolt, line.Element, caster, caster.DamageRating, picker);
            var (seconds, opener) = picker.ElementPrice(in s, clock);
            useful |= opener is not null || picker.BoltMultiplier(s.TargetGuid, line.Element, clock, s.BoltCleaving) > 1;
            if (double.IsFinite(seconds) && (best is null || seconds < best.Value.Seconds - 1e-9))
            {
                best = new ElementPlan(line, seconds, opener);
            }
        }

        return useful ? best : null;
    }

    internal ElementPlan? LiveElement(IGameSessionView session, uint guid, uint wcid, double remaining,
        double defence, double distance, int cap, string current, bool opens, Func<uint, bool>? excluded = null)
    {
        var state = session.State;
        var q = state.Self.Qualities;
        if (remaining <= 0 || !q.TryGetSkill(MageTemplate.WarMagic, out var warSkill)
            || !GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out var war, out _)
            || !GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _)
            || !q.TryGetSkill(MageTemplate.LifeMagic, out var lifeSkill))
        {
            return null;
        }

        var account = _buffOptions.AccountName;
        var chance = _buffOptions.CastChance;
        var held = LevelFloor.HeldForAccount(state, MagicSchool.WarMagic, account);
        bool Refused(uint id) => _droppedSpells.Contains(id) || excluded?.Invoke(id) == true;
        bool Short(uint id) => Refused(id) || _shortStockSpells.Contains(id)
            || (held is not null && _spells.TryGetValue(id, out var info) && LevelFloor.ShortOf(held, info, out _, account));
        var caster = CasterWar.Held(state);
        var lines = CastElement.LinesOn(state, wcid, SpellOrNull, chance, cap, Short, current, caster);
        if (lines.Count < 2)
        {
            return null;
        }

        ManaOrder.TryManaConversion(q, out var conversion);
        var target = new FightSnapshot
        {
            TargetGuid = guid, TargetMaxHealth = remaining, TargetHealthFraction = 1, TargetMagicDefense = defence,
            Distance = distance, LineClear = true,
        };
        CombatAttack.ReadCaster(ref target, q, war, life, conversion);
        var meter = CastCycleMeter.For(state);
        var attack = new ForecastAttack(SpellOrNull, id => !Refused(id) && state.Self.Spellbook.Knows(id), Picker.Rows, chance, cap)
        {
            LifeInitPlusRanks = lifeSkill.Init + lifeSkill.Ranks,
            Floor = FloorFor,
            ShortOf = WarBoltPick.ComponentFloor(LevelFloor.HeldForAccount(state, MagicSchool.LifeMagic, account), account),
            OpenerCycle = _openerSpellId != 0 && meter.TryMean(_openerSpellId, out var measured, out _)
                ? measured : _heals.Seconds(DebuffCastKey, double.NaN),
        };
        return PlanElement(lines, wcid, caster, warSkill.Init + warSkill.Ranks, target, attack, Picker, session.Clock.Now,
            opens, id => meter.TryMean(id, out var cycle, out _) ? cycle : double.NaN);
    }

    /// <summary>Choose a line on taking a new target. Explicit spell orders and the arena keep their own spell.</summary>
    private void ElementFor(IGameSessionView session, uint guid)
    {
        if (_options.ArenaHere || _options.SpellId != 0 || !session.State.Objects.TryGet(guid, out var target))
        {
            return;
        }

        var wcid = target.Weenie.WeenieClassId;
        ElementPlan? plan = null;
        if (session.State.Self.Position is { } here && StandsAt(session, target) is { } at)
        {
            var (max, defence) = TargetStatsOf(wcid);
            var now = session.Clock.Now;
            var fraction = ReadHealth(session.State.Objects, guid, now, out var health, out _, out _, Threat.HealthReader.FightPicker) ? health : 1;
            var remaining = max * fraction - InFlightDamageOn(guid, at.ToGlobal(), now);
            plan = LiveElement(session, guid, wcid, remaining, defence, at.ToGlobal().DistanceTo(here.ToGlobal()),
                LevelCapFor(session.State.Self.Qualities), _boltElement, !_openerSettled.Contains(guid));
        }

        if ((plan?.Bolt ?? BestBoltOn(session.State, wcid)) is not { } pick)
        {
            return; // no line castable: the bolt in hand stays and the fight's own rules name the end
        }

        if (pick.Expected <= 0 && _elementNoted.Add(wcid))
        {
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"element: TODO(m6-element-immune): {target.Name ?? "creature"} ({wcid}) takes nothing from any line she can cast (resists: {Bestiary.ResistsText(wcid)}): the bolt goes and does 0; the learn plan has no line for it"));
        }

        if (plan is { } chosen)
        {
            _log.Info(LogCategory, FormattableString.Invariant($"element plan: {target.Name} ({wcid}): {chosen.Opener ?? "no opener"} then {pick.SpellName}, {chosen.Seconds:0.0} s including recovery"));
        }

        if (pick.Element == _boltElement)
        {
            return;
        }

        var from = _level >= 0 && _spells.TryGetValue(_levelIds[_level], out var held) ? held.Name : "none";
        LoadLine(pick.Element);
        var level = CastableRechosen(session.State, pick.Index);
        if (!_spells.TryGetValue(_levelIds[level], out var info))
        {
            return;
        }

        _level = level;
        _range = CastRange(info, _initPlusRanks);
        _manaNeeded = GearCasts.ManaCeiling(info, 0);
        _manaFloor = FloorFor(info);
        var lines = CastElement.LinesOn(session.State, wcid, SpellOrNull, _buffOptions.CastChance, LevelCapFor(session.State.Self.Qualities), _droppedSpells.Contains, _boltElement); // M6 16 Q4: the pick's own reading, the caster in her hands counted
        var reason = plan.HasValue ? "bare damage before vulnerabilities" : "the line that hits it hardest from her book";
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"element: {target.Name ?? "creature"} ({wcid}): {from} -> {info.Name} ({info.Id}), {reason}: {string.Join(", ", lines.Take(3))}; range {_range:0.#} m, mana up to {_manaNeeded}"));
    }

    /// <summary>D10's level on the line in hand (<see cref="ChooseLevel(uint, Spellbook?, double, out string, int)"/>'s rule over <see cref="_levelIds"/>): the highest the book holds at the fight's chance under the cap, or -1.</summary>
    private int ChooseOnLine(PlayerQualities q, Spellbook book, out uint skill, out string why, int maxLevel)
    {
        skill = 0;
        if (!GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out skill, out why))
        {
            return -1;
        }

        if (book is { IsKnown: false })
        {
            why = "the spellbook has not arrived (no PlayerDescription)";
            return -1;
        }

        var top = WarBoltPick.TopLevel(_levelIds, Math.Clamp(maxLevel, 1, Levels), id => book.Knows(id) && !_shortStockSpells.Contains(id) ? SpellOrNull(id) : null, skill, _buffOptions.CastChance); // a level that burns a short carried line is left out
        if (top >= 0)
        {
            why = string.Empty;
            return top;
        }

        why = string.Create(CultureInfo.InvariantCulture, $"no known {_boltLineName} level{(maxLevel < Levels ? $" up to {Numerals[Math.Clamp(maxLevel, 1, Levels) - 1]}" : string.Empty)} reaches a chance of {_buffOptions.CastChance} at War Magic skill {skill}");
        return -1;
    }
}
