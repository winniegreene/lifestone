using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What holds a due trip, with the numbers its sentence names, each read from the scenario's own clock.</summary>
/// <param name="Hold">What holds it.</param>
/// <param name="Length">The hold's own length in seconds (the stint, the sale's floor), or null.</param>
/// <param name="Left">The seconds left of it (the stint, the sale's floor, the buff bot's visit), or null when not known.</param>
/// <param name="Kills">The kills to make first (the trip loop's hold), or null when not known.</param>
internal readonly record struct PlainHold(TripHold Hold, double? Length = null, double? Left = null, long? Kills = null);

/// <summary>The HUD's up next and supplies sentences (docs/session.md section 212): each says what the deciding code judged, with the numbers read from the live state.</summary>
public static partial class AutopilotPlain
{
    /// <summary>Why she fights when a creature came at her in the middle of something else (a trip, a walk, her buffs): she goes back to it afterwards.</summary>
    public const string AttackedOnHerWay = "A creature attacked her, so she fights it off first.";

    /// <summary>Why she presses Lifestone Recall over and over: her mana is under its cost and she holds no Mana Potion.</summary>
    public const string RecallPressWhy = "Too little mana and no potion. Retrying Lifestone Recall.";

    /// <summary>The trip the trigger found due and did not call, and what holds it: <c>A trip to town is due: low on Prismatic Tapers (18 left). She waits for a break in the fight.</c></summary>
    /// <param name="verdict">The verdict the trip would carry.</param>
    /// <param name="hold">What holds it.</param>
    internal static string TripDue(in LogisticsVerdict verdict, in PlainHold hold)
    {
        var why = VerdictReason(verdict) ?? "To sell loot and restock.";
        var held = HoldWords(hold);
        return "A trip to town is due: " + Lower(why) + (held.Length > 0 ? " " + held : string.Empty);
    }

    /// <summary>What holds a due trip, as one sentence; empty for <see cref="TripHold.None"/>.</summary>
    /// <param name="hold">The hold.</param>
    internal static string HoldWords(in PlainHold hold) => hold.Hold switch
    {
        TripHold.Lull when hold.Left is > 0 and var wait => $"Waiting for a break in combat. Recall check in {PlainNumbers.Span(wait)}.",
        TripHold.Lull when hold.Left == 0 => "Still waiting for a break in combat or a chance to recall.",
        TripHold.Lull => "She waits for a break in the fight.",
        TripHold.Stint => hold.Length is { } stint
            ? $"She hunts at least {PlainNumbers.Span(stint)} between trips{Left(hold.Left)}."
            : "She needs more hunting time between trips.",
        TripHold.SaleFloor => hold.Length is { } floor
            ? $"She sells after hunting for {PlainNumbers.Span(floor)}{Left(hold.Left)}."
            : "She sells after hunting for a while.",
        TripHold.BotHour => hold.Left is > 0 and var bot ? $"She can combine it with the buff bot trip in {PlainNumbers.Span(bot)}." : "She can combine it with the buff bot trip.",
        TripHold.Loop => hold.Kills is { } kills
            ? string.Create(CultureInfo.InvariantCulture, $"Her last trips changed nothing: {kills:N0} more {(kills == 1 ? "kill" : "kills")} first.")
            : "Her last trips changed nothing, so she hunts on first.",
        TripHold.FocusAside => "Buying it failed before, so she tries again later.",
        _ => string.Empty,
    };

    private static string Left(double? seconds) => seconds is { } left ? $" ({PlainNumbers.Span(left)} left)" : string.Empty;

    /// <summary>Why the healing kits call a trip: <c>Healing kits nearly used up (9 uses left).</c></summary>
    /// <param name="uses">The uses left in all the kits held.</param>
    /// <param name="noDrink">True when no drink that heals is left beside them.</param>
    internal static string KitsLow(int uses, bool noDrink) =>
        uses > 0 ? string.Create(CultureInfo.InvariantCulture, $"Healing kits nearly used up ({uses:N0} {(uses == 1 ? "use" : "uses")} left).")
            : noDrink ? "Out of healing kits and health drinks." : "Out of healing kits.";

    /// <summary>What a character that heals with kits and drinks carries of one kind, in the supplies: <c>58 healing kit uses (town under 13).</c>, <c>Drinks for 120 stamina.</c></summary>
    /// <param name="kind">The kind.</param>
    /// <param name="amount">The uses of the kits, or what the drinks give back.</param>
    /// <param name="under">The uses under which a trip is due; 0: none.</param>
    internal static string RemedyHeld(Grounds.RemedyKind kind, long amount, int under) => kind switch
    {
        Grounds.RemedyKind.Kit => string.Create(CultureInfo.InvariantCulture, $"{amount:N0} healing kit {(amount == 1 ? "use" : "uses")}{(under > 0 ? string.Create(CultureInfo.InvariantCulture, $" (town under {under:N0})") : string.Empty)}."),
        Grounds.RemedyKind.Stamina => string.Create(CultureInfo.InvariantCulture, $"Drinks for {amount:N0} stamina."),
        _ => string.Create(CultureInfo.InvariantCulture, $"Drinks for {amount:N0} health."),
    };

