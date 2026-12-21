using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One school's spellbook and supplies at a decision. Range uses initial skill plus ranks, casting uses buffed skill.</summary>
internal readonly record struct AttackSpells(IReadOnlyDictionary<uint, SpellInfo> Table, Func<uint, bool> Knows,
    uint InitPlusRanks, double Chance, Func<SpellInfo, string?>? ShortOf, IReadOnlySet<uint>? Refused = null)
{
    internal SpellInfo? Available(uint id, uint skill, double distance) =>
        Knows(id) && Refused?.Contains(id) != true && Table.TryGetValue(id, out var info)
        && WarBoltPick.Reaches(skill, info.Power, Chance) && FightScenario.CastRange(info, InitPlusRanks) >= distance
        && ShortOf?.Invoke(info) is null ? info : null;
}

/// <summary>Attack decisions for a selected creature. The host supplies legal targets, resources and observations.</summary>
internal static class CombatAttack
{
    internal static double DrainTake(double gain, double loss, double cap)
    {
        var lost = gain / Math.Max(0.25, 1.0 - loss);
        return cap > 0 ? Math.Min(lost, cap) : lost;
    }

    internal static bool ReadCaster(ref FightSnapshot s, PlayerQualities q, uint war, uint life, uint conversion)
    {
        var creatureTrained = GearCasts.TryCurrentSkill(q, MageTemplate.CreatureEnchantment, out var creature, out _);
        GearCasts.TryCurrentSkill(q, MageTemplate.MeleeDefense, out var melee, out _);
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        (s.Health, s.HealthMax, s.Stamina, s.StaminaMax, s.Mana, s.ManaMax) = (health, healthMax, stamina, staminaMax, mana, manaMax);
        (s.WarSkill, s.LifeSkill, s.CreatureSkill, s.ManaConversion, s.MeleeDefense) = (war, life, creature, conversion, melee);
        return creatureTrained;
    }

    internal static FightPick Choose(FightPicker picker, ref FightSnapshot s, double clock, FightDrain drain, MeasuredHeals heals,
        double selfSeconds, double damageWeight, ILogSink log, string category)
    {
        var pick = picker.Decide(in s, clock);
        while (pick.Kind == FightMoveKind.DrainHealth)
        {
            // Compare with Heal Self before committing a drain. Remove only the losing level and score again.
            var id = DrainPicker.Ids[pick.Level - 1];
            var situation = new DrainSituation(s.Health, s.HealthMax, s.Mana, (uint)s.LifeSkill, 0,
                (uint)Math.Round(s.TargetMaxHealth * Math.Clamp(s.TargetHealthFraction, 0, 1)),
                (uint)Math.Round(s.TargetMagicDefense), s.Distance, s.TargetHealthDrainResistance ?? 1.0);
            foreach (ref readonly var level in drain.Levels)
            {
                if (level.Info.Id != id)
                {
                    continue;
                }

                if (FightHealPick.BeatsSelf(drain, heals, selfSeconds, in level, in situation, s.TargetGuid,
                    picker.Rates.SecondsPerMana, damageWeight, log, category, "pick", out _, out _))
                {
                    return pick;
                }

                break;
            }

            s.OfferDrain(pick.Level, false);
            pick = picker.Decide(in s, clock);
        }

        return pick;
    }

    // The spell table, pack and allowed openers are supplied by the host. Everything from the
    // first bolt's damage through the fastest alternative is priced in the same order.
    internal readonly record struct Supply(GameState State, IReadOnlyDictionary<uint, SpellInfo> Spells,
        string? Account, double Chance, IReadOnlySet<uint> Refused, Func<SpellInfo, uint> Floor);

    internal static int Price(ref FightSnapshot s, FightPicker picker, in Supply supply, uint wcid, WarOption bolt,
        WarPicks picks, Span<WarTarget> targets, double clock, double castSeconds, bool planAttack)
    {
        var state = supply.State;
        s.BoltElement = BoltElement.OfBolt(bolt.Row.Id);
        var rating = planAttack ? WarBoltPick.BoltFactor(state, wcid, s.BoltElement) : CasterWar.DamageRatingOf(state);
        int? levels = planAttack ? 0 : null;
        if (planAttack && s.AllowedDebuffs != 0 && state.Self.Qualities.TryGetSkill(MageTemplate.LifeMagic, out var skill))
        {
            var book = new LiveBook(supply, LevelFloor.HeldForAccount(state, MagicSchool.LifeMagic, supply.Account));
            levels = VulnerabilityLevels(in s, picker, in book, skill.Init + skill.Ranks, supply.Chance);
        }

        return Price(ref s, picker, bolt, picks.Picker, picks.Options, targets, clock, castSeconds, rating, levels);
    }

