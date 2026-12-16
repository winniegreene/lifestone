using System.Globalization;

namespace Lifestone.Client.Session.Quests;

/// <summary>What one looted carrier corpse costs her of a ware, and where the number was read.</summary>
/// <param name="PerCorpse">The ware burned for each carrier corpse she loots: the casts at the carrier and at whatever else she kills beside it.</param>
/// <param name="Measured">True for her own measure on the hunt's ground, false for the model.</param>
/// <param name="Source">How it was read, with its numbers.</param>
public sealed record HuntBurn(double PerCorpse, bool Measured, string Source);

/// <summary>The stock a hunt-until's casts burn before it holds its count (<see cref="HuntStockRule.Need"/>; docs/session.md section 131, "The hunt's stock").</summary>
/// <param name="Quest">The errand's key.</param>
/// <param name="Ground">The hunt's ground.</param>
/// <param name="Item">The hunted item.</param>
/// <param name="Count">The count the step wants.</param>
/// <param name="Held">The count held, in the item's equivalents along the quest's no-roll combine chain (<see cref="QuestCombineChain.HuntHeld"/>).</param>
/// <param name="Carrier">The carrier the need is sized on: the highest shade among those the hunt's walk reaches.</param>
/// <param name="CarrierWhy">How the carrier was chosen.</param>
/// <param name="Confidence">The chance of finishing in one hunt the stock is sized for.</param>
/// <param name="Corpses">The fewest looted carrier corpses that give the missing count at that chance (<see cref="HuntStockRule.CorpsesFor"/>).</param>
/// <param name="Ware">The ware's weenie class.</param>
/// <param name="WareName">Its name.</param>
/// <param name="Burn">The ware a corpse costs.</param>
/// <param name="LoadLinePercent">The load line of the hunt's ground, in percent of her capacity: the stock never takes her burden over it.</param>
public sealed record HuntStockNeed(
    string Quest,
    string Ground,
    QuestThing Item,
    int Count,
    int Held,
    QuestCarrier Carrier,
    string CarrierWhy,
    double Confidence,
    int Corpses,
    uint Ware,
    string WareName,
    HuntBurn Burn,
    int LoadLinePercent)
{
    /// <summary>The count still to find.</summary>
    public int Missing => Count - Held;

    /// <summary>The burden the errand's own steps add at their peak, from the copies she holds (<c>ErrandGainRule.GainOf</c>): room the stock leaves under the load line.</summary>
    public int GainBurden { get; init; }

    /// <summary>The items the errand gains whose burden no held copy gives, or null: no room can be kept for them.</summary>
    public string? GainUnknown { get; init; }

    /// <summary>The ware the hunt burns: the corpses times the ware a corpse, rounded up.</summary>
    public int Wares => (int)Math.Min(int.MaxValue / 2, Math.Ceiling(Corpses * Burn.PerCorpse));

    /// <summary>The corpses <paramref name="wares"/> of the ware pay for (the ware over its trip line, which ends the hunt).</summary>
    /// <param name="wares">The ware held over its trip line.</param>
    public int CorpsesWith(int wares) => Burn.PerCorpse > 0 ? (int)Math.Min(int.MaxValue / 2, Math.Floor(Math.Max(0, wares) / Burn.PerCorpse)) : int.MaxValue / 2;

    /// <summary>The chance of finishing in one hunt with <paramref name="wares"/> of the ware over its trip line.</summary>
    /// <param name="wares">The ware held over its trip line.</param>
    public double ChanceWith(int wares) => HuntStockRule.ChanceOf(CorpsesWith(wares), Carrier.Shade, Missing);

    /// <summary>The derivation in words, every number with where it was read.</summary>
    public string Line() => string.Create(
        CultureInfo.InvariantCulture,
        $"the hunt wants {Count} {Item}, {Held} held in its equivalents, {Missing} missing; the carrier is {Carrier.Name} {Carrier.Wcid} at {Carrier.Shade:0.####} a looted corpse (create-list row {Carrier.Row}, the quest file; {CarrierWhy}); {Corpses} corpses is the fewest with a chance of {Confidence:0.##} or more of {Missing} (binomial; the owner's ruling of 2026-11-26, {HuntStockRule.Tag}); {WareName} a corpse {Burn.PerCorpse:0.###} ({Burn.Source}); so the hunt burns {Wares}; room kept under the load line for what the errand gains: {GainBurden} burden{(GainUnknown is null ? string.Empty : $", none for {GainUnknown} (no copy held, so its burden is not known)")}");
}

