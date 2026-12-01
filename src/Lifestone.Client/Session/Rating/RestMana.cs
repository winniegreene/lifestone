using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>Her mana back at rest, between fights (docs/rating.md, "Her rest").</summary>
/// <param name="PerSecond">Her mana back a second: her regeneration and the presses.</param>
/// <param name="PressesPerSecond">The presses' part: the mana Stamina to Mana Self nets a second of the dance, every cast's cost paid; 0 when she holds none or none nets.</param>
/// <param name="Presses">The presses of the measured stretch.</param>
/// <param name="Revitalizes">The Revitalize Self casts of the measured stretch.</param>
public readonly record struct RestMana(double PerSecond, double PressesPerSecond, int Presses, int Revitalizes)
{
    /// <summary>
    /// The mana her presses net inside one fight: from a full stamina bar, the press that nets the most from the stamina she holds (<see cref="ManaOrder.BestNetLevel"/>) again and again until none nets,
    /// each at its cast chance and its mean cost after her Mana Conversion. No Revitalize Self and no regeneration: the fight's vitals policy sends neither (the simulator's fight plays none, and live her
    /// stamina and mana ran dry together: docs/rating.md section 8, "The session").
    /// </summary>
    public double PoolMana { get; init; }

    /// <summary>The seconds of the casts that give <see cref="PoolMana"/>.</summary>
    public double PoolSeconds { get; init; }

    /// <summary>The casts the pool is played over at the most. A bound of the sum: a press takes a share of the stamina held, so none nets long before it.</summary>
    private const int PoolCasts = 64;

    /// <summary>The casts played before the measure starts, so the stamina has settled from the full bar. A bound of the sum, not a game number: a press takes a share of the stamina held, so the start's part halves with each.</summary>
    private const int SettleCasts = 32;

    /// <summary>The casts measured. A bound of the sum, not a game number.</summary>
    private const int MeasuredCasts = 128;

    /// <summary>ACE's heartbeat of a vital, in seconds (Creature_Vitals.cs:102-236 @95ef426d): what she waits when no cast pays.</summary>
    private const double HeartbeatSeconds = 5;

    /// <summary>
    /// Her mana back a second at rest: her regeneration (mana takes no stance, Creature_Vitals.cs:102-236 @95ef426d) and the stamina dance played at its means from a full stamina bar, by the client's own rules:
    /// <list type="bullet">
    /// <item>Revitalize Self goes when the refill's rule sends it (<see cref="ManaOrder.RevitalizeLevelOf(ReadOnlySpan{RevitalizeLevel}, uint, uint, uint, uint, uint, out RefillFit)"/>: the best level, once its top roll
    /// fits the stamina she is missing). It restores its row's mean (<see cref="BuffStatMods.Revitalize"/>; ACE's uniform roll, <c>HandleCastSpell_Boost</c>, WorldObject_Magic.cs:474), cut at her maximum.</item>
    /// <item>Else the press that nets the most from the stamina held (<see cref="ManaOrder.BestNetLevel"/>), by ACE's transfer (<see cref="BuffStatMods.Transfer"/>, <c>HandleCastSpell_Transfer</c>).</item>
    /// <item>Each cast takes the server's seconds and the client loop's, goes at its cast chance, and costs its mean mana after her Mana Conversion, or a fizzle's (<see cref="ManaConversionModel.FizzleMana"/>).</item>
    /// <item>Her stamina regenerates through every cast. With no cast that pays she waits a heartbeat for it.</item>
    /// </list>
    /// The mana pool is taken as having room for every give, as the simulator's dance takes it (<c>Economy.BestDance</c>).
    /// </summary>
    public static RestMana Of(HerSheet her)
    {
        ArgumentNullException.ThrowIfNull(her);
        if (her.Presses.IsDefaultOrEmpty || her.StaminaMax == 0)
        {
            return new RestMana(her.ManaRegen, 0, 0, 0);
        }

        var pressFills = her.Presses;
        var boostFills = her.Revitalizes.IsDefault ? [] : her.Revitalizes;
        var presses = new DanceLevel[pressFills.Length];
        for (var i = 0; i < presses.Length; i++)
        {
            presses[i] = new DanceLevel(pressFills[i].Row.Id, pressFills[i].BaseMana, pressFills[i].Power, pressFills[i].Row);
        }

        var boosts = new RevitalizeLevel[boostFills.Length];
        for (var i = 0; i < boosts.Length; i++)
        {
            boosts[i] = new RevitalizeLevel(boostFills[i].Row.Id, boostFills[i].BaseMana, boostFills[i].Power);
        }

        double max = her.StaminaMax;
        var (stamina, mana, seconds) = (max, 0.0, 0.0);
        var (pressed, revitalized) = (0, 0);
        for (var cast = 0; cast < SettleCasts + MeasuredCasts; cast++)
        {
            if (cast == SettleCasts)
            {
                (mana, seconds, pressed, revitalized) = (0, 0, 0, 0);
            }

            var held = (uint)Math.Floor(stamina);
            double took;
            var refill = ManaOrder.RevitalizeLevelOf(boosts, uint.MaxValue, 0, held, her.StaminaMax, 0, out _);
            if (refill >= 0)
            {
                var level = boostFills[refill];
                var chance = Math.Min(1, level.Chance);
                stamina = Math.Min(max, stamina + (chance * (level.Row.Boost + (level.Row.Variance / 2.0))));
                mana -= Cost(level.BaseMana, level.Power, chance, her.ManaConversion);
                took = level.Seconds + her.LoopSeconds;
                revitalized++;
            }
            else if (ManaOrder.BestNetLevel(presses, held, uint.MaxValue, her.ManaConversion, ManaConversionModel.DefaultTryChance, out var net) is >= 0 and var press && net > 0)
            {
                var level = pressFills[press];
                var chance = Math.Min(1, level.Chance);
                BuffStatMods.Transfer(level.Row, held, uint.MaxValue, out var taken, out var given);
                stamina -= chance * taken;
                mana += (chance * given) - Cost(level.BaseMana, level.Power, chance, her.ManaConversion);
                took = level.Seconds + her.LoopSeconds;
                pressed++;
            }
            else if (her.StaminaRegen > 0 && stamina < max)
            {
                took = HeartbeatSeconds;
            }
            else
            {
                // nothing pays and nothing fills the bar: the dance has run out, and what it gave on the way is no rate
                (mana, seconds, pressed, revitalized) = (0, 0, 0, 0);
                break;
            }

            stamina = Math.Min(max, stamina + (her.StaminaRegen * took));
            seconds += took;
        }

        // ---- the pool of one fight: the stamina bar pressed down until no press nets
        var (held0, poolMana, poolSeconds) = (max, 0.0, 0.0);
        for (var cast = 0; cast < PoolCasts; cast++)
        {
            var held = (uint)Math.Floor(held0);
            if (ManaOrder.BestNetLevel(presses, held, uint.MaxValue, her.ManaConversion, ManaConversionModel.DefaultTryChance, out var net) is not (>= 0 and var press) || net <= 0)
            {
                break;
            }

            var level = pressFills[press];
            var chance = Math.Min(1, level.Chance);
            BuffStatMods.Transfer(level.Row, held, uint.MaxValue, out var taken, out var given);
            var gain = (chance * given) - Cost(level.BaseMana, level.Power, chance, her.ManaConversion);
            if (gain <= 0 || taken == 0)
            {
                break;
            }

            (held0, poolMana, poolSeconds) = (held0 - (chance * taken), poolMana + gain, poolSeconds + level.Seconds + her.LoopSeconds);
        }

        var rate = seconds > 0 ? Math.Max(0, mana / seconds) : 0;
        return new RestMana(her.ManaRegen + rate, rate, pressed, revitalized) { PoolMana = poolMana, PoolSeconds = poolSeconds };
    }

    /// <summary>A cast's mean mana at its chance: her Mana Conversion's mean when it is made, a fizzle's 5 when it is not (ACE <c>Player_Magic.cs</c> 566-572).</summary>
    private static double Cost(uint baseMana, uint power, double chance, uint manaConversion) =>
        (chance * ManaConversionModel.ExpectedCost(baseMana, power, manaConversion)) + ((1 - chance) * ManaConversionModel.FizzleMana);
}
