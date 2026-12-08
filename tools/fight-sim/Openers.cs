using System.Globalization;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.WorldObjects;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.FightSim;

/// <summary>One opener spell as ACE casts it from her at one creature.</summary>
/// <param name="Spell">The spell.</param>
/// <param name="CastChance">Her chance it does not fizzle (<see cref="Strikes.CastChance"/>).</param>
/// <param name="LandChance">The chance the creature does not resist it (<see cref="Strikes.LandChance"/>: her skill of its school against the creature's Magic Defense).</param>
/// <param name="CastSeconds">One cast's seconds (<see cref="Strikes.CastSeconds"/>) and the client's overhead as given.</param>
/// <param name="ManaPerCast">The mean mana a cast that leaves her hand costs (Creature_Magic.cs CalculateManaUsage, sampled).</param>
/// <param name="Through">Her bolt sampled again with the spell on the creature.</param>
internal sealed record OpenerCast(Spell Spell, double CastChance, double LandChance, double CastSeconds, double ManaPerCast, Strike Through)
{
    /// <summary>The part of <see cref="CastSeconds"/> after the spell takes effect (<see cref="Strikes.RecoilSeconds"/>).</summary>
    public double RecoilSeconds { get; init; }
}

/// <summary>The fight's move at a decision in a kill (<see cref="FightPlan.At"/>): the opener to cast, or the strike to throw (the bolt in hand's or a war shape's), and which.</summary>
/// <param name="Opener">The opener to cast, or null.</param>
/// <param name="Shape">The war shape's strike thrown instead of the bolt, or null for the bolt.</param>
internal readonly record struct KillMove(OpenerCast? Opener, Strike? Shape);

/// <summary>
/// The fight's moves before and among one of her bolts at one creature: the client's decider at each decision (docs/fight-sim.md, "The opener" and "The finishers"), ACE's cast of the opener and its effect, and ACE's
/// strikes of the war shapes the decider picks.
/// </summary>
internal sealed class FightPlan
{
    private readonly OpenerFacts _facts;
    private readonly uint _boltId;
    private readonly string? _element;
    private readonly Func<uint, OpenerCast> _castOf;
    private readonly Func<uint, uint, Strike> _strikeOf;
    private readonly Dictionary<(long, bool), FightChoice> _decided = [];

    /// <param name="facts">Her and the creature as the decider reads them, the war pick's options with them.</param>
    /// <param name="boltId">The bolt in hand at the decision.</param>
    /// <param name="element">The element its vulnerability is scored for, or null for its own line's.</param>
    /// <param name="opens">True when the opener is offered (matchup's <c>s w/ opener</c>, rank, kills); false plays the bolt and the shapes alone.</param>
    /// <param name="castOf">ACE's cast of an opener spell, read once a spell.</param>
    /// <param name="strikeOf">ACE's strike of a war shape, through the opener of the id given (0: none), read once a pair.</param>
    public FightPlan(OpenerFacts facts, uint boltId, string? element, bool opens, Func<uint, OpenerCast> castOf, Func<uint, uint, Strike> strikeOf) =>
        (_facts, _boltId, _element, Opens, _castOf, _strikeOf) = (facts, boltId, element, opens, castOf, strikeOf);

    /// <summary>True when the opener is offered.</summary>
    public bool Opens { get; }

    /// <summary>The cast rules of the opener (<see cref="OpenerPick.Rules"/>).</summary>
    public CastRules Rules { get; } = OpenerPick.Rules;

    /// <summary>
    /// The move at a decision on the target with <paramref name="health"/> of its maximum left (read once a whole health point), the opener offered while <paramref name="settled"/> is false; a war shape struck through
    /// <paramref name="landed"/>, the opener on the target (0: none).
    /// </summary>
    public KillMove At(double health, bool settled, uint landed)
    {
        var key = ((long)Math.Round(health), Opens && !settled);
        if (!_decided.TryGetValue(key, out var choice))
        {
            _decided[key] = choice = OpenerPick.Choose(_facts, _boltId, _element, key.Item1 / _facts.TargetMaxHealth, key.Item2);
        }

        return choice.Opener is { } opener ? new KillMove(_castOf(opener.SpellId), null)
            : choice.War is { } war ? new KillMove(null, _strikeOf(war.Row.Id, landed))
            : default;
    }

