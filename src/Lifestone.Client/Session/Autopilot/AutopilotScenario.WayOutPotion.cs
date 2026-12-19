using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The way out's start buy (the owner's ruling of 2026-11-24, docs/autopilot-rules.md, "The way out has no mana reserve"; docs/session.md section 112): on the level up job, before her first hunt, with the potion rule in force
/// and fewer Mana Potions held than <see cref="ManaPotionRule.ToCarry"/>, she buys the shortfall in Holtburg (Thelnoth Cort the Healer, weenie 715, sells it: SELECT on <c>weenie_properties_create_list</c>, destination 4, weenie 379) as an errand from home. Check before: the job, the
/// rule, the count. Act: the errand order (the compiled buy). Check after: the count. A buy that fails or brings none is a warning by name, and the climb goes on (the ruling: a missing supply never stops the climb).
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The start buy's order id (and its errand's group).</summary>
    public const string WayOutPotionOrderId = WayOutPotionErrand.OrderId;

    private ScenarioOrder? _wayOutPotionOrder;
    private bool _wayOutPotionAsked;
    private bool _wayOutPotionChecked;
    private int _wayOutPotionWanted;
    private readonly List<uint> _wayOutPotionScratch = [];

    /// <summary>
    /// At the known state: reads the start buy's end once, and at home asks it once a run when it is due (away from home the start audit's own trip stocks her line; no way home is made for it). The order itself is taken by the known
    /// state's own order arm.
    /// </summary>
    private void WayOutPotionAtStart(IGameSessionView session, bool home)
    {
        if (_wayOutPotionOrder is { Ended: true } done && !_wayOutPotionChecked)
        {
            _wayOutPotionChecked = true;
            var after = GearInventory.CountOf(session.State, _wayOutPotionScratch, FighterKit.ManaPotionWcid);
            if (done.State == ScenarioOrderState.Done && after >= _wayOutPotionWanted)
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the start buy: check after: {after} Mana Potion(s) held: the potion rule holds from her first fight ({ManaWayOut.RecallTag})"));
            }
            else
            {
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the start buy: check after: it did not bring the Mana Potion ({done.State}: {done.Outcome ?? done.Detail}); {after} held: the climb goes on without it, and her supply line calls a trip for it (way-out-no-potion)"));
            }
        }

        if (_wayOutPotionAsked || !home || _options.Job != AutopilotJob.LevelUp || _order is { Ended: false })
        {
            return;
        }

        var kept = ManaPotionRule.ToCarry(session.State);
        var held = GearInventory.CountOf(session.State, _wayOutPotionScratch, FighterKit.ManaPotionWcid);
        _wayOutPotionAsked = true;
        if (kept <= 0 || held >= kept)
        {
            return;
        }

        if (held > 0 && _handOver?.StartPotionsChecked == true)
        {
            _log.Info(LogCategory, $"way out: the first hunt's potion check already ran and she holds {held} of {kept}. Top up at the next supply stop.");
            return;
        }

        var coin = PurseView.Coin(session.State);
        var price = WayOutPotionErrand.CatalogPrice();
        var have = WayOutPotionErrand.PaidCount(kept, held, coin, price);
        if (have <= held)
        {
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the start buy: check before: {coin} pyreals pay no Mana Potion at {price} each, {held} of {kept} held: nothing is bought, the climb goes on, and her supply line calls a trip for it (way-out-no-potion)"));
            return;
        }

        _wayOutPotionWanted = have;
        var order = WayOutPotionErrand.Order(have);
        var line = WayOutPotionErrand.Line(have);
        var paid = have < kept ? string.Create(CultureInfo.InvariantCulture, $"; the purse of {coin} pays {have - held} at {price} each, not the {kept - held} short") : string.Empty;
        _log.Info(LogCategory, $"way out: the start buy: check before: the level up job, the potion rule (up to level {session.State.OwnerFigures.Potions.MaxLevel}), {held} of {kept} Mana Potions held: {have - held} are bought in Holtburg before her first hunt ({line}{paid}; {ManaWayOut.RecallTag})");
        if (AskOrder(order) is { } refused)
        {
            _log.Warn(LogCategory, $"way out: the start buy: the order was refused ({refused}): the climb goes on without the Mana Potion, and her supply line calls a trip for it (way-out-no-potion)");
            return;
        }

        _wayOutPotionOrder = order;
    }
}
