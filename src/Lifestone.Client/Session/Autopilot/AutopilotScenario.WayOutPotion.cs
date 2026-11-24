using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The way out's start buy (the owner's ruling of 2026-11-24, docs/autopilot-rules.md, "The way out has no mana reserve"; docs/session.md section 112): on the level up job, before her first hunt, with the potion rule in force
/// and no Mana Potion held, she buys one in Holtburg (Thelnoth Cort the Healer, weenie 715, sells it: SELECT on <c>weenie_properties_create_list</c>, destination 4, weenie 379) as an errand from home. Check before: the job, the
/// rule, the count. Act: the errand order (the compiled buy). Check after: the count. A buy that fails or brings none is a warning by name, and the climb goes on (the ruling: a missing supply never stops the climb).
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The start buy's order id (and its errand's group).</summary>
    public const string WayOutPotionOrderId = WayOutPotionErrand.OrderId;

    private ScenarioOrder? _wayOutPotionOrder;
    private bool _wayOutPotionAsked;
    private bool _wayOutPotionChecked;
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
            if (done.State == ScenarioOrderState.Done && after >= ManaWayOut.RecallPotions)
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

        var rule = ManaWayOut.RuleOf(session.State);
        var held = GearInventory.CountOf(session.State, _wayOutPotionScratch, FighterKit.ManaPotionWcid);
        if (rule != RecallRule.Potion || held > 0)
        {
            _wayOutPotionAsked = true; // checked once a run: nothing to buy
            return;
        }

        _wayOutPotionAsked = true;
        var order = WayOutPotionErrand.Order();
        var line = WayOutPotionErrand.Line;
        _log.Info(LogCategory, $"way out: the start buy: check before: the level up job, the potion rule (under level {ManaWayOut.PoundLevel} or Mana Conversion untrained), no Mana Potion held: one is bought in Holtburg before her first hunt ({line}; {ManaWayOut.RecallTag})");
        if (AskOrder(order) is { } refused)
        {
            _log.Warn(LogCategory, $"way out: the start buy: the order was refused ({refused}): the climb goes on without the Mana Potion, and her supply line calls a trip for it (way-out-no-potion)");
            return;
        }

        _wayOutPotionOrder = order;
    }
}
