using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// What she holds as a fight of a session on a ground starts (docs/rating.md, "A session on a ground"). Between two pulls her fight rests and heals her to the pull's lines and no further
/// (<c>FightScenario.PolicyPullRule</c>: <see cref="VitalsPolicy.Lines"/>, <see cref="VitalsLines.PullMana"/> and <see cref="VitalsLines.PullHealth"/>), so on a ground that keeps pulling every fight starts at
/// those lines, not at full bars; the seconds a ground leaves her idle before a pull lift her from them by her regeneration alone (<see cref="AfterIdle"/>). No game number of its own.
/// </summary>
public static class SessionStart
{
    /// <summary>What a session's balance still leaves out (docs/rating.md section 8, "Where her mana went").</summary>
    public const string LowBarTodo = "TODO(rating-session-low-bar): her dance at a mana bar too low for its best levels is rated at those levels";

    /// <summary>What a walk in leaves out on the safe side (docs/rating.md section 8, "The idle and the upkeep").</summary>
    public const string EntryTodo = "TODO(rating-session-entry): she enters a dungeon from the entry's recharge, above the pull's lines; the first pack of her walk in is rated at the lines";

    /// <summary>
    /// Her bars at a pull that the ground left her <paramref name="idleSeconds"/> to wait for: the pull's lines (<see cref="AtPullLines"/>) and what those seconds give her above them. Her rest goes to
    /// the lines and no further (<c>FightScenario.PolicyPullRule</c>: <c>ToFloors</c>), so above them she has her regeneration alone, as the sheet holds it (a fight's stance): her mana's less her
    /// buffs' upkeep (<see cref="HerSheet.ManaNetRegen"/>), her health's, and her stamina's from a bar her presses emptied. Never above full bars, never under the lines.
    /// </summary>
    public static FightStart AfterIdle(HerSheet her, ReadOnlySpan<GroupMember> pack, double retreatShare, double idleSeconds)
    {
        var lines = AtPullLines(her, pack, retreatShare);
        if (!(idleSeconds > 0) || lines.StaminaShare >= 1)
        {
            return lines; // no idle, or no pack that fights: the lines as they are
        }

        return new FightStart(
            Math.Min(her.HealthMax, lines.Health + (Math.Max(0, her.HealthRegen) * idleSeconds)),
            Math.Min(her.ManaMax, lines.Mana + (Math.Max(0, her.ManaNetRegen) * idleSeconds)),
            retreatShare)
        {
            StaminaShare = her.StaminaMax > 0 ? Math.Min(1, lines.StaminaShare + (Math.Max(0, her.StaminaRegen) * idleSeconds / her.StaminaMax)) : 0,
        };
    }

    /// <summary>
    /// Her bars at the pull's lines for a shot at one of <paramref name="pack"/>, with no retreat line: the least of the lines over the kinds she may shoot first. The facts are filled as the fight fills
    /// them at rest (<c>FightScenario.TryPolicyFacts</c>): nothing on her, no damage measured, the emergency's line at its floor, the target and the fullest creature fresh.
    /// </summary>
    public static FightStart AtPullLines(HerSheet her, ReadOnlySpan<GroupMember> pack, double retreatShare)
    {
        ArgumentNullException.ThrowIfNull(her);
        var (mana, health, any) = ((double)her.ManaMax, (double)her.HealthMax, false);
        foreach (var m in pack)
        {
            if (m.Count <= 0 || m.Kind?.Defence.Attackable == false || !m.Rating.Rated)
            {
                continue;
            }

            if (her.Swing is { } his)
            {
                return his.AtPull(her, retreatShare); // his lines are his rest's and his heal's, whatever he pulls
            }

            var lines = Lines(her, in m);
            (mana, health, any) = (Math.Min(mana, lines.PullMana), Math.Min(health, lines.PullHealth), true);
        }

        // the pull's rule holds her to no stamina line (FightScenario.PolicyPullRule: StaminaPercent 0), so none is counted on: a session that keeps pulling ends with the bar pressed down
        return any ? new FightStart(health, mana, retreatShare) { StaminaShare = 0 } : FightStart.Full(her, retreatShare);
    }

