using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The school order's side of the scenario (<see cref="SchoolLearnPlan"/>; docs/commands.md, <c>/learn school</c>). It is a trip order that carries a <see cref="SchoolAsk"/>. Check before (asked, and again at the take): the school
/// is trained, the book lacks spells of it, and the purse pays the whole price (home scrolls and the towns' of the Town Network), else it is refused by name with the numbers. Act: the trip, whose school step buys what the pack's room takes
/// (<c>ResupplyRun.PlanSchool</c>). Check after: the spellbook, read again; another trip while a trip learned something and spells are left, else the order ends by what it holds.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The refusal of a school the character has not trained (the owner, 2026-12-12: no scroll of an untrained school is bought).</summary>
    public const string SchoolUntrained = "untrained";

    /// <summary>The refusal of a school order the purse cannot pay in full.</summary>
    public const string SchoolPurseShort = "purse-short";

    /// <summary>The outcome of a school order whose every spell is learned.</summary>
    public const string SchoolDone = "school-done";

    /// <summary>The outcome of a school order's trip that learned some and left more: the order is read again and another trip is made.</summary>
    public const string SchoolMore = "school-more";

    private readonly Dictionary<string, int> _schoolTrips = new(StringComparer.Ordinal);

    /// <summary>
    /// The most trips each school order makes, by its id: the spells it had to learn when it was first taken. A trip that learns none ends the order and every other trip learns one at least, so the limit is never reached before the end.
    /// </summary>
    private readonly Dictionary<string, int> _schoolLimits = new(StringComparer.Ordinal);

    /// <summary>
    /// The school order's answer from the state now, or null when the book or the qualities are not read yet (the take asks again). Uses the same inputs the trip reads
    /// (<see cref="SaleDesk.EverySpellInputOn"/>: the book, the SpellTable's facts, her standing skill, the home vendors, the held scrolls, the session's refusals), with the purse as the order counts it: her coin and the faces of her trade notes.
    /// </summary>
    private SchoolLearnResult? SchoolResult(IGameSessionView session, SchoolAsk ask)
    {
        var state = session.State;
        var q = state.Self.Qualities;
        if (!state.Self.Spellbook.IsKnown || !q.IsKnown)
        {
            return null;
        }

        IReadOnlyList<LearnNeed> needs = ScrivenerLearnPlan.RungOf(LadderLoader.WarMage, _ground.Key, state) is { } rung ? EverySpellKeep.PlanNeeds(state, _ground, rung, _context.Facts.LearnTravelLines) : [];
        var input = SaleDesk.For(state).EverySpellInputOn(_ground, _context.Spells, needs) with { Purse = StartupAudit.FloorPurse(state) };
        var far = TownScrollChoice.SchoolFar(ScrivenerCatalog.Default, TownNetworkTrip.InputOf(state, _context, fromBody: false, homeLifestoneCell: _ground.Home.LifestoneCell), _context.Routes, LeverDoors.Default);
        return SchoolLearnPlan.Plan(input, ask.School, power => ResupplyRun.CanRead(q, ask.School, power, out var why) == LearnReason.None ? null : why, far);
    }

    /// <summary>The refusal a school order meets in <paramref name="result"/>, by name with its numbers, or null.</summary>
    /// <param name="result">The rule's answer from the state.</param>
    internal static (string Token, string Detail)? SchoolRefusalOf(SchoolLearnResult result)
    {
        var name = SchoolLearnPlan.NameOf(result.School);
        if (!result.Trained)
        {
            return (SchoolUntrained, $"{name} is not trained: no scroll of an untrained school is bought (the owner, 2026-12-12); nothing was done");
        }

        if (result.ToLearn > 0 && !result.Affordable)
        {
            return (SchoolPurseShort, string.Create(CultureInfo.InvariantCulture, $"the purse {result.Purse} (her coin and the faces of her trade notes) does not pay the {result.Cost} that {result.Count(SchoolVerdict.Buy) + result.Count(SchoolVerdict.Far) + result.Count(SchoolVerdict.Room)} unknown {name} scroll(s) cost at the scriveners of her home and of the towns the Town Network takes her to: nothing is bought, all or nothing ({result.Summary})"));
        }

        return null;
    }

    /// <summary>
    /// A school order's refusal read from the state now, or null (none, or nothing read yet): the runner's answer when the run refuses the ask, and the scenario's own check before.
    /// </summary>
    /// <param name="ask">The ordered school.</param>
    public (string Token, string Detail)? SchoolRefusal(SchoolAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        return _session is { } session && SchoolResult(session, ask) is { } result ? SchoolRefusalOf(result) : null;
    }

    /// <summary>
    /// Why a school order is already true (she holds every spell of the school the scriveners sell that a trip reaches and ACE lets her read), with the numbers, or null: the book is read and a school trained, and nothing is left to learn. The runner ends such an order
    /// <c>done:already</c> without a trip.
    /// </summary>
    /// <param name="ask">The ordered school.</param>
    public string? SchoolAlready(SchoolAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        return _session is { } session && SchoolResult(session, ask) is { Trained: true, ToLearn: 0 } result ? SchoolAlreadyDetail(result) : null;
    }

    private static string SchoolAlreadyDetail(SchoolLearnResult result) =>
        string.Create(CultureInfo.InvariantCulture, $"her book holds the {result.Known} {SchoolLearnPlan.NameOf(result.School)} spell(s) the scriveners sell that a trip reaches and ACE lets her read; left: {SchoolLeft(result)}");

    private static string SchoolLeft(SchoolLearnResult result) =>
        string.Create(CultureInfo.InvariantCulture, $"sold only off home with no trip admitted {result.Count(SchoolVerdict.OffHome)}, ACE would refuse the read {result.Count(SchoolVerdict.Unreadable)}, refused earlier {result.Count(SchoolVerdict.RefusedBefore)}, unsold {result.Count(SchoolVerdict.Unsold)}");

    /// <summary>
    /// A school order's check before at its take: true when the order ended here (refused by name, or already true) and nothing is begun. Otherwise it logs the numbers, names the risk it runs past (the price eats into the trip's reserve:
    /// a warning, never a refusal, the owner's ruling 5), remembers what the book held, and returns false: the trip begins.
    /// </summary>
    /// <param name="order">The order, not yet taken.</param>
    /// <param name="where">The safe point.</param>
    private bool SchoolTakeEnds(ScenarioOrder order, string where)
    {
        if (order.Learn is not { } ask)
        {
            return false;
        }

        if (_session is not { } session || SchoolResult(session, ask) is not { } result)
        {
            OrderTake(order, where);
            OrderEnd(order, ok: false, "refused:spellbook-unread", "check before: the spellbook or the qualities are not read yet (no PlayerDescription): nothing is bought on an assumption");
            return true;
        }

        if (SchoolRefusalOf(result) is { } refused)
        {
            OrderTake(order, where);
            OrderEnd(order, ok: false, "refused:" + refused.Token, "check before: " + refused.Detail);
            return true;
        }

        if (result.ToLearn == 0)
        {
            OrderTake(order, where);
            OrderEnd(order, ok: true, Commands.CommandRunner.AlreadyName, "check before: " + SchoolAlreadyDetail(result));
            return true;
        }

        order.SchoolKnownAt = result.Known;
        _schoolLimits.TryAdd(order.Id, result.ToLearn);
        var state = session.State;
        var level = state.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        var reserve = OrderReserve(state, level);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {order.Id} {Describe(order)}: check before: {result.Summary}; the trip keeps {reserve.Total} (EverySpellPlan.ReserveOf: {reserve.Why})"));
        if (result.Purse - result.Cost < reserve.Total)
        {
            var warning = string.Create(CultureInfo.InvariantCulture, $"purse-reserve: the order's {result.Cost} leaves {result.Purse - result.Cost} of the purse {result.Purse}, under the {reserve.Total} the trip's supplies, the buff bot's fee and the villa keep");
            order.Warn(warning);
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: warning {warning}: the order runs past it (owner ruling 5: a model's order is never refused for a risk)");
        }

        return false;
    }

    private void ForgetSchool(ScenarioOrder order)
    {
        _schoolTrips.Remove(order.Id);
        _schoolLimits.Remove(order.Id);
    }

    /// <summary>A school order's trip ended well: its check after reads the spellbook again (<see cref="SchoolResult"/>) and ends the order by what the book holds, or asks for another trip.</summary>
    /// <param name="order">The taken order.</param>
    /// <param name="ask">Its school.</param>
    private void SchoolTripEnded(ScenarioOrder order, SchoolAsk ask)
    {
        var name = SchoolLearnPlan.NameOf(ask.School);
        if (_session is not { } session || SchoolResult(session, ask) is not { } result)
        {
            ForgetSchool(order);
            OrderEnd(order, ok: false, "failed:school-unread", "check after: the spellbook or the qualities could not be read after the trip");
            return;
        }

        var learned = result.Known - order.SchoolKnownAt;
        var trips = _schoolTrips[order.Id] = _schoolTrips.GetValueOrDefault(order.Id) + 1;
        var limit = _schoolLimits.GetValueOrDefault(order.Id, result.ToLearn);
        var held = string.Create(CultureInfo.InvariantCulture, $"{learned} learned by this trip, {result.Known} {name} spell(s) in her book");
        if (result.ToLearn == 0)
        {
            ForgetSchool(order);
            OrderEnd(order, ok: true, SchoolDone, $"check after: every {name} spell the scriveners sell that a trip reaches and ACE lets her read is in her book ({held}); left: {SchoolLeft(result)}");
            return;
        }

        var open = string.Join("; ", result.Picks.Where(p => p.Verdict is SchoolVerdict.Buy or SchoolVerdict.Far or SchoolVerdict.ReadHeld or SchoolVerdict.Room or SchoolVerdict.OnTrip).Take(3).Select(p => p.Why));
        if (learned > 0 && trips < limit)
        {
            order.Again = true;
            OrderEnd(order, ok: true, SchoolMore, string.Create(CultureInfo.InvariantCulture, $"check after: {held}; {result.ToLearn} still to learn: it is read again and another trip is made (trip {trips} of at most {limit}; for example {open})"));
            return;
        }

        ForgetSchool(order);
        OrderEnd(order, ok: false, "failed:school-incomplete", string.Create(CultureInfo.InvariantCulture, $"check after: {held}; {result.ToLearn} still to learn and {(learned > 0 ? $"the {limit} trips are made" : "this trip learned none")}; for example {open}"));
    }
}
