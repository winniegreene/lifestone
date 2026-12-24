// FightPicker and CombatAttack own the selection rules. This adapter builds their inputs without ACE types
// so OpenerPickTests can exercise exactly the same path as the simulator.
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.FightSim;

/// <summary>Her and one creature as the fight's decider reads them, from the simulator's objects.</summary>
internal sealed record OpenerFacts
{
    /// <summary>Her current War Magic, Life Magic and Creature Enchantment, buffs in.</summary>
    public required uint WarSkill { get; init; }

    /// <summary>Her current Life Magic.</summary>
    public required uint LifeSkill { get; init; }

    /// <summary>Her current Creature Enchantment.</summary>
    public required uint CreatureSkill { get; init; }

    /// <summary>True when her Creature Enchantment is trained.</summary>
    public required bool CreatureTrained { get; init; }

    /// <summary>Her current Mana Conversion.</summary>
    public required uint ManaConversion { get; init; }

    /// <summary>Her current Melee Defense.</summary>
    public required uint MeleeDefense { get; init; }

    /// <summary>Her maximum vitals. The healed fight also supplies her current mana at each decision.</summary>
    public required (uint Health, uint Stamina, uint Mana) Vitals { get; init; }

    public uint WarInitPlusRanks { get; init; }
    public uint LifeInitPlusRanks { get; init; }
    public uint Wcid { get; init; }
    public CasterWar? Caster { get; init; }
    public uint ManaReserve { get; init; }

    /// <summary>The bolt line's resistance times the caster's whole factor, including mastery.</summary>
    public required double DamageRating { get; init; }

    /// <summary>The creature's name.</summary>
    public required string TargetName { get; init; }

    /// <summary>The creature's maximum health.</summary>
    public required double TargetMaxHealth { get; init; }

    /// <summary>The creature's Magic Defense.</summary>
    public required double TargetMagicDefense { get; init; }

    /// <summary>The creature's health-drain resistance.</summary>
    public required double TargetHealthDrainResistance { get; init; }

    /// <summary>The SpellTable.</summary>
    public required IReadOnlyDictionary<uint, SpellInfo> Spells { get; init; }

    /// <summary>True for a spell her book holds.</summary>
    public required Func<uint, bool> Knows { get; init; }

    /// <summary>The decider's debuff rows (<see cref="DebuffRows.FromSpellTable"/>, as the fight's picker holds them).</summary>
    public required DebuffRows Rows { get; init; }

    /// <summary>The target's distance at the decision, metres (<c>--distance</c>; 0, contact, when not given): the snapshot's distance and the bolt's flight in its cast seconds, as <c>FillSnapshot</c> reads it.</summary>
    public double Distance { get; init; }

    /// <summary>
    /// The war pick's options with the bolt in hand (<c>FightScenario.WarBuildOptions</c>: option 0 the bolt, then the fire line's shapes the simulator throws), or empty: no shape is weighed and the bolt is the only war
    /// move, as in a fight with no options built.
    /// </summary>
    public IReadOnlyList<WarOption> WarOptions { get; init; } = [];

    /// <summary>
    /// A debuff's cast seconds as the fight has measured them (<c>FightScenario.DebuffCastSeconds</c>: an opener's seconds from its try to its proof, over its casts), or NaN for the value it holds before it has measured one
    /// (<see cref="FightScenario.DebuffCastSeed"/>).
    /// </summary>
    public double DebuffCastSeconds { get; init; } = double.NaN;

    /// <summary>
    /// The bolt's cast seconds as the fight has measured them (<c>FightScenario.CastSeconds</c>: its cast cycle, send to send, over <c>CastCycleMeter.MinCasts</c> casts), or NaN for the estimate it holds before
    /// (<see cref="FightPicker.FillBolt"/>). The decider reads <see cref="DebuffCastSeconds"/> only beside it
    /// (<see cref="FightScenario.DebuffCastOnBoltFooting"/>).
    /// </summary>
    public double BoltCastSeconds { get; init; } = double.NaN;

    /// <summary>Time until a finishing bolt launches, used to check vulnerability expiry.</summary>
    public Func<uint, double>? BoltCycle { get; init; }

    public uint Floor(SpellInfo info) => FightScenario.AttackFloor(info, ManaConversion, ManaOrderOptions.Default, ManaReserve);

    /// <summary>
    /// The component a cast lacks, or null when the pack pays for it. Without a pack, assume every level is paid for.
    /// </summary>
    public Func<SpellInfo, string?>? ShortOf { get; init; }
}