    /// <summary>The vitals policy's lines for a pull at one of <paramref name="target"/>'s kind, on the ladder's rules (<see cref="LadderLoader.WarMage"/>).</summary>
    public static VitalsLines Lines(HerSheet her, in GroupMember target)
    {
        ArgumentNullException.ThrowIfNull(her);
        var best = target.Rating.Best;
        var rules = LadderLoader.WarMage.VitalsPolicy;
        var drains = her.HealthDrains.IsDefault ? [] : her.HealthDrains;
        var offered = new FillLevel[Math.Min(drains.Length, FightDrain.MaxLevels)];
        var resist = target.Kind is { } kind && target.Rating.Health > 0 ? Math.Clamp(DrainResist.Of(kind.Wcid), 0, 1) : 0;
        var lands = resist > 0 ? ResistRoll.LandChance(her.LifeMagic, (uint)Math.Max(0, Math.Round((target.Kind!.Defence.MagicDefence ?? 0) + Math.Max(0, target.Magic.MagicDefenceAdd)))) : 0;
        for (var l = 0; l < offered.Length; l++)
        {
            offered[l] = drains[l] with { Index = l, Lands = lands, DrainMod = (float)resist };
        }

        var bolt = best.Bolt.CastSeconds + her.LoopSeconds;
        var factor = (uint)best.Bolt.Element < (uint)her.Elemental.Length ? her.Elemental[best.Bolt.Element] * best.Resist * her.DamageRating : 0;
        var facts = new VitalsPolicyFacts
        {
            Health = her.HealthMax,
            HealthMax = her.HealthMax,
            Stamina = her.StaminaMax,
            StaminaMax = her.StaminaMax,
            Mana = her.ManaMax,
            ManaMax = her.ManaMax,
            ManaConversion = her.ManaConversion,
            HealthRegen = her.HealthRegen,
            StaminaRegen = her.StaminaRegen,
            ManaRegen = her.ManaRegen,
            BoltLevel = best.Bolt.Level,
            BoltBaseMana = best.Bolt.BaseMana,
            BoltPower = best.Bolt.Power,
            BoltSeconds = bolt,
            BoltMeanDamage = best.MeanHit,
            BoltSpread = Math.Max(0, best.Bolt.MaxDamage - best.Bolt.MinDamage) * factor,
            BoltLandChance = best.LandChance * best.CastChance,
            KillHealth = target.Rating.Health,
            TargetHealth = target.Rating.Health,
            FullestHealth = resist > 0 ? target.Rating.Health : 0,
            EmergencyLine = FightEmergency.Line(0, her.Heal.CastSeconds + her.LoopSeconds, her.HealthMax, FightOptions.DefaultEmergencyFloorPercent, FightOptions.DefaultEmergencyMarginPercent, FightOptions.DefaultEmergencySafePercent),
            Presses = her.Presses.IsDefault ? default : her.Presses.AsMemory(),
            HealthDrains = offered,
            Revitalizes = her.Revitalizes.IsDefault ? default : her.Revitalizes.AsMemory(),
        };
        var budget = VitalsPolicy.Budget(in facts, rules);
        return VitalsPolicy.Lines(in facts, in budget, rules);
    }

    /// <summary>
    /// The seconds of presses a fight takes to get <paramref name="shortMana"/> more mana with <paramref name="perSecond"/> health a second on her, or infinity when her presses do not give it
    /// (docs/rating.md, "Her mana in a fight"). First the stamina bar she holds: the pool of one bar (<see cref="RestMana.PoolMana"/> over <see cref="RestMana.PoolSeconds"/>, at her own cast chances
    /// and Mana Conversion), less the <paramref name="alreadyPressed"/> seconds of it this fight has used, at the share <paramref name="staminaShare"/> of the bar she starts with. Past the bar, the dance
    /// at its rate (<see cref="RestMana.PressesPerSecond"/>) when it casts Revitalize Self: the fight's vitals policy casts it for the press after it (<see cref="VitalsPolicy.RevitalizeFeedsWhy"/>), as
    /// the simulator's fight plays it. No kill comes nearer while she presses, so what the group takes in those seconds is health her heals must give back, at <paramref name="healManaPerHealth"/> mana a
    /// point net of what they take while she heals.
    /// </summary>
    public static double PressSeconds(HerSheet her, double shortMana, double perSecond, double healManaPerHealth, double alreadyPressed = 0, double staminaShare = 1)
    {
        ArgumentNullException.ThrowIfNull(her);
        if (!(shortMana > 0))
        {
            return 0;
        }

        var pool = her.Rest;
        var healing = Math.Max(0, perSecond) * Math.Max(0, healManaPerHealth);
        var (seconds, left) = (0.0, shortMana);
        var bar = pool.PoolMana > 0 && pool.PoolSeconds > 0 ? Math.Max(0, (pool.PoolSeconds * Math.Clamp(staminaShare, 0, 1)) - Math.Max(0, alreadyPressed)) : 0;
        var barNet = bar > 0 ? (pool.PoolMana / pool.PoolSeconds) - healing : 0;
        if (barNet > 0)
        {
            if (left / barNet <= bar)
            {
                return left / barNet;
            }

            (seconds, left) = (bar, left - (bar * barNet));
        }

        var danceNet = pool.Revitalizes > 0 ? pool.PressesPerSecond - healing : 0;
        return danceNet > 0 ? seconds + (left / danceNet) : double.PositiveInfinity;
    }

    /// <summary>One press's seconds: the longest cast of the levels her rest presses, her client's loop in; 0 when she holds none.</summary>
    public static double PressCastSeconds(HerSheet her)
    {
        ArgumentNullException.ThrowIfNull(her);
        var seconds = 0.0;
        if (!her.Presses.IsDefaultOrEmpty)
        {
            foreach (var p in her.Presses)
            {
                seconds = Math.Max(seconds, p.Seconds + her.LoopSeconds);
            }
        }

        return seconds;
    }
}