    /// <summary>The debuff cast seconds the decider reads (<see cref="OpenerFacts.DebuffCastSeconds"/>; NaN: the client's seed).</summary>
    public double DebuffCastSeconds => _facts.DebuffCastSeconds;

    /// <summary>The bolt's cast seconds the decider reads before its flight (<see cref="OpenerFacts.BoltCastSeconds"/>; NaN: the estimate).</summary>
    public double BoltCastSeconds => _facts.BoltCastSeconds;

    /// <summary>The decider's word at full health, as a line.</summary>
    public string AtFull()
    {
        var choice = OpenerPick.Choose(_facts, _boltId, _element, 1.0, Opens);
        return choice.Opener is { } opener ? string.Create(CultureInfo.InvariantCulture, $"{opener.SpellName} first ({opener.AllIn:0.0} s all in against the bolt's {opener.BoltAllIn:0.0} s by the decider's estimates: {choice.Why})")
            : choice.War is { } war ? string.Create(CultureInfo.InvariantCulture, $"no opener: {war.Name} first, the war pick's shape ({choice.Why})")
            : "no opener: " + choice.Why;
    }
}

/// <summary>The opener offline, on ACE's objects.</summary>
internal static class Openers
{
    private static DebuffRows? _rows;

    /// <summary>The decider's rows from the client's SpellTable, as the fight's picker holds them (<see cref="DebuffRows.FromSpellTable"/>).</summary>
    private static DebuffRows Rows => _rows ??= DebuffRows.FromSpellTable(Build.ClientSpells, out _);

    /// <summary>Her and <paramref name="monster"/> as the decider reads them, from ACE's objects: her current skills and maxima, the creature's maximum health, effective Magic Defense and health-drain resistance, and its distance.</summary>
    /// <param name="her">Her.</param>
    /// <param name="monster">The creature.</param>
    /// <param name="with">The spells <c>--with</c> names, known as if she held them.</param>
    /// <param name="distance">The target's distance at the decisions (<c>--distance</c>), metres.</param>
    public static OpenerFacts FactsOf(Player her, Creature monster, string? with, double distance)
    {
        var book = (her.Biota.PropertiesSpellBook?.Keys ?? []).Select(id => (uint)id).ToHashSet();
        if (with is not null)
        {
            book.UnionWith(World.SpellsNamed(with).Select(s => s.Id));
        }

        uint Current(Skill skill) => her.GetCreatureSkill(skill).Current;
        var wand = her.GetEquippedWand();
        return new OpenerFacts
        {
            WarSkill = Current(Skill.WarMagic),
            LifeSkill = Current(Skill.LifeMagic),
            CreatureSkill = Current(Skill.CreatureEnchantment),
            CreatureTrained = her.GetCreatureSkill(Skill.CreatureEnchantment).AdvancementClass >= SkillAdvancementClass.Trained,
            ManaConversion = Current(Skill.ManaConversion),
            MeleeDefense = Current(Skill.MeleeDefense),
            Vitals = (her.Health.MaxValue, her.Stamina.MaxValue, her.Mana.MaxValue),
            DamageRating = wand is not null && her.GetHeritageBonus(wand) ? GearScore.MasteryBonus : 1.0, // CasterWar.DamageRating: the heritage bonus of SpellProjectile.DamageTarget
            TargetName = monster.Name,
            TargetMaxHealth = monster.Health.MaxValue,
            TargetMagicDefense = monster.GetEffectiveMagicDefense(),
            TargetHealthDrainResistance = monster.GetResistanceMod(ResistanceType.HealthDrain),
            Spells = Build.ClientSpells,
            Knows = book.Contains,
            Rows = Rows,
            Distance = distance,
            ShortOf = PackFloor.Of(her),
        };
    }

