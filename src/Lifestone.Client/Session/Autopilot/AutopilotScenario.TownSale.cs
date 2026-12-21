using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The town stop's sale (<c>--autopilot-town-sale</c>; docs/session.md section 149, "The town stop's sale"): at home, once a stay, before the buff bot and her pass, she sells what the trip would sell, at the vendors of her home town,
/// with no trip, recall or hop added for it. <see cref="TownSale"/> owns what sells and where; the run is the trip's own sale (<see cref="ResupplyOptions.Stop"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>
    /// The town stop's sale. The Trip state runs it, as it runs the trip whose sale it is: its bound is the trip's, and the body moving is its progress; it never marks a trip pending (a cut sale is asked again at the next stop, never
    /// made a trip). Its expected seconds are the logistics trip's.
    /// </summary>
    public static StationSpec TownSaleSpec { get; } = new(StationKinds.TownSale, StationKinds.TownSale, null, TripSpec(forced: false).ExpectedSeconds);

    /// <summary>True once this stay at home asked the stop's sale (or a logistics trip made it): a stop sells once.</summary>
    private bool _townSaleAsked;

    /// <summary>
    /// True once this stay at home's stop has run: the way out was reached (the sale, the bot's stop and her pass come before it) or a logistics trip made the visit. An errand from home called at home before it waits for it
    /// (<see cref="ErrandHomeFirst"/>); a call after it starts at once, so a stay's stop is waited for once. Not handed over: a run started in the middle of a stay goes through the way out again.
    /// </summary>
    private bool _townStopDone;

    /// <summary>The run that began last before this stay at home, which names the stop in the log.</summary>
    private string _townSaleAfter = "the start";

    /// <summary>What the HUD says of the sale that runs, read at the stop.</summary>
    private PlainTownSale? _townSalePlain;

    /// <summary>
    /// The stop at home: with the option not off and the stay not yet asked, what the stop would sell is read (<see cref="TownSale.Read"/>) and logged. Report writes the countable line and goes on; on begins the sale when a vendor of
    /// the town buys something. Null: the known state goes on to the bot, the pass and the way out.
    /// </summary>
    private ScenarioStatus? TownSaleAtHome(IGameSessionView session)
    {
        if (_options.TownSale == TownSaleMode.Off || _townSaleAsked)
        {
            return null;
        }

        _townSaleAsked = true;
        var plan = TownSale.Read(session.State, _ground, "home after " + _townSaleAfter);
        if (!plan.Sells)
        {
            _log.Info(LogCategory, plan.Line);
            return null;
        }

        if (_options.TownSale == TownSaleMode.Report)
        {
            _log.Info(LogCategory, plan.ShadowLine);
            return null;
        }

        if (BatchSale(session.State, plan))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"town sale: saving {plan.Items} item(s), burden {plan.SoldBurden}, for the next shopping trip. Pack, stock and purse have room."));
            return null;
        }

        _townSalePlain = new PlainTownSale(plan.Town, plan.LoadPercent, plan.SoldBurden);
        return BeginRun(AutopilotState.Trip, TownSaleSpec, plan.Line);
    }

    /// <summary>
    /// A run begins: whether it ends the stay at home. A logistics trip makes the stay's sale itself (<c>m6-trip-sale-once</c>); her pass, the buff bot and a bind are the stay's own; any other run takes her out of town or comes
    /// home from elsewhere, so the next stay at home asks again.
    /// </summary>
    private void TownSaleStay(AutopilotState state, StationSpec spec)
    {
        if (ReferenceEquals(spec, TownSaleSpec) || state == AutopilotState.Buff || ReferenceEquals(spec, BindSpec))
        {
            return;
        }

        _townSaleAsked = _townStopDone = state == AutopilotState.Trip && spec.Kind == StationKinds.Logistics;
        _townSaleAfter = spec.Name;
    }

    /// <summary>The stop's sale ended: the load read again (check after), the result named, and the known state decides afresh. A failed sale is not tried again this stay: what it kept waits for the next stop or trip.</summary>
    private ScenarioStatus TownSaleEnded(bool ok, string? why, string fields)
    {
        _townSalePlain = null;
        if (_deathSeen)
        {
            return UnscriptedDeath();
        }

        var load = _session is { } session ? LootContext.Of(session.State) : default;
        var percent = load.Capacity <= 0 ? 0 : load.Burden * 100 / load.Capacity;
        var line = string.Create(CultureInfo.InvariantCulture, $"town sale: check after: sold={Token(fields, "sold") ?? "?"} earned={Token(fields, "earned") ?? "?"} vendors={Token(fields, "vendors") ?? "?"}; burden now {load.Burden} of {load.Capacity}, {percent}% ({TownSale.Rule})");
        if (ok)
        {
            _log.Info(LogCategory, line);
        }
        else
        {
            _log.Warn(LogCategory, $"{line}: the stop's sale failed ({why ?? "no reason"}): she goes on from home; what it kept waits for the next stop or trip");
        }

        return EnterKnown("the town stop's sale ended");
    }

    private bool BatchSale(GameState state, TownSalePlan plan) =>
        _options.TownSale == TownSaleMode.On && _errandPending is null
        && SmallErrand.Sale(plan, PurseView.EverythingHeldUnreadAsZero(state), _ground.Supplies.Purse.Total)
        && SmallErrand.Room(state, _counters) && _counters.CheckStock(state).Kind == LogisticsKind.None;

    /// <summary>The audit's load line at home with the option not off: the stop's sale it is about to make, or would make, in the fix's words; null otherwise, and the line is the full-pack rule's.</summary>
    private string? TownSaleLoadFix(StartupAudit audit)
    {
        if (_options.TownSale == TownSaleMode.Off || audit.Place != "home" || _session is not { } session)
        {
            return null;
        }

        var plan = TownSale.Read(session.State, _ground, "home, the start-up audit");
        if (BatchSale(session.State, plan))
        {
            return string.Create(CultureInfo.InvariantCulture, $"the next shopping trip can sell these {plan.Items} item(s) without a separate stop");
        }

        var pickup = string.Create(CultureInfo.InvariantCulture, $"the burden line {_counters.BurdenTripPercent}% is the pickup limit while she hunts, not a limit on the sale here");
        return !plan.Sells ? $"none: {plan.NoSale}; {pickup} ({TownSale.Rule})"
            : _options.TownSale == TownSaleMode.Report
            ? string.Create(CultureInfo.InvariantCulture, $"report only: the stop at home would sell {plan.Items} item(s), burden {plan.SoldBurden}, load {plan.LoadPercent}% -> {plan.LoadAfterPercent}%; {pickup} ({TownSale.Rule})")
            : string.Create(CultureInfo.InvariantCulture, $"the stop at home sells {plan.Items} item(s), burden {plan.SoldBurden}, load {plan.LoadPercent}% -> {plan.LoadAfterPercent}%, before she heads out; {pickup} ({TownSale.Rule})");
    }
}
