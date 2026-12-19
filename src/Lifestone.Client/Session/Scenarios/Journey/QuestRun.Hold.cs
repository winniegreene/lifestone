using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>The hold as the HUD tells it, read from the live state at each change.</summary>
/// <param name="Place">The dungeon's name as its ground profile writes it.</param>
/// <param name="Quest">The quest's name as its file writes it.</param>
/// <param name="Level">The level the hand-in is to reach.</param>
/// <param name="Short">The experience still to earn before the hand-in reaches it.</param>
/// <param name="CashShort">The coin still to earn for the next rung's way in (her settings file's <c>[QuestCash]</c>), or 0.</param>
/// <param name="CashFor">What that coin is for, in a player's words (<see cref="GateCashRead.For"/>), or null.</param>
public sealed record QuestHoldNow(string Place, string Quest, int Level, long Short, long CashShort = 0, string? CashFor = null);

/// <summary>
/// The quest's hold (<see cref="QuestHunt.HoldBeforeStep"/>; docs/session.md section 80, "A hunt in the quest's dungeon"): before the way out, she hunts the dungeon until handing the quest in would bring her to its ladder's
/// <c>before_level</c> (<see cref="QuestHoldRead"/>). Check, act, check: the read before (her experience, the hand-in's, the level's total from the xp table, what is short); each turn she fights what attacks her or what she sees
/// (<see cref="QuestStepLeg.DefendIfAttacked"/>), else approaches a living target or searches the next spawn room on the ground tour; each gain of experience is one line; the read after. It ends by name: <c>reached</c>,
/// <c>pack-full</c> (the cash part only: her load reached <see cref="QuestHoldCashRule.CashLoadPercent"/> of her capacity), <c>idle</c> (a WARN: <see cref="QuestHunt.IdleSeconds"/> with no creature in sight and no experience gained), or <c>left-dungeon</c> (WARN); the quest goes on to its way out in every case. Her vitals and
/// retreat rules are the walk's and the fight's, unchanged. With a <c>[QuestCash]</c> line for the quest in her settings file the hold also lasts while her coin and the loot's payout fall short of the next rung's way in (<see cref="QuestHoldCashRule"/>,
/// <see cref="GateCashRead"/>), read again each second and told in a <c>hold: cash</c> line at each change.
/// </summary>
public sealed partial class QuestRun : IStationSays
{
    private (double At, string Text)? _said;

    /// <summary>The hold while it runs, or null.</summary>
    public QuestHoldNow? HoldNow { get; private set; }

    /// <inheritdoc />
    (double At, string Text)? IStationSays.Said => _said;

    /// <inheritdoc />
    protected override void Say(string sentence) => _said = (S.Clock.Now, sentence);