/// <summary>The opener, a different war spell, or the bolt in hand (both null).</summary>
/// <param name="Opener">The opener to cast.</param>
/// <param name="War">A shape or cheaper finishing bolt to cast in place of the bolt in hand.</param>
/// <param name="Why">The decider's reason, or why there is no opener.</param>
internal sealed record FightChoice(OpenerChoice? Opener, WarOption? War, string Why);

/// <summary>The opener the decider plays before a bolt.</summary>
/// <param name="Kind">The debuff.</param>
/// <param name="Line">Its line's name.</param>
/// <param name="SpellId">The level cast.</param>
/// <param name="SpellName">Its name.</param>
/// <param name="AllIn">The decider's all-in seconds with it.</param>
/// <param name="BoltAllIn">The decider's all-in seconds of the bolt alone.</param>
internal sealed record OpenerChoice(DebuffKind Kind, string Line, uint SpellId, string SpellName, double AllIn, double BoltAllIn);

/// <summary>The fight's opener, offline.</summary>
internal static class OpenerPick
{
    /// <summary>The cast chance of the fight's spells, the opener's included: the ladder's plan chance (<see cref="WarCap.PlanChance"/>, the level up job's).</summary>
    public static double CastChance => WarCap.PlanChance;

    /// <summary>The picker's estimates the fight holds (<c>WarPickSettings</c>' defaults: the gesture and overhead of a cast, a ring's floor).</summary>
    private static readonly WarSpellPicker Estimates = new(new WarPickSettings());

    /// <summary>Use the live attack pricing with the simulator's skills, inventory, target and cast cycles.</summary>
    public static FightSnapshot Snapshot(OpenerFacts f, uint boltId, string? element, double targetFraction) =>
        Snapshot(f, boltId, element, targetFraction, true, 0, 0, f.Vitals.Mana, out _, out _);

    private static FightSnapshot Target(OpenerFacts f, double targetFraction, uint mana)
    {
        var s = default(FightSnapshot);
        var (health, stamina, maximum) = f.Vitals;
        (s.Health, s.HealthMax, s.Stamina, s.StaminaMax, s.Mana, s.ManaMax) = (health, health, stamina, stamina, mana, maximum);
        (s.WarSkill, s.LifeSkill, s.CreatureSkill, s.ManaConversion, s.MeleeDefense) = (f.WarSkill, f.LifeSkill, f.CreatureSkill, f.ManaConversion, f.MeleeDefense);
        (s.TargetGuid, s.TargetName, s.TargetHealthFraction, s.TargetMaxHealth, s.TargetMagicDefense, s.Distance, s.LineClear) = (1, f.TargetName, targetFraction, f.TargetMaxHealth, f.TargetMagicDefense, f.Distance, true);
        s.TargetHealthSource = "fight-sim";
        s.TargetHealthDrainResistance = f.TargetHealthDrainResistance;
        return s;
    }

    private static ForecastAttack Attack(OpenerFacts f) =>
        new(id => f.Spells.GetValueOrDefault(id), f.Knows, f.Rows, CastChance, WarCap.LiveCap(f.WarSkill))
        {
            LifeInitPlusRanks = f.LifeInitPlusRanks,
            ShortOf = f.ShortOf,
            Floor = f.Floor,
            BoltCycle = f.BoltCastSeconds,
            OpenerCycle = f.DebuffCastSeconds,
        };

    internal static BoltPick? Element(OpenerFacts f, IReadOnlyList<BoltPick> lines)
    {
        var picker = new FightPicker(NullLogSink.Instance, "fight-sim") { Rows = f.Rows };
        return FightScenario.PlanElement(lines, f.Wcid, f.Caster ?? CasterWar.None, f.WarInitPlusRanks,
            Target(f, 1, f.Vitals.Mana), Attack(f), picker, castCycle: f.BoltCycle)?.Bolt;
    }