/// <summary>
/// A hunt's stock (docs/autopilot-rules.md, "A hunt's stock"; docs/session.md section 131, "The hunt's stock"): before a hunt for a dropped item she brings enough of what her casts burn to all but guarantee the whole count
/// in one hunt. Pure. A carrier's corpse holds the item with the chance its create-list shade gives, one roll a corpse (ACE <c>CreateListSelect</c>, WorldObjects/Creature_Equipment.cs:636-679 @95ef426d), so the items of
/// <c>n</c> looted corpses are binomial.
/// </summary>
public static class HuntStockRule
{
    /// <summary>The rule's name in the logs.</summary>
    public const string Tag = "m6-hunt-stock";

    /// <summary>The trigger of the trip that buys the stock before the errand (<c>trigger=errand-stock</c>).</summary>
    public const string Trigger = "errand-stock";

    /// <summary>The chance of finishing in one hunt the stock is sized for: the owner's ruling of 2026-11-26, that the whole count is all but guaranteed. A policy figure, not a game fact.</summary>
    public const double Confidence = 0.99;

    /// <summary>The chance that <paramref name="corpses"/> looted corpses, each holding the item with the chance <paramref name="shade"/>, hold at least <paramref name="missing"/>: the binomial's upper tail.</summary>
    /// <param name="corpses">The corpses looted.</param>
    /// <param name="shade">The item's chance a corpse.</param>
    /// <param name="missing">The count wanted.</param>
    public static double ChanceOf(int corpses, double shade, int missing)
    {
        if (missing <= 0)
        {
            return 1;
        }

        if (corpses < missing || !(shade > 0))
        {
            return 0;
        }

        if (shade >= 1)
        {
            return 1;
        }

        // the lower tail, term by term in logarithms: C(n, i) p^i (1 - p)^(n - i) from i = 0, each term the last times (n - i) / (i + 1) x p / (1 - p)
        var log = corpses * Math.Log(1 - shade);
        var odds = Math.Log(shade) - Math.Log(1 - shade);
        var below = 0.0;
        for (var i = 0; i < missing; i++)
        {
            below += Math.Exp(log);
            log += Math.Log((double)(corpses - i) / (i + 1)) + odds;
        }

        return Math.Clamp(1 - below, 0, 1);
    }