    /// <summary>
    /// The fight's plan before and among <paramref name="strike"/>'s spell at <paramref name="monster"/>: the bolt in hand at the decision is that spell when it is a level of a bolt line; a fire shape rides the fire line, so
    /// the decision is the fire line's bolt's (<paramref name="war"/>'s fire line) and its vulnerability fire; any other spell (an arc, a shape of another element) scores no vulnerability. The war pick's shapes are
    /// weighed only when the spell is the level of the line the fight holds at this creature (<paramref name="war"/>'s line, option 0 of <c>FightScenario.WarBuildOptions</c>), and only those that throw one projectile
    /// (<see cref="ShapesOf"/>).
    /// </summary>
    /// <param name="her">Her.</param>
    /// <param name="monster">The creature.</param>
    /// <param name="strike">Her bolt's strike.</param>
    /// <param name="war">The client's war pick at the creature (<see cref="Strikes.LiveWarOn"/>).</param>
    /// <param name="facts">Her and the creature as the decider reads them (<see cref="FactsOf"/>).</param>
    /// <param name="opens">True when the opener is offered.</param>
    /// <param name="casts">The casts sampled for each strike.</param>
    /// <param name="castOverhead">The client's overhead a cast, as given.</param>
    /// <param name="cache">ACE's casts of the opener spells already read for this creature, by opener and bolt, and its strikes by spell and opener.</param>
    /// <param name="firstSeconds">The seconds before the server starts her first cast at a creature (<see cref="KillEndsOn.FirstSeconds"/>): part of the opener's cast as the live fight measures it.</param>
    public static FightPlan PlanFor(Player her, Creature monster, Strike strike, LiveWar war, OpenerFacts facts, bool opens, int casts, double castOverhead, PlanCache cache, double firstSeconds)
    {
        var id = strike.Spell.Id;
        var (bolt, element) = BoltElement.ElementOfSpell(id) is not null ? (id, (string?)null)
            : WarCap.IsFireShape(id) && war.Lines.FirstOrDefault(l => l.Element == "fire") is { } fire ? (fire.SpellId, "fire")
            : (id, null);
        var withShapes = war.Line is { } line && line.SpellId == id ? facts with { WarOptions = ShapesOf(her, war, facts) } : facts;
        withShapes = withShapes with
        {
            DebuffCastSeconds = MeasuredDebuffSeconds(her, withShapes, element ?? BoltElement.ElementOfSpell(bolt), castOverhead, firstSeconds),
            BoltCastSeconds = new Spell(bolt) is { NotFound: false } boltSpell ? Strikes.CastSeconds(her, boltSpell) + castOverhead : double.NaN, // its cycle send to send, as CastCycleMeter measures it
        };
        Strike StrikeOf(uint spell, uint opener)
        {
            if (cache.Strikes.TryGetValue((spell, opener), out var known))
            {
                return known;
            }

            return cache.Strikes[(spell, opener)] = opener == 0 ? Strikes.Of(her, monster, new Spell(spell), casts) : Through(her, monster, new Spell(opener), new Spell(spell), casts);
        }

        return new FightPlan(withShapes, bolt, element, opens, opener => cache.Openers.TryGetValue((opener, id), out var known) ? known : cache.Openers[(opener, id)] = CastOf(her, monster, new Spell(opener), strike, casts, castOverhead), StrikeOf);
    }

    /// <summary>
    /// The debuff cast seconds the live fight's decider reads once an opener's cast is measured (<c>FightScenario.DebuffCastSeconds</c>: the opener's seconds from its try to its proof, <c>NoteDebuffSeconds</c>), as the simulator
    /// models that cast: the vulnerability of the bolt's element the fight would cast (<see cref="OpenerPick.VulnerabilityFor"/>), its first-cast waits and ACE's cast with FinishCast's wait (the proof is the server's end of the
    /// cast) and the overhead given. NaN (the client's seed) when the fight casts no such vulnerability.
    /// </summary>
    private static double MeasuredDebuffSeconds(Player her, OpenerFacts facts, string? element, double castOverhead, double firstSeconds) =>
        element is not null && OpenerPick.VulnerabilityFor(facts, element) is { } spell && new Spell(spell.Id) is { NotFound: false } opener
            ? firstSeconds + Strikes.CastSeconds(her, opener) + castOverhead
            : double.NaN;

    /// <summary>
    /// The war pick's options with <paramref name="war"/>'s line in hand, as <c>FightScenario.WarBuildOptions</c> builds them (<c>FightScenario.WarOptionOf</c> on the client's SpellTable rows, her War Magic's
    /// initial level and ranks for the reach): option 0 the line's level, then each of <paramref name="war"/>'s fire shapes that throws one projectile. A shape of several projectiles (the volley, the blast) is left out:
    /// <c>TODO(fight-sim-multi-projectile)</c>, named under matchup's table.
    /// </summary>
    private static IReadOnlyList<WarOption> ShapesOf(Player her, LiveWar war, OpenerFacts facts)
    {
        var skill = her.GetCreatureSkill(Skill.WarMagic);
        var initPlusRanks = skill.InitLevel + skill.Ranks;
        var options = new List<WarOption>();
        foreach (var id in war.Spells)
        {
            if (!facts.Spells.TryGetValue(id, out var info) || !WarSpellData.TryGet(id, out var row) || (options.Count > 0 && new Spell(id).NumProjectiles != 1))
            {
                continue;
            }

            options.Add(FightScenario.WarOptionOf(info, options.Count == 0 ? war.Line!.LineName : info.Name, row, initPlusRanks));
        }

        return options;
    }

