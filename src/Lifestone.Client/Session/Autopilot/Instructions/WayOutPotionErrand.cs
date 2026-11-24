using System.Globalization;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// The way out's start buy as an errand (the owner's ruling of 2026-11-24, docs/autopilot-rules.md, "The way out has no mana reserve"): one compiled buy of the Mana Potion the potion rule keeps for Lifestone Recall
/// (<c>buy 379 1</c>), asked by the autopilot at home before her first hunt (<c>AutopilotScenario.WayOutPotion.cs</c>). Built here, beside the other errand rows, so that only the runner and the instructions build an order.
/// </summary>
public static class WayOutPotionErrand
{
    /// <summary>The order's id (and its errand's group).</summary>
    public const string OrderId = "way-out-potion";

    /// <summary>The errand's one line: buy the kept count of Mana Potions.</summary>
    public static string Line => string.Create(CultureInfo.InvariantCulture, $"buy {FighterKit.ManaPotionWcid} {ManaWayOut.RecallPotions}");

    /// <summary>The order: one errand item, the compiled key as its argument (the order contract's <c>Arg == Errand.Key</c>).</summary>
    public static ScenarioOrder Order()
    {
        var key = ErrandCompiler.KeyOf(OrderId, 1);
        var args = new[] { FighterKit.ManaPotionWcid.ToString(CultureInfo.InvariantCulture), ManaWayOut.RecallPotions.ToString(CultureInfo.InvariantCulture) };
        return new ScenarioOrder(OrderId, ScenarioOrderKind.Errand, key) { Errand = new ErrandAsk(key, [new ErrandItem(OrderId + ".1", "buy", args, Line)]) };
    }
}
