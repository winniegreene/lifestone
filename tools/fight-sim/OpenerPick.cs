// The fight's opener and its war shapes as the client decides them (docs/fight-sim.md, "The opener" and "The finishers"): its own decider (FightPicker.Decide) on a snapshot filled from the simulator's objects as
// FightScenario.FillSnapshot fills it, the war pick's choice among the shapes (WarSpellPicker.Choose), the opener's line and level (FightScenario.LineOf, VulnerabilityLineOf, ChooseOpenerLevel) and its cast rules
// (FightScenario.OpenerRules).
// Plain C# with no ACE type, so Lifestone.Client.Tests compiles it too (OpenerPickTests).

using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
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

    /// <summary>Her maximum health, stamina and mana: the decision is made with her full (a fight's first decision).</summary>
    public required (uint Health, uint Stamina, uint Mana) Vitals { get; init; }

    /// <summary>ACE's damage rating factor with the caster she holds (<see cref="CasterWar.DamageRating"/>: the mastery bonus or 1).</summary>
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
    /// (<see cref="FightScenario.DebuffCastSeed"/>). <see cref="Openers.PlanFor"/> gives the simulator's own opener cast: its first-cast waits and ACE's cast (docs/fight-sim.md, "The opener").
    /// </summary>
    public double DebuffCastSeconds { get; init; } = double.NaN;

    /// <summary>
    /// The bolt's cast seconds as the fight has measured them (<c>FightScenario.CastSeconds</c>: its cast cycle, send to send, over <c>CastCycleMeter.MinCasts</c> casts), or NaN for the estimate it holds before
    /// (<see cref="FightPicker.FillBolt"/>). <see cref="Openers.PlanFor"/> gives the simulator's own bolt cast: ACE's whole cast and the overhead. The decider reads <see cref="DebuffCastSeconds"/> only beside it
    /// (<see cref="FightScenario.DebuffCastOnBoltFooting"/>).
    /// </summary>
    public double BoltCastSeconds { get; init; } = double.NaN;

    /// <summary>
    /// The level floor (<c>LevelFloor.ShortOf</c> over what her pack holds, as the fight hands it to <c>ChooseOpenerLevel</c>): the component a cast of a spell lacks, or null when the pack pays for it; null: every level counts as
    /// paid for.
    /// </summary>
    public Func<SpellInfo, string?>? ShortOf { get; init; }
}