    private IEnumerable<ActionHandle?> Hold()
    {
        var c = CultureInfo.InvariantCulture;
        var hunt = _quest.Hunt!;
        var q = S.State.Self.Qualities;
        if (!Hunting)
        {
            HoldWarn(string.Create(c, $"hold: she stands in cell 0x{S.State.Self.Position?.CellId ?? 0:X8}, not in the dungeon 0x{hunt.Landblock:X4}: no hold (hold:not-in-dungeon); the quest goes on"));
            yield break;
        }

        if (ReadNeed(out var why) is not { } need)
        {
            HoldWarn($"hold: {why}: no hold; the quest goes on");
            yield break;
        }

        var read = need.Experience;
        var dungeon = HuntGround;
        var place = dungeon?.Name ?? "the dungeon"; // a plain word for the HUD: a landblock no ground profile holds
        var questName = AutopilotPlain.Place(_quest.Name);
        Log(string.Create(c, $"hold: check before: level {q.Level}; {read} ({hunt.Source}; the hand-in: {_quest.Experience!.Source}); {(read.Holds ? $"she hunts {place} before the way out until the hand-in reaches level {read.Level}" : $"no hold: handing in reaches level {read.Level}")}"));
        if (need.Cash is { } before)
        {
            Log($"hold: cash before: {before} (the settings file's [QuestCash] {_quest.Key} = {S.State.OwnerFigures.CashOf(_quest.Key)}){(need.PackFull ? "; no free slot or load capacity remains for the cash hold" : string.Empty)}");
        }

        EndCashIfFull(need);
        if (need.Enough)
        {
            yield break;
        }

        // Use the same spawn schedule and room graph as a normal hunt. Only
        // borrow its destinations: the quest runner still owns movement, doors,
        // lane fights, safety checks and interruption for loot.
        using var survey = dungeon is { Kind: GroundKind.Dungeon, Respawn.Slots.Count: > 0 }
            ? (Context.Runners as IJourneyWalks)?.FightWalk(Context, dungeon)
            : null;
        HuntTour = survey?.Tour;
        HuntTour?.Seed(S.State.Objects, S.Clock.Now);
        var refusedTargets = new HashSet<uint>();
        var idle = hunt.IdleSeconds!.Value;
        var clock = new QuestHoldClock(S.Clock.Now, q.TotalExperience);
        var (started, killsBefore, xpBefore) = (S.Clock.Now, Kills, q.TotalExperience);

        // Once money alone keeps her here, kills without sale proceeds must
        // not extend the hold forever. Give the cash goal its own full window.
        var bestShortfall = need.Cash?.Short ?? long.MaxValue;
        var lastCashGain = started;

        // Read during pursuit as well as between legs. A partial award resets the same idle clock.
        string? EndReason()
        {
            var now = S.Clock.Now;
            clock.Saw(LastSightAt);
            var previous = need;
            need = ReadNeed(out _) ?? previous;
            read = need.Experience;
            if (clock.Read(now, q.TotalExperience) is var rise and > 0)
            {
                Log(string.Create(c, $"hold: +{rise:N0} experience ({Kills - killsBefore} kill(s) in the hold, {now - started:0} s); {read}"));
            }

            if (need.Reason == QuestHoldReason.Cash && need.Cash is { } quote &&
                (previous.Reason != QuestHoldReason.Cash || quote.Short < bestShortfall))
            {
                (bestShortfall, lastCashGain) = (quote.Short, now);
            }

            if (need != previous)
            {
                if (need.Cash is { } moved && moved.Short != (previous.Cash?.Short ?? 0))
                {
                    Log($"hold: cash: short {previous.Cash?.Short ?? 0:N0} -> {moved.Short:N0} ({Kills - killsBefore} kill(s) in the hold, {now - started:0} s); {moved}");
                }

                EndCashIfFull(need);
                HoldNow = HoldStateOf(place, questName, need);
            }

            return need.Enough ? (_cashEnded ? "pack-full" : "reached")
                : !Hunting ? "left-dungeon"
                : need.Reason == QuestHoldReason.Cash ? (now - lastCashGain >= idle ? "cash-idle" : null)
                : clock.Over(now, idle) ? "idle" : null;
        }

        HoldNow = HoldStateOf(place, questName, need);
        _said = (S.Clock.Now, AutopilotPlain.QuestHoldStory(HoldNow));
        Log(string.Create(c, $"hold: seeking living targets in {place}; the bound: {idle:0} s with no creature in sight and no experience gained"));
        string end;
        try
        {
            while (true)
            {
                yield return null; // every turn gives the frame back
                if (EndReason() is { } reason)
                {
                    end = reason;
                    break;
                }

                if (S.State.Self.Position is { } position)
                {
                    HuntTour?.Look(position.CellId, S.State.Objects, S.Clock.Now, S.Live);
                }

                if (DefenceTarget().Target != 0)
                {
                    foreach (var h in DefendIfAttacked()) { yield return h; }

                    continue;
                }

                if (S.State.Self.Position is not { } here)
                {
                    continue;
                }

                var (guid, target, _) = HuntTarget(in here, S.Clock.Now, refusedTargets);
                if (guid == 0)
                {
                    if (survey is null || HuntTour is not { } tour ||
                        tour.Next(here.CellId, S.Clock.Now) is not { } room || room == here.CellId || tour.Purpose == TourPurpose.Hold)
                    {
                        foreach (var h in Pause(0.5)) { yield return h; }
                        continue;
                    }

                    var spot = survey.FloorSpots.FirstOrDefault(p => p.CellId == room);
                    if (spot.CellId != room)
                    {
                        tour.LegFailed(room, S.Clock.Now);
                        continue;
                    }

                    var beforeSearch = Kills;
                    var interrupted = false;
                    bool SearchOver()
                    {
                        if (EndReason() is not null || Kills != beforeSearch || S.State.Self.Position is not { } at)
                        {
                            return interrupted = true;
                        }

                        tour.Look(at.CellId, S.State.Objects, S.Clock.Now, S.Live);
                        // In-range contacts use the walk's normal handoff. A newly
                        // visible distant target takes precedence over a presumed one.
                        return interrupted = HuntTarget(in at, S.Clock.Now, refusedTargets).Guid != 0;
                    }

                    var label = $"spawn room 0x{room:X8}";
                    Log($"hold: no live target in view, searching {label} ({tour.PurposeNote})");
                    var search = new TravelRequest(Destination(label, room, spot.Origin), TravelPurpose.Cell);
                    foreach (var h in TravelFightingBack(search, label, optional: true, finished: SearchOver)) { yield return h; }

                    if (LastTravelFailure is not null)
                    {
                        tour.LegFailed(room, S.Clock.Now);
                    }
                    else if (!interrupted)
                    {
                        tour.LegArrived(room, S.Clock.Now);
                    }

                    continue;
                }

                var name = NameOf(guid);
                var kills = Kills;
                bool Reconsider() => EndReason() is not null || Kills != kills ||
                    !S.State.Objects.TryGet(guid, out var creature) || !HostileReach.LivingCreature(S.State, creature) ||
                    S.Live.At(creature) is not { } at || !hunt.In(at.CellId) ||
                    at.ToGlobal().DistanceTo(target.ToGlobal()) > CastRange / 2;

                var goal = Destination(name, target.CellId, target.Frame.Origin);
                // Keep the creature as the navigation goal so its own collision
                // cylinder cannot make the endpoint unreachable. The existing
                // fight-back interrupts the walk as soon as casting is possible.
                var approach = new TravelRequest(goal, TravelPurpose.Cell, guid, PortalKeepOff.StoreyMetres);
                foreach (var h in TravelFightingBack(approach, $"the hunt for {name} 0x{guid:X8}", optional: true, finished: Reconsider)) { yield return h; }

                if (LastTravelFailure is { } refused)
                {
                    refusedTargets.Add(guid);
                    HoldWarn($"hold: cannot reach {name} 0x{guid:X8} ({refused}), looking for another target");
                }
            }
        }
        finally
        {
            HuntTour = null;
            HoldNow = null;
        }

        if (end == "left-dungeon")
        {
            HoldWarn(string.Create(c, $"hold: she left {place} (cell 0x{S.State.Self.Position?.CellId ?? 0:X8}) with {read.Short:N0} experience short: the hold ends (hold:left-dungeon); the quest goes on"));
        }
        else if (end == "cash-idle")
        {
            _cashEnded = true;
            HoldWarn(string.Create(c, $"hold: cash target still short by {bestShortfall:N0} after {idle:0} s without improvement (hold:cash-idle). Returning to town to sell."));
        }
        else if (end == "idle")
        {
            HoldWarn(string.Create(c, $"hold: {clock.Idle(S.Clock.Now):0} s with no creature in sight and no experience gained (the bound {idle:0} s: {hunt.Source}): the hold ends with {read.Short:N0} experience short (hold:idle); the quest goes on"));
        }

        var cash = need.Cash;
        var cashShort = cash?.Short ?? 0;
        _said = (S.Clock.Now, AutopilotPlain.QuestHoldOver(place, questName, read.Level, read.Short, cashShort, cash?.For));
        _read = string.Create(c, $"hold={end} short={read.Short}{(cash is null ? string.Empty : $" cash_short={cash.Value.Short}")}");
        Log(string.Create(c, $"hold: check after: {end}: {read}; +{q.TotalExperience - xpBefore:N0} experience, {Kills - killsBefore} kill(s) in {S.Clock.Now - started:0} s{(cash is { } after ? $"; {after}" : string.Empty)}"));
    }