    // A null mask is the unplanned arena path. Zero means an attack with no usable vulnerability.
    internal static int Price(ref FightSnapshot s, FightPicker picker, WarOption bolt, WarSpellPicker model,
        IReadOnlyList<WarOption> options, Span<WarTarget> targets, double clock, double castSeconds, double rating, int? levels)
    {
        var war = (uint)s.WarSkill;
        var flight = bolt.Row.SpeedMetresPerSecond > 0 ? s.Distance / bolt.Row.SpeedMetresPerSecond : 0;
        s.BoltName = bolt.Name;
        s.VulnerabilityLevels = levels;
        if (levels.HasValue)
        {
            s.Roll = new BoltRoll(BoltElement.LineOf(bolt.Row, bolt.Power), war, model.Settings.CritChance, rating);
            s.BoltFlightSeconds = flight;
        }

        s.BoltMeanDamage = model.MeanHit(bolt, war, rating);
        s.BoltCastSeconds = castSeconds + flight;
        (s.BoltBaseMana, s.BoltPower, s.BoltLevel) = (bolt.BaseMana, bolt.Power, bolt.Row.Level);
        SeedHealRate(picker, in s);
        if (targets.IsEmpty || options.Count < 2)
        {
            return 0;
        }

        if (levels.HasValue)
        {
            rating *= picker.BoltMultiplier(s.TargetGuid, s.BoltElement ?? BoltElement.Unknown, clock);
        }

        targets[0] = new WarTarget(s.Distance, s.TargetHealthFraction);
        var mage = new WarMage((uint)s.WarSkill, (uint)s.ManaConversion, s.Mana, s.TargetMaxHealth, rating);
        var index = model.Choose(options, targets, in mage, out var seconds, out var boltSeconds, out _, bolt);
        if (index <= 0)
        {
            return 0;
        }

        var o = options[index];
        (s.WarName, s.WarSeconds, s.WarBoltSeconds, s.WarLevel) = (o.Name, seconds, boltSeconds, o.Row.Level);
        s.WarMana = ManaConversionModel.ExpectedCost(o.BaseMana, o.Power, (uint)s.ManaConversion, o.IgnoresManaConversion);
        return index;
    }

    internal interface IBook
    {
        SpellInfo? Available(uint id, uint mana);
    }

    private readonly record struct LiveBook(Supply Supply, Dictionary<uint, int>? Held) : IBook
    {
        public SpellInfo? Available(uint id, uint mana) =>
            Supply.State.Self.Spellbook.Knows(id) && !Supply.Refused.Contains(id) && Supply.Spells.TryGetValue(id, out var info)
            && mana >= Supply.Floor(info) && (Held is null || !LevelFloor.ShortOf(Held, info, out _, Supply.Account)) ? info : null;
    }

    // Price only levels the opener can send. Keep the live path allocation-free.
    internal static int VulnerabilityLevels<T>(in FightSnapshot s, FightPicker picker, in T book, uint lifeInitPlusRanks, double chance)
        where T : struct, IBook
    {
        var levels = 0;
        for (var level = 1; level <= s.DebuffLevel; level++)
        {
            if (picker.VulnerabilitySpell(in s, level) is { } row && book.Available(row.Id, s.Mana) is { } info
                && GearCasts.Chance((uint)s.LifeSkill, info.Power) >= chance
                && FightScenario.CastRange(info, lifeInitPlusRanks) >= s.Distance)
            {
                levels |= 1 << level;
            }
        }

        return levels;
    }

    /// <summary>
    /// Which Drain Health Other levels are offered now: known, paid for, the mana over the floor and the target in range; M6 14 drain resistance: none on a target whose kind lets no drain through
    /// (<see cref="FightSnapshot.TargetHealthDrainResistance"/> 0).
    /// </summary>
    internal static void OfferDrains(ref FightSnapshot s, FightPicker picker, PlayerQualities q, double clock,
        FightDrain drain, uint[] floors, MeasuredHeals heals, ManaOrderOptions mana, uint reserve, double chance, IReadOnlySet<uint>? refused = null)
    {
        s.ClearDrains();
        s.DrainTimings = heals;
        if (drain.Count == 0 || drain.AsideAt(clock) || s.TargetHealthDrainResistance is <= 0 || !q.TryGetSkill(MageTemplate.LifeMagic, out var lifeSkill))
        {
            return;
        }

        drain.Floors((uint)s.ManaConversion, mana, reserve, floors);
        var levels = drain.Levels;
        for (var i = 0; i < levels.Length; i++)
        {
            if (s.Mana < floors[i] || s.Distance > FightScenario.CastRange(levels[i].Info, lifeSkill.Init + lifeSkill.Ranks))
            {
                continue;
            }

            var info = levels[i].Info;
            var level = FightScenario.DrainLevelOf(info.Id);
            if (refused?.Contains(info.Id) != true && GearCasts.Chance((uint)s.LifeSkill, info.Power) >= chance)
            {
                picker.OfferDrain(ref s, level, info.Id);
            }
        }
    }

    /// <summary>Seeds the heal's seconds a health point from Drain Health Other VI's yield on this target at the current skill (cast, mana at the dance's rate, over the expected heal), until a drain or heal is measured.</summary>
    internal static void SeedHealRate(FightPicker picker, in FightSnapshot s)
    {
        var rates = picker.Rates;
        if (rates.HealthSamples > 0 || s.TargetMaxHealth <= 0 || FightDebuffs.Find(DebuffKind.DrainHealthOther, 6) is not { } drain)
        {
            return;
        }

        var drained = Math.Min(Math.Round(s.TargetMaxHealth * drain.Proportion), drain.TransferCap);
        var heal = Math.Round(drained * (1.0 - drain.LossPercent)) * FightDebuffs.Chance(s.LifeSkill, s.TargetMagicDefense);
        var mana = ManaConversionModel.ExpectedCost(drain.BaseMana, drain.Power, (uint)s.ManaConversion);
        rates.SeedHeal((s.DebuffCastSeconds + (mana * rates.SecondsPerMana)) / heal);
    }
}
