using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Vitals;

/// <summary>Whether the way out presses Lifestone Recall again and again when her mana is under its cost and no mana drink is held (<c>recall_dance</c> in her settings file; the key keeps its name).</summary>
public enum RecallDanceMode
{
    /// <summary>Not asked: with no drink held she fights on, as before.</summary>
    Off,

    /// <summary>The press is logged as what she would do, and she fights on as before.</summary>
    Report,

    /// <summary>She leaves the fight and presses Lifestone Recall until a cast starts (<see cref="ManaWayOut.RecallPressSeconds"/>); the default (the owner, 2026-12-09).</summary>
    On,
}

/// <summary>Which way out applies to her now (<see cref="ManaWayOut.RuleOf"/>).</summary>
public enum RecallRule
{
    /// <summary>The rule carries Mana Potions and a mana drink is held: short of the recall's mana she drinks, then casts.</summary>
    Potion,

    /// <summary>No mana drink is held, or the rule carries none: she casts the recall and recasts it on a fizzle or a refusal until it lands, bounded.</summary>
    Pound,
}

/// <summary>The way out's next move for the recall's mana (<see cref="ManaWayOut.ForRecall"/>).</summary>
public enum RecallMana
{
    /// <summary>Cast the recall now.</summary>
    Cast,

    /// <summary>Drink a mana drink first, check the mana rose, then ask again.</summary>
    Drink,

    /// <summary>The potion rule, the mana short and no drink held: the caller's old order.</summary>
    Short,
}

/// <summary>
/// The way out's one owner (docs/session.md section 112). There is no mana reserve (the owner, 2026-11-24, confirmed by M6 R4; docs/autopilot-rules.md, "The way out has no mana reserve"): the way out is the recall itself, by
/// <see cref="RuleOf"/> (the potion rule or the pound rule; there is no mana reserve and no kept potion), <see cref="ForRecall"/> and <see cref="RecallCastRules"/>.
/// </summary>
public static class ManaWayOut
{
    /// <summary>The seconds of the incoming hits her health must outlast for the fire dance to go on: a recall's cast and a potion or two.</summary>
    /// <remarks>Five, not the ten of its first day (the owner, 2026-11-11: with armour on and the bot's buffs she should never need to flee unless a mistake was made): the recall's own cast and one hit more. Longer, and she left fights she would have won.</remarks>
    public const double LosingSeconds = 5;

    /// <summary>True when the incoming hits would kill her within <see cref="LosingSeconds"/> with no heal.</summary>
    /// <param name="health">Her health.</param>
    /// <param name="incomingPerSecond">The hits of the last seconds, a second.</param>
    public static bool IsLosing(uint health, double incomingPerSecond) => incomingPerSecond > 0 && incomingPerSecond * LosingSeconds >= health;

    /// <summary>
    /// The wait after a refused press of the way out's recall before the next one, in seconds: 3 to 4 presses a second (the owner, 2026-12-09). ACE refuses a cast whose rolled cost is over the mana held and takes nothing
    /// (<c>Player.CalculateManaUsage</c>, <c>Player_Magic.cs</c>), and the cost is rolled again each try (<c>Creature.CalculateManaUsage</c>, <c>Creature_Magic.cs</c>: two Mana Conversion checks and a luck roll), so each press may land.
    /// </summary>
    public const double RecallPressSeconds = 0.25;

    /// <summary>The seconds after a recall's cast started that the way out waits for the teleport before it asks again (Lifestone's own bound, over a cast's length and the portal).</summary>
    public const double RecallPressLandSeconds = 10;

    /// <summary>One summary line of the presses for this many presses (the first press and the last result are logged besides).</summary>
    public const int RecallPressLogEvery = 20;

    /// <summary>The token of the way out's log lines.</summary>
    public const string RecallTag = "way-out-recall";

    [ThreadStatic]
    private static List<uint>? _held;

    /// <summary>
    /// Which way out applies now: <see cref="RecallRule.Potion"/> while the rule carries Mana Potions (<see cref="ManaPotionRule.Carries(GameState)"/>) and a mana drink is held, so one may be drunk for the recall's mana; else
    /// <see cref="RecallRule.Pound"/>. There is no reserve: the potions are the ordinary drinks.
    /// </summary>
    /// <param name="state">The read model.</param>
    public static RecallRule RuleOf(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return ManaPotionRule.Carries(state) && ManaDrinks.FindForRecall(state, _held ??= [], out _, out _, out _) ? RecallRule.Potion : RecallRule.Pound;
    }

    /// <summary>
    /// What Lifestone Recall needs on the way out: the cast's ceiling (<see cref="GearCasts.ManaCeiling"/>, its base mana before Mana Conversion lowers it), or the recall station's own start share of her maximum
    /// (<see cref="MinManaPercent"/>) when that is more. Every path that casts the recall for a way out reads it here.
    /// </summary>
    /// <param name="recall">Lifestone Recall's row.</param>
    /// <param name="manaMax">Her maximum mana (0: unread, the cast alone).</param>
    public static uint RecallNeed(SpellInfo recall, uint manaMax)
    {
        ArgumentNullException.ThrowIfNull(recall);
        return Math.Max(GearCasts.ManaCeiling(recall, 0), (uint)Math.Ceiling(MinManaPercent * manaMax / 100));
    }

    /// <summary>The least mana share, in percent, the recall station and the travel and housing stations start at; <see cref="RecallNeed"/> reads it.</summary>
    public const double MinManaPercent = 20;