    private static FightSnapshot Snapshot(OpenerFacts f, uint boltId, string? element, double targetFraction, bool opens,
        uint landed, double remainingSeconds, uint mana, out FightPicker picker, out WarOption? finisher)
    {
        ArgumentNullException.ThrowIfNull(f);
        picker = new FightPicker(NullLogSink.Instance, "fight-sim") { Rows = f.Rows };
        finisher = null;
        var s = Target(f, targetFraction, mana);
        if (!f.Spells.TryGetValue(boltId, out var top) || !WarSpellData.TryGet(boltId, out var row))
        {
            return s;
        }

        if (landed != 0 && f.Spells.TryGetValue(landed, out var effect) && f.Rows.Named(effect.Name) is { } debuff)
        {
            picker.NoteLanded(s.TargetGuid, debuff.Kind, debuff.Magnitude, remainingSeconds);
        }

        var bolt = FightScenario.WarOptionOf(top, top.Name, row, f.WarInitPlusRanks);
        var elementName = element ?? BoltElement.OfBolt(boltId);
        var attack = Attack(f);
        if (targetFraction is > 0 and < 1 && row is { Kind: WarKind.Bolt, Level: > 1 } &&
            BoltElement.ElementOfSpell(boltId) is { } line && f.WarOptions.Count > 0)
        {
            var book = new AttackSpells(f.Spells, f.Knows, f.WarInitPlusRanks, CastChance, f.ShortOf);
            var ledger = picker;
            var target = s.TargetGuid;
            var shot = WarBoltPick.CheaperFinisher(book, top, row, line, f.WarSkill, f.ManaConversion, ForecastAttack.Rating(f.Caster, f.Wcid, line, f.DamageRating),
                targetFraction * f.TargetMaxHealth, f.Distance, f.BoltCycle ?? (_ => FightScenario.DebuffCastSeed(Estimates.Settings)),
                vulnerability: arrival => ledger.BoltMultiplier(target, line, arrival, f.Caster?.Cleaving(line) ?? 1));
            if (shot is not null && WarSpellData.TryGet(shot.Id, out var lower))
            {
                finisher = bolt = FightScenario.WarOptionOf(shot, top.Name, lower, f.WarInitPlusRanks);
            }
        }

        FightScenario.PriceForecast(ref s, in attack, f.Wcid, bolt, elementName, f.Caster, f.DamageRating, f.WarOptions, f.CreatureTrained,
            picker, opens && landed == 0);
        return s;
    }

    /// <summary>
    /// The opener the fight casts at a decision on a target at <paramref name="targetFraction"/> of its health, or null with <paramref name="why"/> (<see cref="Choose"/> with the opener offered).
    /// </summary>
    /// <param name="f">Her and the creature.</param>
    /// <param name="boltId">The bolt in hand.</param>
    /// <param name="element">The element its vulnerability is scored for, or null for its own line's.</param>
    /// <param name="targetFraction">The target's health share.</param>
    /// <param name="why">Why none, or the decider's reason.</param>
    public static OpenerChoice? Decide(OpenerFacts f, uint boltId, string? element, double targetFraction, out string why)
    {
        var choice = Choose(f, boltId, element, targetFraction, opens: true);
        why = choice.Why;
        return choice.Opener;
    }

    /// <summary>Use the same picker and send the exact level it scored. A settled opener can still affect the next shot.</summary>
    public static FightChoice Choose(OpenerFacts f, uint boltId, string? element, double targetFraction, bool opens,
        uint landed = 0, uint? mana = null, double remainingSeconds = double.PositiveInfinity)
    {
        var snapshot = Snapshot(f, boltId, element, targetFraction, opens, landed, remainingSeconds, mana ?? f.Vitals.Mana, out var picker, out var finisher);
        var pick = picker.Decide(in snapshot, 0);
        if (pick.Kind == Lifestone.Client.Session.Mage.FightMoveKind.Debuff &&
            FightScenario.LineOf(pick.Debuff) is { } line && f.Rows.Find(pick.Debuff, pick.Level) is { } winner)
        {
            var opener = new OpenerChoice(pick.Debuff, line, winner.Id, winner.Name, pick.AllIn, pick.BoltAllIn);
            return new FightChoice(opener, null, pick.Why);
        }

        if (pick.Kind == Lifestone.Client.Session.Mage.FightMoveKind.War && f.WarOptions.Skip(1).FirstOrDefault(o => string.Equals(o.Name, pick.Spell, StringComparison.Ordinal)) is { } war)
        {
            return new FightChoice(null, war, pick.Why);
        }

        return new FightChoice(null, finisher, string.Create(CultureInfo.InvariantCulture, $"the decider keeps {pick.Spell} ({pick.AllIn:0.0} s all in): {pick.Why}"));
    }

    /// <summary>Every send spends one of the target's attempts, even if a resist changes the next pick.</summary>
    public static (bool Done, bool Landed) Step(ref int attempts, bool fizzled, bool resisted)
    {
        attempts++;
        var landed = !fizzled && !resisted;
        return (landed || attempts >= AutopilotSettings.DefaultTriesBeforeMovingOn, landed);
    }
}