    /// <summary>
    /// ACE's cast of <paramref name="opener"/> from her at <paramref name="monster"/>, and <paramref name="strike"/>'s spell sampled again through it: the enchantment is laid on the creature as ACE lays a cast's
    /// (EnchantmentManager.Add, as WorldObject.CreateEnchantment calls it, WorldObject_Magic.cs:373-406 @95ef426d), so her bolts strike through its resistance mod (Creature.GetResistanceMod and the vulnerability's
    /// StatModValue), then taken off again.
    /// </summary>
    private static OpenerCast CastOf(Player her, Creature monster, Spell opener, Strike strike, int casts, double castOverhead)
    {
        var through = Through(her, monster, opener, strike.Spell, casts);
        double mana = 0;
        const int ManaRolls = 2000;
        for (var i = 0; i < ManaRolls; i++)
        {
            mana += her.CalculateManaUsage(her, opener, monster);
        }

        return new OpenerCast(opener, Strikes.CastChance(her, opener), Strikes.LandChance(her, monster, opener), Strikes.CastSeconds(her, opener) + castOverhead, mana / ManaRolls, through) { RecoilSeconds = Strikes.RecoilSeconds(her, opener) };
    }

    /// <summary>
    /// <paramref name="spell"/> sampled from her at <paramref name="monster"/> with <paramref name="opener"/> on it: the enchantment laid as ACE lays a cast's (EnchantmentManager.Add, as WorldObject.CreateEnchantment calls
    /// it, WorldObject_Magic.cs:373-406 @95ef426d), so the strikes read its resistance mod (Creature.GetResistanceMod and the vulnerability's StatModValue), then taken off again.
    /// </summary>
    private static Strike Through(Player her, Creature monster, Spell opener, Spell spell, int casts)
    {
        var before = monster.Biota.PropertiesEnchantmentRegistry?.ToList() ?? [];
        monster.EnchantmentManager.Add(opener, her, her.GetEquippedWand());
        try
        {
            return Strikes.Of(her, monster, spell, casts);
        }
        finally
        {
            foreach (var added in (monster.Biota.PropertiesEnchantmentRegistry?.ToList() ?? []).Where(e => !before.Contains(e)))
            {
                monster.EnchantmentManager.Remove(added, false);
            }
        }
    }
}

/// <summary>What the plans of one creature read from ACE once: the opener casts by opener and bolt, the strikes by spell and the opener on the creature (0: none).</summary>
internal sealed class PlanCache
{
    /// <summary>The opener casts.</summary>
    public Dictionary<(uint Opener, uint Bolt), OpenerCast> Openers { get; } = [];

    /// <summary>The strikes.</summary>
    public Dictionary<(uint Spell, uint Opener), Strike> Strikes { get; } = [];
}

/// <summary>
/// The level floor as the live fight reads it (docs/fight-sim.md, "With her heals"): <c>LevelFloor.ShortOf</c> over what her pack holds by weenie class (<c>GearInventory.CountAll</c>'s count, here ACE's
/// <c>Player.GetAllPossessions</c>), on the account's formula (<c>LevelFloor.HeldForAccount</c> with the account given: the fight passes the account, so the floor applies to every school).
/// </summary>
internal static class PackFloor
{
    /// <summary>The component a cast of a spell lacks in her pack, or null when it pays for it.</summary>
    /// <param name="her">Her.</param>
    public static Func<Lifestone.Data.Magic.SpellInfo, string?> Of(Player her)
    {
        var held = her.GetAllPossessions().GroupBy(o => o.WeenieClassId).ToDictionary(g => g.Key, g => g.Sum(o => o.StackSize ?? 1));
        var account = her.Session?.Account;
        return info => LevelFloor.ShortOf(held, info, out var need, account) ? need : null;
    }
}
