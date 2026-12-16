using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;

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
/// (<see cref="QuestStepLeg.DefendIfAttacked"/>), else walks to the next of the quest's own places in the dungeon with the walk's fight-back; each gain of experience is one line; the read after. It ends by name: <c>reached</c>,
/// <c>pack-full</c> (the cash part only: her load reached <see cref="QuestHoldCashRule.CashLoadPercent"/> of her capacity), <c>idle</c> (a WARN: <see cref="QuestHunt.IdleSeconds"/> with no creature in sight and no experience gained), <c>left-dungeon</c> or <c>walk-refused</c> (WARNs); the quest goes on to its way out in every case. Her vitals and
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

        if (Read(out var why) is not { } read)
        {
            HoldWarn($"hold: {why}: no hold; the quest goes on");
            yield break;
        }

        var dungeon = Context.Grounds.FirstOrDefault(g => g.InLandblocks(hunt.Landblock << 16));
        var place = dungeon?.Name ?? "the dungeon"; // a plain word for the HUD: a landblock no ground profile holds
        var questName = AutopilotPlain.Place(_quest.Name);
        Log(string.Create(c, $"hold: check before: level {q.Level}; {read} ({hunt.Source}; the hand-in: {_quest.Experience!.Source}); {(read.Holds ? $"she hunts {place} before the way out until the hand-in reaches level {read.Level}" : $"no hold: handing in reaches level {read.Level}")}"));
        var want = S.State.OwnerFigures.CashOf(_quest.Key); // the settings file's [QuestCash] line of this quest: no line, no cash hold
        var cashOn = want is not null;
        var counters = cashOn ? TripDesk.For(S.State).Reading(dungeon ?? Context.Dungeon) : null;
        var cash = CashRead(counters, read.Level, want, out var packFull);
        if (cashOn && cash is { } before)
        {
            Log($"hold: cash before: {before} (the settings file's [QuestCash] {_quest.Key} = {want}){(packFull ? "; her load is at the cash hold's line" : string.Empty)}");
        }

        if (cashOn && cash is { Holds: true } && packFull)
        {
            HoldWarn("hold: cash ends: her load is at the cash hold's line (hold:pack-full); the hold goes on for the experience alone");
            (cashOn, cash) = (false, null);
        }

        if (QuestHoldCashRule.Reason(cashOn, read, cash, packFull) == QuestHoldReason.None)
        {
            yield break;
        }

        var tour = TourOf(hunt);
        var idle = hunt.IdleSeconds!.Value;
        var clock = new QuestHoldClock(S.Clock.Now, q.TotalExperience);
        var (started, killsBefore, xpBefore) = (S.Clock.Now, Kills, q.TotalExperience);
        var next = NearestOf(tour);
        HoldNow = HoldStateOf(place, questName, read, cashOn ? cash : null);
        var cashLogged = cash?.Short ?? 0;
        var cashAt = S.Clock.Now;
        _said = (S.Clock.Now, AutopilotPlain.QuestHoldStory(HoldNow));
        Log(string.Create(c, $"hold: the tour is the quest's own {tour.Count} place(s) in {place}; the bound: {idle:0} s with no creature in sight and no experience gained"));
        string end;
        var packEnd = false;
        try
        {
            while (true)
            {
                yield return null; // every turn gives the frame back
                var now = S.Clock.Now;
                clock.Saw(LastSightAt);
                if (clock.Read(now, q.TotalExperience) is var rise and > 0)
                {
                    read = Read(out _) ?? read with { Experience = q.TotalExperience };
                    HoldNow = HoldStateOf(place, questName, read, cashOn ? cash : null);
                    Log(string.Create(c, $"hold: +{rise:N0} experience ({Kills - killsBefore} kill(s) in the hold, {now - started:0} s); {read}"));
                }

                if (cashOn && now - cashAt >= 1)
                {
                    cashAt = now;
                    cash = CashRead(counters, read.Level, want, out packFull) ?? cash;
                    if (cash is { } moved && moved.Short != cashLogged)
                    {
                        Log($"hold: cash: short {cashLogged:N0} -> {moved.Short:N0} ({Kills - killsBefore} kill(s) in the hold, {now - started:0} s); {moved}");
                        cashLogged = moved.Short;
                        HoldNow = HoldStateOf(place, questName, read, moved);
                    }

                    if (packFull && cash is { Holds: true })
                    {
                        HoldWarn("hold: cash ends: her load is at the cash hold's line (hold:pack-full); the hold goes on for the experience alone");
                        (cashOn, packEnd) = (false, true);
                        HoldNow = HoldStateOf(place, questName, read, null);
                    }
                }

                if (QuestHoldCashRule.Reason(cashOn, read, cash, packFull) == QuestHoldReason.None)
                {
                    end = packEnd ? "pack-full" : "reached";
                    break;
                }

                if (!Hunting)
                {
                    end = "left-dungeon";
                    HoldWarn(string.Create(c, $"hold: she left {place} (cell 0x{S.State.Self.Position?.CellId ?? 0:X8}) with {read.Short:N0} experience short: the hold ends (hold:left-dungeon); the quest goes on"));
                    break;
                }

                if (clock.Over(now, idle))
                {
                    end = "idle";
                    HoldWarn(string.Create(c, $"hold: {clock.Idle(now):0} s with no creature in sight and no experience gained (the bound {idle:0} s: {hunt.Source}): the hold ends with {read.Short:N0} experience short (hold:idle); the quest goes on"));
                    break;
                }

                if (LiveAttacker() != 0 || SeenTarget() != 0)
                {
                    foreach (var h in DefendIfAttacked()) { yield return h; }

                    continue;
                }

                if (tour.Count == 0)
                {
                    foreach (var h in Pause(1)) { yield return h; }

                    continue;
                }

                var (cell, at, name) = tour[next];
                next = (next + 1) % tour.Count;
                foreach (var h in TravelFightingBack(new TravelRequest(Destination(name, cell, at), TravelPurpose.Cell), "the hold's walk to " + name, optional: true)) { yield return h; }

                if (LastTravelFailure is { } refused)
                {
                    end = "walk-refused";
                    HoldWarn($"hold: the walk to {name} was refused ({refused}): the hold ends with {read.Short:N0} experience short (hold:walk-refused); the quest goes on");
                    break;
                }
            }
        }
        finally
        {
            HoldNow = null;
        }

        var cashShort = cashOn || packEnd ? cash?.Short ?? 0 : 0;
        _said = (S.Clock.Now, AutopilotPlain.QuestHoldOver(place, questName, read.Level, read.Short, cashShort, cash?.For));
        _read = string.Create(c, $"hold={end} short={read.Short}{(cash is null ? string.Empty : $" cash_short={cash.Value.Short}")}");
        Log(string.Create(c, $"hold: check after: {end}: {read}; +{q.TotalExperience - xpBefore:N0} experience, {Kills - killsBefore} kill(s) in {S.Clock.Now - started:0} s{(cash is { } after ? $"; {after}" : string.Empty)}"));
    }

    private static QuestHoldNow HoldStateOf(string place, string quest, QuestHoldRead read, GateCashRead? cash) =>
        new(place, quest, read.Level, read.Short, cash is { Holds: true } ? cash.Value.Short : 0, cash is { Holds: true } ? cash.Value.For : null);

    /// <summary>The cash read of the hold (<see cref="QuestHoldCashRule"/>), or null with no counters or no read (told once as a WARN with its TODO name); <paramref name="packFull"/> is her load at <see cref="QuestHoldCashRule.CashLoadPercent"/> of her capacity.</summary>
    private GateCashRead? CashRead(LogisticsCounters? counters, int level, QuestCashWant? want, out bool packFull)
    {
        packFull = false;
        if (counters is null || want is not { } asked)
        {
            return null;
        }

        var cash = counters.NextGateCash(S.State, level, asked, out var why);
        if (cash is null)
        {
            if (_cashWhy != why)
            {
                _cashWhy = why;
                HoldWarn($"hold: no cash read: {why}: the hold lasts for the experience alone");
            }

            return null;
        }

        var load = Fighter.LootContext.Of(S.State);
        packFull = load.Capacity > 0 && (long)load.Burden * 100 >= (long)load.Capacity * QuestHoldCashRule.CashLoadPercent;
        return cash;
    }

    private double _enoughAt = double.NegativeInfinity;
    private (bool Enough, bool CashShort) _enough;

    /// <inheritdoc />
    protected override bool HuntHasEnough => EnoughNow().Enough;

    /// <inheritdoc />
    protected override int LootLoadPercent => EnoughNow().CashShort ? QuestHoldCashRule.CashLoadPercent : 100;

    /// <summary>
    /// The hold's own read, made while she walks the quest's steps in its dungeon (once a second): enough when <see cref="QuestHoldCashRule.Reason"/> is none, the read the hold makes before the way out; the cash short while the
    /// quest's <c>[QuestCash]</c> line still holds her. Outside the dungeon, or with nothing read, neither.
    /// </summary>
    private (bool Enough, bool CashShort) EnoughNow()
    {
        var now = S.Clock.Now;
        if (now - _enoughAt < 1)
        {
            return _enough;
        }

        _enoughAt = now;
        _enough = (false, false);
        if (_quest.Hunt is not { } hunt || !Hunting || _quest.Experience is null || Read(out _) is not { } read)
        {
            return _enough;
        }

        var want = S.State.OwnerFigures.CashOf(_quest.Key);
        var counters = want is not null ? TripDesk.For(S.State).Reading(Context.Grounds.FirstOrDefault(g => g.InLandblocks(hunt.Landblock << 16)) ?? Context.Dungeon) : null;
        var cash = CashRead(counters, read.Level, want, out var packFull);
        _enough = (QuestHoldCashRule.Reason(want is not null, read, cash, packFull) == QuestHoldReason.None, want is not null && !packFull && cash is { Holds: true });
        return _enough;
    }

    private string? _cashWhy;

    private QuestHoldRead? Read(out string why) =>
        QuestHoldRead.Of(_quest, S.XpTable?.CharacterLevelXpList, S.State.Self.Qualities.TotalExperience, S.State.Self.Qualities.Level, out why);

    private void HoldWarn(string text) => Context.Log.Warn("station", string.Create(CultureInfo.InvariantCulture, $"[live {Name} t={S.Clock.Now:0.0}] {text}"));

    /// <summary>The quest's own places in the dungeon (its steps' places with a point, in file order, each once): the hold's tour, walked by the quest's steps already.</summary>
    private List<(uint Cell, Vector3 At, string Name)> TourOf(QuestHunt hunt)
    {
        var tour = new List<(uint, Vector3, string)>();
        foreach (var step in _quest.Steps)
        {
            if (step.Place is { Point: { } point } place && hunt.In(place.Cell) && !tour.Exists(t => t.Item1 == Cell(place.Cell) && t.Item2 == point))
            {
                tour.Add((Cell(place.Cell), point, place.Name));
            }
        }

        return tour;
    }

    /// <summary>The index of the tour's place nearest her (0 for an empty tour or no position); the places and she are in one landblock, so its local points are compared.</summary>
    private int NearestOf(List<(uint Cell, Vector3 At, string Name)> tour)
    {
        if (S.State.Self.Position is not { } here)
        {
            return 0;
        }

        var best = 0;
        var bestMetres = float.MaxValue;
        for (var i = 0; i < tour.Count; i++)
        {
            var d = Vector3.Distance(tour[i].At, here.Origin);
            if (d < bestMetres)
            {
                (best, bestMetres) = (i, d);
            }
        }

        return best;
    }
}