    private static QuestHoldNow HoldStateOf(string place, string quest, QuestHoldCashRule.Status need) =>
        new(place, quest, need.Experience.Level, need.Experience.Short, need.NeedsCash ? need.Cash!.Value.Short : 0, need.NeedsCash ? need.Cash!.Value.For : null);

    private void EndCashIfFull(QuestHoldCashRule.Status need)
    {
        if (!_cashEnded && need.PackFull && need.Cash is { Holds: true })
        {
            _cashEnded = true;
            HoldWarn("hold: cash ends: no free slot or load capacity remains for the cash hold (hold:pack-full); the hold goes on for the experience alone");
        }
    }

    private bool _cashEnded;
    private GateCashRead? _cash;
    private string? _cashWhy;
    private double _cashAt = double.NegativeInfinity;
    private (int Items, int Burden, int Coins) _quotedPack;
    private HuntingGround? HuntGround => Context.Grounds.FirstOrDefault(g => g.InLandblocks(_quest.Hunt!.Landblock << 16));

    private protected override bool Collecting => Hunting && CurrentStep < _quest.Hunt?.HoldBeforeStep;

    private protected override QuestHoldCashRule.Status? HuntNeed => Hunting ? ReadNeed(out _) : null;

    // XP can arrive between a walk stop and its cast. Only the expensive sale quote is
    // throttled. Reprice immediately when loot enters the pack, even within that second.
    private QuestHoldCashRule.Status? ReadNeed(out string why)
    {
        var q = S.State.Self.Qualities;
        if (QuestHoldRead.Of(_quest, S.XpTable?.CharacterLevelXpList, q.TotalExperience, q.Level, out why, Rating.HerSheetLive.QuestXpModifier(q)) is not { } read)
        {
            return null;
        }

        if (S.State.OwnerFigures.CashOf(_quest.Key) is not { } want)
        {
            return new(read, null, false);
        }

        if (_cashEnded)
        {
            return new(read, _cash, true);
        }

        var load = Fighter.LootContext.Of(S.State);
        var pack = (S.State.Self.Inventory.Count, load.Burden, PurseView.CoinUnreadAsZero(S.State));
        if (S.Clock.Now - _cashAt >= 1 || pack != _quotedPack)
        {
            (_cashAt, _quotedPack) = (S.Clock.Now, pack);
            var counters = TripDesk.For(S.State).Reading(HuntGround ?? Context.Dungeon);
            if (counters.NextGateCash(S.State, read.Level, want, out var reason, Context.Spells, want.Pyreals is null ? Context.Facts.EarlySupplyGround?.Invoke(S, read.Level) : null) is { } quote)
            {
                _cash = quote;
            }
            else if (_cashWhy != reason)
            {
                _cashWhy = reason;
                HoldWarn($"hold: no cash read: {reason}: {(_cash is null ? "the hold lasts for the experience alone" : "using the last quote")}");
            }
        }

        var full = PackView.MainPackFree(S.State) <= 0 ||
            (load.Capacity > 0 && (long)load.Burden * 100 >= (long)load.Capacity * QuestHoldCashRule.CashLoadPercent);
        return new(read, _cash, full);
    }

    private void HoldWarn(string text) => Context.Log.Warn("station", string.Create(CultureInfo.InvariantCulture, $"[live {Name} t={S.Clock.Now:0.0}] {text}"));
}