    /// <summary>A stock line in the supplies: the count, the name and the rule it is judged by: <c>412 Prismatic Tapers (town under 25).</c>, <c>20 Mana Potions.</c></summary>
    /// <param name="o">The line as the trigger judged it.</param>
    internal static string StockHeld(in StockOutlook o)
    {
        var c = CultureInfo.InvariantCulture;
        var count = string.Create(c, $"{o.Held:N0} {(o.Held == 1 ? o.Line.Name : Plural(o.Line.Name))}");
        var rule = (o.Rule, o.Call) switch
        {
            (_, StockCall.HeldBack) => string.Create(c, $"needs {o.CoinWanted:N0} pyreals to restock"),
            (_, StockCall.WaitsForTrip) => "restock on next trip",
            (StockRule.FloorOnly, StockCall.AtFloor) => "too few to cast",
            (StockRule.FloorOnly, _) when o.Under > 0 => string.Create(c, $"skip spells below {o.Under:N0}"),
            (StockRule.PotionsOut or StockRule.DrinksCovered, _) => "sell on next visit",
            (StockRule.NotCast, _) => "no spell needs them yet",
            (StockRule.Carried, _) => "unavailable in her shops",
            (StockRule.Fills, _) => string.Create(c, $"hunt target {o.Keep:N0}"),
            (StockRule.SkipOnly, _) => o.OwnBuffs ? "only her own buffs use them" : "only buffs she can skip use them",
            (StockRule.Normal, _) when o.Under > 0 => string.Create(c, $"town under {o.Under:N0}"),
            _ => null,
        };
        return rule is null ? count + "." : $"{count} ({rule}).";
    }

    /// <summary>
    /// A supply bought in another town on her way out, in the supplies: the count, the name and what the stop's rule makes of it: <c>30 Mana Tinctures (Dryreach under 10).</c> Null for a ware the rule does
    /// not buy now (no spell burns it, the stamina dance covers it) when she holds none.
    /// </summary>
    /// <param name="v">The line as the stop's rule judges it now.</param>
    internal static string? TownStockHeld(TownStockVerdict v)
    {
        var c = CultureInfo.InvariantCulture;
        var count = string.Create(c, $"{v.Held:N0} {(v.Held == 1 ? v.Line.Name : Plural(v.Line.Name))}");
        var town = Place(v.Line.Town);
        var rule = v.Kind switch
        {
            TownStockKind.NotNeeded => null,
            TownStockKind.NotDue => string.Create(c, $"{town} under {v.Under:N0}"),
            TownStockKind.Due => string.Create(c, $"plans to buy {v.Count:N0} in {town} on the way out"),
            TownStockKind.Failed => $"last stop in {town} failed",
            _ when v.Token == "burden" => $"too heavy to restock in {town}",
            _ => $"not enough money to restock in {town}",
        };
        return rule is not null ? $"{count} ({rule})." : v.Held > 0 ? count + "." : null;
    }

    /// <summary>The supplies' pack line: <c>Pack 62% (town over 85%), 31 slots free.</c></summary>
    /// <param name="burden">The load (the <c>EncumbranceVal</c> quality).</param>
    /// <param name="capacity">The capacity, or 0 or less when not read.</param>
    /// <param name="linePercent">The load the burden trip fires over, in percent; 0 or less: none.</param>
    /// <param name="free">The main pack's free slots.</param>
    /// <param name="minFree">The fewest free slots before a trip; 0 or less: none.</param>
    internal static string PackLine(int burden, int capacity, int linePercent, int free, int minFree)
    {
        var c = CultureInfo.InvariantCulture;
        var slots = string.Create(c, $"{free:N0} {(free == 1 ? "slot" : "slots")} free{(minFree > 0 ? string.Create(c, $" (town under {minFree:N0})") : string.Empty)}");
        if (capacity <= 0)
        {
            return $"Pack: {slots}.";
        }

        // Rounded down, as the inventory panel's burden reads (gmUIElement_BurdenIndicator's text); over the trip's line it is rounded up, as the burden trip's own percent, so a load the trip is called for never reads at the line.
        var load = (long)Math.Max(0, burden) * 100;
        var percent = (int)(linePercent > 0 && load > (long)capacity * linePercent ? (load + capacity - 1) / capacity : load / capacity);
        return string.Create(c, $"Pack {percent}%{(linePercent > 0 ? string.Create(c, $" (town over {linePercent}%)") : string.Empty)}, {slots}.");
    }