/// <summary>The fight's move at a decision on a target: the opener, a war shape, or the bolt in hand (both null).</summary>
/// <param name="Opener">The opener to cast.</param>
/// <param name="War">The war pick's shape to cast instead of the bolt.</param>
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

    /// <summary>
    /// The snapshot the fight fills at a decision on a target (<c>FightScenario.FillSnapshot</c>), with <paramref name="boltId"/> as the bolt in hand. The inputs the fight measures as it goes are the values it holds before
    /// it has measured anything:
    /// <list type="bullet">
    /// <item>the bolt's cast seconds are its cycle as the fight measures it (<see cref="OpenerFacts.BoltCastSeconds"/>) with the flight added, else the estimate (<see cref="FightPicker.FillBolt"/>); a debuff's are the
    /// opener's as the fight measures it (<see cref="OpenerFacts.DebuffCastSeconds"/>) only beside a measured bolt, else the seed (<see cref="FightScenario.DebuffCastOnBoltFooting"/>, docs/fight-sim.md, "The opener");</item>
    /// <item>the dance's seconds a mana point is <see cref="FightRates.SeedSecondsPerMana"/>, the damage taken a second 0 and the heal's seconds a health point unset (a new <see cref="FightPicker"/>'s
    /// <see cref="FightRates"/>): at no incoming damage the heal's rate multiplies nothing;</item>
    /// <item>the target's health is <paramref name="targetFraction"/> of its maximum, read exact;</item>
    /// <item>the target's distance is <see cref="OpenerFacts.Distance"/> at every decision, where the live fight reads it anew at each: <c>FillSnapshot</c> puts it in the snapshot and in the bolt's cast seconds as its
    /// flight (<see cref="FightPicker.FillBolt"/>, the formula <c>FillSnapshot</c> uses on the war pick's bolt);</item>
    /// <item>with <see cref="OpenerFacts.WarOptions"/>, the war pick's choice among them (<see cref="WarSpellPicker.Choose"/>) on the target alone, at its distance and health share, her mana full, as <c>FillSnapshot</c>
    /// fills the snapshot's war fields.</item>
    /// </list>
    /// No ground is read: the debuffs allowed are every one the opener's cast holds (<see cref="FightScenario.CastableDebuffs"/>), and the target's attributes and swing are unknown (the debuffs that read them are skipped, as on a
    /// ground whose profile gives none). No drain is offered: a decision with her at full health scores none (<c>FightPicker.Consider</c>).
    /// </summary>
    /// <param name="f">Her and the creature.</param>
    /// <param name="boltId">The bolt in hand.</param>
    /// <param name="element">The element the bolt's vulnerability is scored for, or null for the bolt's own line's (<see cref="BoltElement.OfBolt"/>).</param>
    /// <param name="targetFraction">The target's health share.</param>
    public static FightSnapshot Snapshot(OpenerFacts f, uint boltId, string? element, double targetFraction)
    {
        ArgumentNullException.ThrowIfNull(f);
        var s = default(FightSnapshot);
        var (health, stamina, mana) = f.Vitals;
        (s.Health, s.HealthMax, s.Stamina, s.StaminaMax, s.Mana, s.ManaMax) = (health, health, stamina, stamina, mana, mana);
        (s.WarSkill, s.LifeSkill, s.CreatureSkill, s.ManaConversion, s.MeleeDefense) = (f.WarSkill, f.LifeSkill, f.CreatureSkill, f.ManaConversion, f.MeleeDefense);
        (s.TargetGuid, s.TargetName, s.TargetHealthFraction, s.TargetMaxHealth, s.TargetMagicDefense, s.Distance, s.LineClear) = (1, f.TargetName, targetFraction, f.TargetMaxHealth, f.TargetMagicDefense, f.Distance, true);
        (s.TargetHealthSource, s.TargetHealthAge, s.TargetHealthUnknown) = ("fight-sim", 0, false);
        s.TargetHealthDrainResistance = f.TargetHealthDrainResistance;
        FightPicker.FillTargetStats(ref s, null);
        s.DebuffLevel = Math.Clamp(WarCap.LiveCap(f.WarSkill), 1, 7);
        s.AllowedDebuffs = FightScenario.CastableDebuffs;
        FightScenario.FillDebuffBook(ref s, f.Rows, f.Knows, f.CreatureTrained);
        if (f.Spells.TryGetValue(boltId, out var bolt))
        {
            FightPicker.FillBolt(ref s, Estimates, bolt.Id, bolt.Name, bolt.BaseMana, bolt.Power, f.WarSkill, f.Distance, f.DamageRating);
        }

        if (element is not null)
        {
            s.BoltElement = element;
        }

        var boltMeasured = !double.IsNaN(f.BoltCastSeconds) && s.BoltMeanDamage > 0;
        if (boltMeasured && WarSpellData.TryGet(boltId, out var row))
        {
            s.BoltCastSeconds = f.BoltCastSeconds + (row.SpeedMetresPerSecond > 0 ? f.Distance / row.SpeedMetresPerSecond : 0); // the flight on the measured cycle, as FillSnapshot adds it
        }

        s.DebuffCastSeconds = FightScenario.DebuffCastOnBoltFooting(f.DebuffCastSeconds, boltMeasured, Estimates.Settings);
        if (f.WarOptions.Count > 1)
        {
            ReadOnlySpan<WarTarget> targets = [new WarTarget(f.Distance, targetFraction)];
            var index = Estimates.Choose(f.WarOptions, targets, new WarMage(f.WarSkill, f.ManaConversion, mana, f.TargetMaxHealth, f.DamageRating), out var seconds, out var boltSeconds, out var missing);
            if (index > 0 && missing == WarSpellPicker.Unusable.None)
            {
                var o = f.WarOptions[index];
                (s.WarName, s.WarSeconds, s.WarBoltSeconds, s.WarLevel) = (o.Name, seconds, boltSeconds, o.Row.Level);
                s.WarMana = ManaConversionModel.ExpectedCost(o.BaseMana, o.Power, f.ManaConversion, o.IgnoresManaConversion);
            }
        }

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

    /// <summary>
    /// The fight's move at a decision on a target at <paramref name="targetFraction"/> of its health, as <c>FightScenario.PickerDecide</c> makes it: the decider (<see cref="FightPicker.Decide"/>) on <see cref="Snapshot"/>,
    /// the debuffs allowed only while <paramref name="opens"/> (the target's opener not settled). A debuff is cast when the target is not under half its health (<see cref="FightScenario.OpenerMinHealthFraction"/>) and
    /// its line holds a level her book holds that she casts at <see cref="CastChance"/> under the fight's cap (<c>FightScenario.ChooseOpenerLevel</c>; the kit's components are not read offline); when it cannot be
    /// begun the decider is asked again with no debuff, as the fight asks it. A war move the decider picks is the war pick's shape of that name (<c>WarIndexOf</c>). The way out's price gate (<c>PricedPick</c>) is
    /// not played: her mana is full at each decision, the gate's case for refusing nothing.
    /// </summary>
    /// <param name="f">Her and the creature.</param>
    /// <param name="boltId">The bolt in hand.</param>
    /// <param name="element">The element its vulnerability is scored for, or null for its own line's.</param>
    /// <param name="targetFraction">The target's health share.</param>
    /// <param name="opens">True while the target's opener may still be cast.</param>
    public static FightChoice Choose(OpenerFacts f, uint boltId, string? element, double targetFraction, bool opens)
    {
        ArgumentNullException.ThrowIfNull(f);
        var snapshot = Snapshot(f, boltId, element, targetFraction);
        if (!opens)
        {
            snapshot.AllowedDebuffs = 0;
        }

        var picker = new FightPicker(NullLogSink.Instance, "fight-sim") { Rows = f.Rows };
        var pick = picker.Decide(in snapshot, 0);
        var why = string.Empty;
        if (pick.Kind == Lifestone.Client.Session.Mage.FightMoveKind.Debuff) // the client's move kinds, not the in-fight engine's
        {
            if (OpenerOf(f, pick, targetFraction, out why) is { } opener)
            {
                return new FightChoice(opener, null, why);
            }

            snapshot.AllowedDebuffs = 0;
            pick = picker.Decide(in snapshot, 0);
        }

        if (pick.Kind == Lifestone.Client.Session.Mage.FightMoveKind.War && f.WarOptions.Skip(1).FirstOrDefault(o => string.Equals(o.Name, pick.Spell, StringComparison.Ordinal)) is { } war)
        {
            return new FightChoice(null, war, pick.Why);
        }

        return new FightChoice(null, null, why.Length > 0 ? why : string.Create(CultureInfo.InvariantCulture, $"the decider keeps {pick.Spell} ({pick.AllIn:0.0} s all in): {pick.Why}"));
    }

    /// <summary>The opener of a debuff pick, or null with <paramref name="why"/>.</summary>
    private static OpenerChoice? OpenerOf(OpenerFacts f, in FightPick pick, double targetFraction, out string why)
    {
        if (targetFraction < FightScenario.OpenerMinHealthFraction)
        {
            why = "the target is under half its health (TryBeginOpener)";
            return null;
        }

        if (LevelOf(f, pick.Debuff, out var line, out var none) is not { } spell)
        {
            why = line is null
                ? string.Create(CultureInfo.InvariantCulture, $"the decider chose {pick.Spell}, whose line the opener's cast does not hold")
                : string.Create(CultureInfo.InvariantCulture, $"the decider chose {pick.Spell}; no level of {line.Name} is cast: {none}");
            return null;
        }

        why = pick.Why;
        return new OpenerChoice(pick.Debuff, line!.Name, spell.Id, spell.Name, pick.AllIn, pick.BoltAllIn);
    }

    /// <summary>
    /// The level of <paramref name="kind"/>'s line the fight casts (<c>FightScenario.LineOf</c>, <c>VulnerabilityLineOf</c>, <c>ChooseOpenerLevel</c> at <see cref="CastChance"/> under the fight's cap and the level floor of
    /// <see cref="OpenerFacts.ShortOf"/>), or null with the line (null when the opener's cast does not hold it) and why none.
    /// </summary>
    /// <param name="f">Her and the creature.</param>
    /// <param name="kind">The debuff.</param>
    /// <param name="line">Its line, or null.</param>
    /// <param name="none">Why no level is cast.</param>
    public static ProfileSpell? LevelOf(OpenerFacts f, DebuffKind kind, out ProfileLine? line, out string none)
    {
        ArgumentNullException.ThrowIfNull(f);
        none = string.Empty;
        line = FightScenario.LineOf(kind) is { } name ? ArenaProfile.ExtraNamed(name) ?? FightScenario.VulnerabilityLineOf(name, f.Rows) : null;
        if (line is null)
        {
            return null;
        }

        var skill = line.School == DatReaderWriter.Enums.MagicSchool.LifeMagic ? f.LifeSkill : f.CreatureSkill;
        var level = FightScenario.ChooseOpenerLevel(line, f.Spells, f.Knows, skill, CastChance, WarCap.LiveCap(f.WarSkill), f.ShortOf, out none);
        return level < 0 ? null : line.Spells[level];
    }

    /// <summary>The vulnerability of <paramref name="element"/> the fight would open with (<see cref="FightDebuffs.ElementOf"/>'s kind, <see cref="LevelOf"/>'s level), or null.</summary>
    /// <param name="f">Her and the creature.</param>
    /// <param name="element">The bolt's element.</param>
    public static ProfileSpell? VulnerabilityFor(OpenerFacts f, string element)
    {
        foreach (var kind in Enum.GetValues<DebuffKind>())
        {
            if (FightDebuffs.ElementOf(kind) == element)
            {
                return LevelOf(f, kind, out _, out _);
            }
        }

        return null;
    }

    /// <summary>The opener's cast rules on a fresh target (<see cref="FightScenario.OpenerRules"/> at the settings file's default tries before she moves on).</summary>
    public static CastRules Rules => FightScenario.OpenerRules(AutopilotSettings.DefaultTriesBeforeMovingOn);

    /// <summary>
    /// One opener on its target, cast by <paramref name="rules"/> as <c>CastAttempt</c> settles each cast: a fizzle is cast again while <see cref="CastRules.MaxFizzles"/> retries are left, a resist while the resists are at most
    /// <see cref="CastRules.MaxResists"/>; it ends landed, or at the first fizzle or resist past them. Each cast draws <paramref name="next"/> once for the fizzle and, when it leaves her hand, once for the resist.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="castChance">Her chance the cast does not fizzle.</param>
    /// <param name="landChance">The chance the creature does not resist it.</param>
    /// <param name="next">A uniform draw in [0, 1).</param>
    /// <exception cref="ArgumentException">The rules step down a level or bound the tries, which this does not play.</exception>
    public static (int Casts, int Fizzles, bool Landed) Tries(CastRules rules, double castChance, double landChance, Func<double> next)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(next);
        if (rules.LevelsDown != 0 || rules.MaxTries != 0)
        {
            throw new ArgumentException($"TODO(fight-sim-opener-rules): {rules.Name} steps down {rules.LevelsDown} level(s) or bounds the tries at {rules.MaxTries}; the simulator plays neither", nameof(rules));
        }

        var (casts, fizzles, resists) = (0, 0, 0);
        while (true)
        {
            casts++;
            var fizzled = next() >= castChance;
            var (done, landed) = Step(rules, ref fizzles, ref resists, fizzled, !fizzled && next() >= landChance);
            if (done)
            {
                return (casts, fizzles, landed);
            }
        }
    }

    /// <summary>
    /// One cast of an opener settled as <c>CastAttempt</c> settles it under <paramref name="rules"/>: a landed cast ends it; a fizzle is cast again while <see cref="CastRules.MaxFizzles"/> retries are left, a resist while the resists
    /// are at most <see cref="CastRules.MaxResists"/>. True in <c>Done</c> when no cast follows, and in <c>Landed</c> when the opener is on its target.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="fizzles">The fizzles so far, counted on.</param>
    /// <param name="resists">The resists so far, counted on.</param>
    /// <param name="fizzled">True when this cast fizzled.</param>
    /// <param name="resisted">True when it left her hand and was resisted.</param>
    public static (bool Done, bool Landed) Step(CastRules rules, ref int fizzles, ref int resists, bool fizzled, bool resisted)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (fizzled)
        {
            return (++fizzles > rules.MaxFizzles, false);
        }

        return resisted ? (++resists > rules.MaxResists, false) : (true, true);
    }
}