    /// <summary>The seconds a travel cast waits for the mana its spell costs (the station's share is under the cost of a 185-mana climber's 50-mana recall or tie).</summary>
    public const double SpellManaSeconds = 120;

    /// <summary>The limit on the corpse recall's wait for the mana its cast needs, in seconds (Lifestone's own; the buff cycle's mana wait is 180 s too). The respawned mage's mana is spent by the rebuff (live: 1 of 415).</summary>
    public const double RecallManaSeconds = 180;

    /// <summary>
    /// Whether Lifestone Recall can be paid now, and why, each condition by its name (the same checks for the urgent recall and the retreat's, with the station's own mana need). An unread mana is no payment.
    /// </summary>
    /// <param name="known">The book holds it.</param>
    /// <param name="unavailable">It was refused for components this run (<see cref="JourneyFacts.LifestoneRecallUnavailable"/>).</param>
    /// <param name="tied">The lifestone tie: false is known untied, null unknown.</param>
    /// <param name="shortOf">The component the pack is short of, or null.</param>
    /// <param name="manaRead">The mana was read.</param>
    /// <param name="mana">The mana held.</param>
    /// <param name="cost">The mana the cast and the station need.</param>
    public static (bool Payable, string Why) RecallPayable(bool known, bool unavailable, bool? tied, string? shortOf, bool manaRead, uint mana, uint cost)
    {
        var c = CultureInfo.InvariantCulture;
        return !known ? (false, "not in the book")
            : unavailable ? (false, "refused for components this run")
            : tied == false ? (false, "the lifestone tie is known false")
            : shortOf is not null ? (false, "the pack is short: " + shortOf)
            : !manaRead ? (false, "the mana is unread")
            : mana < cost ? (false, string.Create(c, $"mana {mana} under {cost}"))
            : (true, string.Create(c, $"mana {mana} of {cost} needed, the components held"));
    }

    /// <summary>
    /// The pound rule's bound on the recall's tries (fizzles and refusals for mana together): the fizzles her mana pays. ACE takes <see cref="ManaConversionModel.FizzleMana"/> for a fizzle and nothing for a cast whose rolled cost is
    /// over the mana held (<c>Player.CalculateManaUsage</c>, <c>Player_Magic.cs</c> 566-583 @95ef426d), so a run of tries ends once her mana is spent on fizzles; at least one try.
    /// </summary>
    /// <param name="mana">The mana held when the recall begins.</param>
    public static int PoundTries(uint mana) => (int)Math.Max(1, mana / ManaConversionModel.FizzleMana);

    /// <summary>
    /// The way out's next move for the recall's mana: <see cref="RecallMana.Cast"/> when the mana pays <paramref name="need"/> or the pound rule applies (she casts and recasts); under the potion rule with the mana short,
    /// <see cref="RecallMana.Drink"/> while a mana drink is held, else <see cref="RecallMana.Short"/> (she does what she can: the caller's old order).
    /// </summary>
    /// <param name="rule">The rule that applies.</param>
    /// <param name="mana">The mana held.</param>
    /// <param name="need">What the recall needs (<see cref="RecallNeed"/>).</param>
    /// <param name="drinkHeld">A mana drink is held, the kept potion included.</param>
    public static RecallMana ForRecall(RecallRule rule, uint mana, uint need, bool drinkHeld) =>
        rule == RecallRule.Pound || mana >= need ? RecallMana.Cast : drinkHeld ? RecallMana.Drink : RecallMana.Short;

    /// <summary>
    /// The way out's next move before the recall station starts: <see cref="RecallMana.Cast"/> when the mana pays its start share <paramref name="need"/> (<see cref="RecallNeed"/>), else <see cref="RecallMana.Drink"/> while she has
    /// something to pay with, else <see cref="RecallMana.Short"/>. The station's share holds under both rules: under it the station does not start, so the pound rule's recasts never begin.
    /// </summary>
    /// <param name="mana">The mana held.</param>
    /// <param name="need">The station's start share.</param>
    /// <param name="drinkHeld">A mana drink is held.</param>
    public static RecallMana ForStart(uint mana, uint need, bool drinkHeld) => mana >= need ? RecallMana.Cast : drinkHeld ? RecallMana.Drink : RecallMana.Short;

    /// <summary>
    /// The cast rules of every Lifestone Recall cast: the travel rules' <see cref="RecallHome.MaxFizzles"/> under the potion rule; under the pound rule, recast on a fizzle and on a refusal for mana up to <see cref="PoundTries"/>.
    /// A busy refusal (0x001D) is absorbed <paramref name="maxBusy"/> times: the recall station and the retreat retry it themselves (<see cref="RecallHome.BusyRetries"/>) and pass none; a script leg's cast has no retry of its own.
    /// </summary>
    /// <param name="rule">The rule that applies.</param>
    /// <param name="mana">The mana held when the recall begins.</param>
    /// <param name="maxBusy">The busy refusals the cast waits out and sends again.</param>
    public static CastRules RecallCastRules(RecallRule rule, uint mana, int maxBusy = 0) => rule == RecallRule.Pound
        ? CastRules.Travel(PoundTries(mana)).WithManaTries(PoundTries(mana)) with { MaxBusy = maxBusy, Name = "Pound" }
        : CastRules.Travel(RecallHome.MaxFizzles) with { MaxBusy = maxBusy };
}
