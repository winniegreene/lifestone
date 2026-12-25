using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Vitals;

/// <summary>How a character that casts nothing in the field gets its stamina back (<see cref="StaminaWays.Choose"/>).</summary>
public enum StaminaWay
{
    /// <summary>It has none now.</summary>
    None,

    /// <summary>Health to Stamina Self, and the heal that repays it.</summary>
    Spell,

    /// <summary>A rest on the ground.</summary>
    Rest,

    /// <summary>A drink or a stamina kit of the pack.</summary>
    Drink,
}

/// <summary>A level of Health to Stamina Self that he knows and has the components for.</summary>
/// <param name="Info">The spell.</param>
/// <param name="Row">What it takes and gives.</param>
/// <param name="Chance">The chance that a cast of it succeeds at his skill of now.</param>
/// <param name="Seconds">The seconds of a cast.</param>
public readonly record struct WindLevel(SpellInfo Info, TransferRow Row, double Chance, double Seconds);

/// <summary>What the choice of the level reads.</summary>
/// <param name="Health">His health now.</param>
/// <param name="Stamina">His stamina now.</param>
/// <param name="StaminaMax">The most he can have.</param>
/// <param name="Mana">The mana the spell may use: what the lines of his own that are due leave.</param>
/// <param name="Blow">The largest blow he may take: the spell leaves him more health than that.</param>
/// <param name="RestPerSecond">The stamina a second a rest gives him.</param>
/// <param name="HealSeconds">The seconds a point of health costs him to heal.</param>
/// <param name="HealStamina">The stamina that point costs him.</param>
/// <param name="HandSeconds">The seconds his hands take before the cast and after it; 0 with the caster in the hand.</param>
public readonly record struct WindInput(uint Health, uint Stamina, uint StaminaMax, double Mana, double Blow, double RestPerSecond, double HealSeconds, double HealStamina, double HandSeconds)
{
    /// <summary>True with creatures on him: there is no rest to spare then, and the fight heals him.</summary>
    public bool InFight { get; init; }

    /// <summary>The health he can heal at <see cref="HealSeconds"/> a point: his kits' uses and his mana give no more. What a cast takes over it comes back at <see cref="LyingSeconds"/>.</summary>
    public double Repays { get; init; } = double.PositiveInfinity;

    /// <summary>The seconds a point of health takes to come back while he lies.</summary>
    public double LyingSeconds { get; init; }
}

/// <summary>A level chosen, with what the next cast of it does when it succeeds.</summary>
/// <param name="Level">The level.</param>
/// <param name="Takes">The health it takes.</param>
/// <param name="Gives">The stamina it gives.</param>
/// <param name="Mana">The mana until one succeeds, on average.</param>
/// <param name="Seconds">The seconds until one succeeded and its health is healed, on average; in a fight without the heal.</param>
/// <param name="Saves">The seconds of rest it spares, less its own; in a fight the stamina it gives for each of its seconds.</param>
public readonly record struct WindPick(WindLevel Level, uint Takes, uint Gives, double Mana, double Seconds, double Saves);

/// <summary>
/// The one rule for his stamina, for the rest before a pull and for the vitals keeper on every walk: each way is priced by the seconds it costs him (docs/hazzard.md, "His stamina").
/// </summary>
public static class StaminaWays
{
    /// <summary>
    /// The way he takes. With nothing on him a way that spends no coin goes before a drink, and the spell before the rest where it spares him seconds. With something on him his hands are full, and a drink is the quickest.
    /// </summary>
    /// <param name="onHim">True while something may hit him.</param>
    /// <param name="spell">True when the spell can be cast now and pays (<see cref="Pick"/>).</param>
    /// <param name="rest">True when he may lie down here.</param>
    /// <param name="drink">True when the pack holds a drink or a kit for it.</param>
    public static StaminaWay Choose(bool onHim, bool spell, bool rest, bool drink) =>
        onHim ? drink ? StaminaWay.Drink : spell ? StaminaWay.Spell : StaminaWay.None
        : spell ? StaminaWay.Spell : rest ? StaminaWay.Rest : drink ? StaminaWay.Drink : StaminaWay.None;

    /// <summary>
    /// The level that spares the most seconds of rest for each point of mana, its chance counted: mana is what runs out over an hour of hunting, and seconds are what it buys. In a fight it is the one that gives the most stamina
    /// for each second without his shield. Null when none pays, with the reason.
    /// </summary>
    /// <param name="levels">The levels he can cast.</param>
    /// <param name="i">What is read of him.</param>
    /// <param name="why">Why there is none; empty when there is one.</param>
    public static WindPick? Pick(IReadOnlyList<WindLevel> levels, in WindInput i, out string why)
    {
        ArgumentNullException.ThrowIfNull(levels);
        WindPick? best = null;
        why = "he can cast no level of it";
        for (var n = 0; n < levels.Count; n++)
        {
            var level = levels[n];
            BuffStatMods.Transfer(level.Row, i.Health, i.StaminaMax - Math.Min(i.Stamina, i.StaminaMax), out var takes, out var gives);
            if (level.Chance <= 0 || gives == 0)
            {
                continue;
            }

            if (i.Health - (double)takes <= i.Blow)
            {
                why = best is null ? string.Create(CultureInfo.InvariantCulture, $"it would leave {i.Health - takes} health, and a blow here takes up to {i.Blow:0}") : why;
                continue;
            }

            if (level.Info.BaseMana > i.Mana)
            {
                why = best is null ? string.Create(CultureInfo.InvariantCulture, $"{level.Info.Name} takes {level.Info.BaseMana} mana, and {Math.Max(0, i.Mana):0} is free") : why;
                continue;
            }

            var mana = level.Info.BaseMana + (((1 / level.Chance) - 1) * ManaConversionModel.FizzleMana);
            var healed = Math.Min(takes, i.Repays);
            var seconds = i.HandSeconds + (level.Seconds / level.Chance) + (i.InFight ? 0 : (healed * i.HealSeconds) + (healed < takes ? (takes - healed) * i.LyingSeconds : 0));
            var rested = i.RestPerSecond > 0 ? (gives - (healed * i.HealStamina)) / i.RestPerSecond : double.PositiveInfinity;
            var pick = new WindPick(level, takes, gives, mana, seconds, i.InFight ? gives / seconds : rested - seconds);
            if (pick.Saves <= 0)
            {
                why = best is null ? string.Create(CultureInfo.InvariantCulture, $"{level.Info.Name} with its heal takes {seconds:0.0} s, and a rest gives as much stamina in {rested:0.0} s") : why;
            }
            else if (best is not { } other || (i.InFight ? pick.Saves > other.Saves : pick.Saves * other.Mana > other.Saves * pick.Mana))
            {
                (best, why) = (pick, string.Empty);
            }
        }

        return best;
    }
}
