using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>The hold as the HUD tells it, read from the live state at each change.</summary>
/// <param name="Place">The dungeon's name as its ground profile writes it.</param>
/// <param name="Quest">The quest's name as its file writes it.</param>
/// <param name="Level">The level the hand-in is to reach.</param>
/// <param name="Short">The experience still to earn before the hand-in reaches it.</param>
public sealed record QuestHoldNow(string Place, string Quest, int Level, long Short);

/// <summary>
/// The quest's hold (<see cref="QuestHunt.HoldBeforeStep"/>; docs/session.md section 80, "A hunt in the quest's dungeon"): before the way out, she hunts the dungeon until handing the quest in would bring her to its ladder's
/// <c>before_level</c> (<see cref="QuestHoldRead"/>). Check, act, check: the read before (her experience, the hand-in's, the level's total from the xp table, what is short); each turn she fights what attacks her or what she sees
/// (<see cref="QuestStepLeg.DefendIfAttacked"/>), else walks to the next of the quest's own places in the dungeon with the walk's fight-back; each gain of experience is one line; the read after. It ends by name: <c>reached</c>,
/// <c>idle</c> (a WARN: <see cref="QuestHunt.IdleSeconds"/> with no creature in sight and no experience gained), <c>left-dungeon</c> or <c>walk-refused</c> (WARNs); the quest goes on to its way out in every case. Her vitals and
/// retreat rules are the walk's and the fight's, unchanged.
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

        var place = Context.Grounds.FirstOrDefault(g => g.InLandblocks(hunt.Landblock << 16))?.Name ?? "the dungeon"; // a plain word for the HUD: a landblock no ground profile holds
        var questName = AutopilotPlain.Place(_quest.Name);
        Log(string.Create(c, $"hold: check before: level {q.Level}; {read} ({hunt.Source}; the hand-in: {_quest.Experience!.Source}); {(read.Holds ? $"she hunts {place} before the way out until the hand-in reaches level {read.Level}" : $"no hold: handing in reaches level {read.Level}")}"));
        if (!read.Holds)
        {
            yield break;
        }

        var tour = TourOf(hunt);
        var idle = hunt.IdleSeconds!.Value;
        var clock = new QuestHoldClock(S.Clock.Now, q.TotalExperience);
        var (started, killsBefore, xpBefore) = (S.Clock.Now, Kills, q.TotalExperience);
        var next = NearestOf(tour);
        HoldNow = new QuestHoldNow(place, questName, read.Level, read.Short);
        _said = (S.Clock.Now, AutopilotPlain.QuestHoldStory(HoldNow));
        Log(string.Create(c, $"hold: the tour is the quest's own {tour.Count} place(s) in {place}; the bound: {idle:0} s with no creature in sight and no experience gained"));
        string end;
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
                    HoldNow = HoldNow with { Short = read.Short };
                    Log(string.Create(c, $"hold: +{rise:N0} experience ({Kills - killsBefore} kill(s) in the hold, {now - started:0} s); {read}"));
                }

                if (!read.Holds)
                {
                    end = "reached";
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

        _said = (S.Clock.Now, AutopilotPlain.QuestHoldOver(place, questName, read.Level, read.Short));
        _read = string.Create(c, $"hold={end} short={read.Short}");
        Log(string.Create(c, $"hold: check after: {end}: {read}; +{q.TotalExperience - xpBefore:N0} experience, {Kills - killsBefore} kill(s) in {S.Clock.Now - started:0} s"));
    }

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
