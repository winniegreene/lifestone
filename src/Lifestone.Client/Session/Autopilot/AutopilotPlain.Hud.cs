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
    /// <summary>Up next's supply sentence when no line is near the count it is judged against.</summary>
    public const string Stocked = "Her supplies are stocked.";

    /// <summary>Why she fights when a creature came at her in the middle of something else (a trip, a walk, her buffs): she goes back to it afterwards.</summary>
    public const string AttackedOnHerWay = "A creature attacked her, so she fights it off first.";

    /// <summary>Up next's and the supplies' sentence while the pack is not counted yet.</summary>
    public const string Counting = "Still counting her supplies.";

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
        TripHold.Lull => "She waits for a break in the fight.",
        TripHold.Stint => hold.Length is { } stint
            ? $"She hunts at least {PlainNumbers.Span(stint)} between trips{Left(hold.Left)}."
            : "She hunts a while between trips first.",
        TripHold.SaleFloor => hold.Length is { } floor
            ? $"A trip to sell waits until she has hunted {PlainNumbers.Span(floor)}{Left(hold.Left)}."
            : "A trip to sell waits until she has hunted a while.",
        TripHold.BotHour => hold.Left is { } bot ? $"It waits for the buff bot visit (in {PlainNumbers.Span(bot)})." : "It waits for the buff bot visit.",
        TripHold.Loop => hold.Kills is { } kills
            ? string.Create(CultureInfo.InvariantCulture, $"Her last trips changed nothing: {kills:N0} more {(kills == 1 ? "kill" : "kills")} first.")
            : "Her last trips changed nothing, so she hunts on first.",
        TripHold.FocusAside => "Buying it failed before, so she tries again later.",
        _ => string.Empty,
    };

    private static string Left(double? seconds) => seconds is { } left ? $" ({PlainNumbers.Span(left)} left)" : string.Empty;

    /// <summary>Up next's sentence for the stock line the HUD names, in the words its rule and the trigger's call need.</summary>
    /// <param name="o">The line as the trigger judged it.</param>
    internal static string StockNext(in StockOutlook o)
    {
        var c = CultureInfo.InvariantCulture;
        var name = o.Line.Name;
        var many = Plural(name);
        return o.Call switch
        {
            StockCall.Due => o.Rule switch
            {
                StockRule.Fills => string.Create(c, $"Topping up her {many} for her hunt ({o.Held:N0} of {o.Keep:N0}): a trip to town is due."),
                StockRule.KeptForRecall => string.Create(c, $"Short of the {Kept(o.Under, name)} kept for her recall ({o.Held:N0} held): a trip to town is due."),
                _ => string.Create(c, $"Low on {many} ({o.Held:N0} left): a trip to town is due."),
            },
            StockCall.HeldBack => string.Create(c, $"{many} are low ({o.Held:N0} left): the trip waits until she has {o.CoinWanted:N0} pyreals."),
            StockCall.WaitsForTrip => string.Create(c, $"{many} are low ({o.Held:N0} left): bought on her next trip."),
            _ => o.Rule switch
            {
                StockRule.Fills => string.Create(c, $"Her {many} are topped up for her hunt ({o.Held:N0} held)."),
                StockRule.KeptForRecall when o.Held <= o.Under =>
                    string.Create(c, $"Back to town if she uses {(o.Under == 1 ? "the" : "one of the")} {Kept(o.Under, name)} kept for her recall ({o.Held:N0} held)."),
                StockRule.KeptForRecall => string.Create(c, $"Back to town when {many} drop under {o.Under:N0} ({o.Held:N0} left): she keeps {o.Under:N0} for her recall."),
                _ => string.Create(c, $"Back to town when {many} drop under {o.Under:N0} ({o.Held:N0} left)."),
            },
        };
    }

    private static string Kept(int count, string name) => count == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{count:N0} {Plural(name)}");

    /// <summary>A stock line in the supplies: the count, the name and the rule it is judged by: <c>412 Prismatic Tapers (town under 25).</c>, <c>1 Mana Potion (kept for her recall).</c></summary>
    /// <param name="o">The line as the trigger judged it.</param>
    internal static string StockHeld(in StockOutlook o)
    {
        var c = CultureInfo.InvariantCulture;
        var count = string.Create(c, $"{o.Held:N0} {(o.Held == 1 ? o.Line.Name : Plural(o.Line.Name))}");
        var rule = (o.Rule, o.Call) switch
        {
            (_, StockCall.HeldBack) => string.Create(c, $"low: waits for {o.CoinWanted:N0} pyreals"),
            (_, StockCall.WaitsForTrip) => "low: bought on her next trip",
            (StockRule.FloorOnly, StockCall.AtFloor) => "too few: the spells that use them are put away",
            (StockRule.FloorOnly, _) when o.Under > 0 => string.Create(c, $"the spells that use them are put away under {o.Under:N0}"),
            (StockRule.Carried, _) => "no shop she visits sells them",
            (StockRule.KeptForRecall, _) => "kept for her recall",
            (StockRule.Fills, _) => string.Create(c, $"topped up to {o.Keep:N0} for her hunt"),
            (StockRule.SkipOnly, _) => "only buffs she can skip use them",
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
            TownStockKind.Due when v.Token == "due" => $"low: bought in {town} when she next heads out",
            TownStockKind.Due => $"topped up in {town} when she next heads out",
            _ => "low: " + TownStockWaits(v, town),
        };
        return rule is not null ? $"{count} ({rule})." : v.Held > 0 ? count + "." : null;
    }

    /// <summary>Up next's sentence for a supply of another town that is low: <c>Mana Tinctures are low (0 left): bought in Dryreach when she next heads out.</c></summary>
    /// <param name="v">A line the stop's rule finds under its trip line.</param>
    internal static string TownStockNext(TownStockVerdict v)
    {
        var town = Place(v.Line.Town);
        var then = v.Kind == TownStockKind.Due ? $"bought in {town} when she next heads out" : TownStockWaits(v, town);
        return string.Create(CultureInfo.InvariantCulture, $"{Plural(v.Line.Name)} are low ({v.Held:N0} left): {then}.");
    }

    /// <summary>Why a low supply of another town is not bought at the next stop: the purse, the load, or a stop that failed.</summary>
    private static string TownStockWaits(TownStockVerdict v, string town) => v.Kind == TownStockKind.Failed
        ? $"the stop in {town} failed, so she tries again later"
        : v.Token == "burden" ? "her pack is too heavy to buy them" : $"she cannot pay for them in {town} yet";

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

    /// <summary>The supplies' purse line: <c>48,210 pyreals.</c></summary>
    /// <param name="coin">The pyreals she carries.</param>
    internal static string Pyreals(long coin) => string.Create(CultureInfo.InvariantCulture, $"{coin:N0} {(coin == 1 ? "pyreal" : "pyreals")}.");

    /// <summary>The supplies' one line for the potions the stamina dance covers (<see cref="StockRule.DrinksCovered"/>): none is bought, and those held are sold.</summary>
    /// <param name="keptOne">True when a Mana Potion is kept for her recall all the same.</param>
    internal static string DrinksCovered(bool keptOne) => keptOne ? "Her spells refill her mana, so she buys no other potions." : "Her spells refill her mana, so she buys no potions.";

    /// <summary>Up next's buff bot timer: <c>Buff bot visit in 9m.</c></summary>
    /// <param name="seconds">The seconds until the visit is wanted.</param>
    internal static string BotVisitIn(double seconds) => $"Buff bot visit in {PlainNumbers.Span(seconds)}.";

    /// <summary>Up next's rebuff timer: <c>Recasts her buffs in 14m.</c></summary>
    /// <param name="seconds">The seconds until a buff comes under the re-buff margin.</param>
    internal static string RebuffIn(double seconds) => $"Recasts her buffs in {PlainNumbers.Span(seconds)}.";

    /// <summary>Up next's hour timer: <c>A trip to sell in 23m.</c></summary>
    /// <param name="seconds">The seconds of fighting left before the hour's trip.</param>
    internal static string SaleTripIn(double seconds) => $"A trip to sell in {PlainNumbers.Span(seconds)}.";

    /// <summary>Up next's forced trip: <c>Back to town after 5 kills (3 so far).</c></summary>
    /// <param name="after">The kills the option sets.</param>
    /// <param name="kills">The kills so far.</param>
    internal static string ForcedTripAfter(int after, int kills) => string.Create(CultureInfo.InvariantCulture, $"Back to town after {after} kills ({kills} so far).");

    /// <summary>Up next's move-on: <c>Leaves Crater Caves at level 42.</c></summary>
    /// <param name="place">The ground's name as a player says it.</param>
    /// <param name="level">The level she moves on at.</param>
    internal static string LeavesAt(string place, int level) => string.Create(CultureInfo.InvariantCulture, $"Leaves {place} at level {level}.");

    /// <summary>Up next's level stop: <c>Stops at level 80.</c></summary>
    /// <param name="level">The level.</param>
    internal static string StopsAtLevel(int level) => string.Create(CultureInfo.InvariantCulture, $"Stops at level {level}.");

    /// <summary>Up next's time stop: <c>Stops in 12m.</c></summary>
    /// <param name="seconds">The seconds left.</param>
    internal static string StopsIn(double seconds) => $"Stops in {PlainNumbers.Span(seconds)}.";

    /// <summary>Why she recasts her buffs in the fight's upkeep: <c>3 of her buffs had under 5m left.</c></summary>
    /// <param name="due">The buff lines under the margin.</param>
    /// <param name="marginSeconds">The re-buff margin in seconds.</param>
    internal static string RebuffWhy(int due, double marginSeconds) => due == 1
        ? $"One of her buffs had under {PlainNumbers.Span(marginSeconds)} left."
        : string.Create(CultureInfo.InvariantCulture, $"{due} of her buffs had under {PlainNumbers.Span(marginSeconds)} left.");

    /// <summary>Why she heals in place: <c>Her health fell to 38%.</c></summary>
    /// <param name="percent">Her health in percent when the fight stopped for it.</param>
    internal static string HealthFellTo(int percent) => string.Create(CultureInfo.InvariantCulture, $"Her health fell to {percent}%.");
}