    /// <summary>The trip budget includes trade notes at face value.</summary>
    internal static string Pyreals(long coin, long notes = 0) => notes > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{coin + notes:N0} pyreals ({notes:N0} in notes).")
        : string.Create(CultureInfo.InvariantCulture, $"{coin:N0} {(coin == 1 ? "pyreal" : "pyreals")}.");

    internal static string BotVisitIn(double seconds, double? buffLeft = null) => seconds > 0
        ? $"Buff bot trip due in {PlainNumbers.Span(seconds)}."
        : buffLeft is > 0 and var left ? $"Buff bot trip due. First buff expires in {PlainNumbers.Span(left)}."
        : "Buff bot trip due.";

    /// <summary>When the next buffs are due.</summary>
    /// <param name="seconds">The seconds left, 0 when they are due.</param>
    /// <param name="waits">True while they wait for a moment in which nothing can attack, as the casting takes the weapon out of the hands.</param>
    internal static string RebuffIn(double seconds, bool waits = false) => seconds > 0 ? $"Buff refresh due in {PlainNumbers.Span(seconds)}."
        : waits ? "Buff refresh due once nothing can attack her." : "Buff refresh due.";

    internal static string SaleTripIn(double seconds) => seconds > 0 ? $"Sale trip due in {PlainNumbers.Span(seconds)}." : "Sale trip due.";

    internal static string ForcedTripAfter(int after, int kills) => kills >= after
        ? "Kill goal reached. Town trip due."
        : string.Create(CultureInfo.InvariantCulture, $"Town trip after {after:N0} {(after == 1 ? "kill" : "kills")} ({kills:N0} so far).");

    /// <summary>Up next's move-on: <c>Leaves Crater Caves at level 42.</c></summary>
    /// <param name="place">The ground's name as a player says it.</param>
    /// <param name="level">The level she moves on at.</param>
    internal static string LeavesAt(string place, int level) => string.Create(CultureInfo.InvariantCulture, $"Leaves {place} at level {level}.");

    /// <summary>Up next's level stop: <c>Stops at level 80.</c></summary>
    /// <param name="level">The level.</param>
    internal static string StopsAtLevel(int level) => string.Create(CultureInfo.InvariantCulture, $"Stops at level {level}.");

    internal static string StopsIn(double seconds) => seconds > 0
        ? $"Time limit in {PlainNumbers.Span(seconds)}."
        : "Time is up. Stopping at the next safe point.";

    internal static string RebuffWhy(int due, double marginSeconds) => due == 1
        ? $"One buff had less than {PlainNumbers.Span(marginSeconds)} left."
        : string.Create(CultureInfo.InvariantCulture, $"{due} buffs had less than {PlainNumbers.Span(marginSeconds)} left.");

    /// <summary>Why a role that casts nothing in the field stops for its own buffs: <c>3 of her buffs are off or have less than 5m left, and she has the mana to cast.</c></summary>
    /// <param name="due">The lines a pass has to cast, or null when they were not counted.</param>
    /// <param name="stronger">Those of them that have more time left and that he can cast at a higher level.</param>
    /// <param name="marginSeconds">The time left a line is cast again at.</param>
    internal static string OwnRebuffWhy(int? due, int stronger, double marginSeconds)
    {
        var running = PlainNumbers.Span(marginSeconds);
        return (due - stronger, stronger) switch
        {
            (null, _) => "Some of her buffs are off or about to wear off, and she has the mana to cast.",
            (1, 0) => $"One of her buffs is off or has less than {running} left, and she has the mana to cast it.",
            (var off, 0) => string.Create(CultureInfo.InvariantCulture, $"{off} of her buffs are off or have less than {running} left, and she has the mana to cast."),
            (0, 1) => "She can cast one of her buffs at a higher level now, and she has the mana to cast it.",
            (0, _) => string.Create(CultureInfo.InvariantCulture, $"She can cast {stronger} of her buffs at a higher level now, and she has the mana to cast."),
            var (off, more) => string.Create(CultureInfo.InvariantCulture, $"{(off == 1 ? "One of her buffs is off or has" : $"{off} of her buffs are off or have")} less than {running} left, she can cast {(more == 1 ? "another" : $"{more} others")} at a higher level now, and she has the mana to cast."),
        };
    }

    /// <summary>Why she heals in place: <c>Her health fell to 38%.</c></summary>
    /// <param name="percent">Her health in percent when the fight stopped for it.</param>
    internal static string HealthFellTo(int percent) => string.Create(CultureInfo.InvariantCulture, $"Her health fell to {percent}%.");
}