    /// <summary>The fewest looted corpses whose chance of holding <paramref name="missing"/> items reaches <paramref name="confidence"/> (<see cref="ChanceOf"/>); 0 when nothing is missing; null when no count does (a shade of 0, or a confidence of 1 with a shade under 1).</summary>
    /// <param name="missing">The count wanted.</param>
    /// <param name="shade">The item's chance a corpse.</param>
    /// <param name="confidence">The chance to reach.</param>
    public static int? CorpsesFor(int missing, double shade, double confidence)
    {
        if (missing <= 0)
        {
            return 0;
        }

        if (!(shade > 0) || (shade < 1 && confidence >= 1))
        {
            return null;
        }

        var high = missing;
        while (ChanceOf(high, shade, missing) < confidence)
        {
            if (high > int.MaxValue / 4)
            {
                return null;
            }

            high *= 2;
        }

        var low = missing;
        while (low < high)
        {
            var mid = low + ((high - low) / 2);
            if (ChanceOf(mid, shade, missing) >= confidence)
            {
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        return low;
    }

    /// <summary>
    /// The hunt-until of <paramref name="quest"/> that is still open from what she holds: the first at or after the step her run starts at (<see cref="QuestResume.From"/>) that names an item and its carriers and is short of its
    /// count in the item's equivalents (<see cref="QuestCombineChain.HuntHeld"/>, as the quest station counts it). Null when the run starts past every such hunt, or none is short.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="held">How many of a weenie class she holds.</param>
    /// <param name="landblock">The landblock she stands in, or null.</param>
    public static (QuestStep Step, int Held)? OpenHunt(Quest quest, Func<uint, int> held, uint? landblock = null)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(held);
        var start = QuestResume.From(quest, held, landblock).Step;
        for (var i = start; i < quest.Steps.Count; i++)
        {
            var step = quest.Steps[i];
            if (step.Kind != QuestStepKind.HuntUntil || step.Item?.Wcid is null || step.Carriers is not { Count: > 0 } || step.Ground is null)
            {
                continue;
            }

            var have = QuestCombineChain.HuntHeld(quest, step, held);
            if (have < (step.Count ?? 1))
            {
                return (step, have);
            }
        }

        return null;
    }

    /// <summary>
    /// The carrier the need is sized on: of the carriers the hunt's walk reaches (<paramref name="reached"/> over 0), the one with the highest shade; when the ground places none of them where the walk goes, or has no slot
    /// data, the highest shade of all, said in <paramref name="why"/>. The other carriers' corpses add to her chance and are not counted.
    /// </summary>
    /// <param name="carriers">The step's carriers.</param>
    /// <param name="reached">The spawn slots of a creature the hunt's walk reaches (the ground's own spawn data).</param>
    /// <param name="why">How it was chosen.</param>
    public static QuestCarrier BestCarrier(IReadOnlyList<QuestCarrier> carriers, Func<uint, int> reached, out string why)
    {
        ArgumentNullException.ThrowIfNull(carriers);
        ArgumentNullException.ThrowIfNull(reached);
        var c = CultureInfo.InvariantCulture;
        var onWalk = carriers.Where(x => reached(x.Wcid) > 0).OrderByDescending(x => x.Shade).ToList();
        if (onWalk.Count > 0)
        {
            var best = onWalk[0];
            var others = carriers.Where(x => x.Wcid != best.Wcid).Select(x => string.Create(c, $"{x.Name} at {x.Shade:0.####} ({reached(x.Wcid)} slot(s) reached)")).ToList();
            why = string.Create(c, $"the highest shade among the carriers the walk reaches, {reached(best.Wcid)} of its slots{(others.Count == 0 ? string.Empty : "; not counted: " + string.Join(", ", others))}");
            return best;
        }

        var top = carriers.OrderByDescending(x => x.Shade).First();
        why = "the highest shade of the step's carriers: the ground's spawn data places none of them on the walk";
        return top;
    }

    /// <summary>The need of a hunt (see the class), or null when no count of corpses reaches the confidence (<see cref="CorpsesFor"/>).</summary>
    /// <param name="quest">The errand's key.</param>
    /// <param name="step">The open hunt-until (<see cref="OpenHunt"/>).</param>
    /// <param name="held">The count held in the item's equivalents.</param>
    /// <param name="carrier">The carrier (<see cref="BestCarrier"/>).</param>
    /// <param name="carrierWhy">How it was chosen.</param>
    /// <param name="ware">The ware's weenie class.</param>
    /// <param name="wareName">Its name.</param>
    /// <param name="burn">The ware a corpse costs.</param>
    /// <param name="loadLinePercent">The load line of the hunt's ground.</param>
    /// <param name="confidence">The chance to size for.</param>
    public static HuntStockNeed? Need(string quest, QuestStep step, int held, QuestCarrier carrier, string carrierWhy, uint ware, string wareName, HuntBurn burn, int loadLinePercent, double confidence = Confidence)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(carrier);
        ArgumentNullException.ThrowIfNull(burn);
        var count = step.Count ?? 1;
        return CorpsesFor(count - held, carrier.Shade, confidence) is { } corpses
            ? new HuntStockNeed(quest, step.Ground!, step.Item!, count, held, carrier, carrierWhy, confidence, corpses, ware, wareName, burn, loadLinePercent)
            : null;
    }
}
