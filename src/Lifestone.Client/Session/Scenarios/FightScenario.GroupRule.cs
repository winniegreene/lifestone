using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The group rule (<see cref="PullOnPurpose"/>) at the fight's own pick, for a role that swings: he goes to a creature only when, with his health and his stamina as they are now, he would outlast it and those its call wakes. One he leaves
/// alone neither drops a walk nor cuts a rest, and he rests for it while he is short of where a rest ends. A pull larger than any he survives there by the rating (<see cref="FightOptions.MostTogether"/>) he leaves alone unasked, and rests for none.
/// An attacker is fought back whatever the rule says. docs/hazzard.md, "How a hunt goes".
/// </summary>
public sealed partial class FightScenario : IStationSays
{
    /// <summary>The seconds an answer stands (Lifestone's own: the rest looks for a creature in sight four times in one).</summary>
    private const double GroupRuleSeconds = 1;

    private readonly Dictionary<uint, (double At, PullCall Call, string? Why)> _groupAnswers = [];
    private readonly List<WakeCreature> _groupMembers = [];
    private bool _groupLeftForNow; // the last pick left one alone that he may hold once he is rested
    private (double At, string Text)? _said;

    /// <summary>The rule's answer for the creatures one pull brings, the waker first, by the reads of whoever guards his life; null while he is not read.</summary>
    public Func<IGameSessionView, double, IReadOnlyList<WakeCreature>, PullAnswer?>? GroupRule { get; set; }

    (double At, string Text)? IStationSays.Said => _said;

    private bool AsksGroupRule(IGameSessionView session) => session.State.Policy.Swings.AsksGroupRule && GroupRule is not null && Swings(session);

    private bool LeavesAlone(IGameSessionView session, uint guid)
    {
        if (!AsksGroupRule(session))
        {
            return false;
        }

        if (_groupAnswers.TryGetValue(guid, out var last) && session.Clock.Now - last.At < GroupRuleSeconds)
        {
            return Leaves(last.Call);
        }

        ReadPulls(session);
        var waker = _pullCreatures.FindIndex(c => c.Guid == guid);
        return waker >= 0 && LeavesAlone(session, session.Clock.Now, waker, out _);
    }

    /// <summary>True when what waking the creature at <paramref name="waker"/> of the pulls brings is more than he holds now; <paramref name="forNow"/> is false for one he cannot beat from a full bar either.</summary>
    private bool LeavesAlone(IGameSessionView session, double clock, int waker, out bool forNow)
    {
        var c = _pullCreatures[waker];
        var known = _groupAnswers.TryGetValue(c.Guid, out var last);
        var call = last.Call;
        if (!known || clock - last.At >= GroupRuleSeconds)
        {
            WakeReach.PullMembers(_pullCreatures, waker, _groupMembers);
            var over = _options.MostTogether is { } most && _groupMembers.Count > most ? most : (int?)null;
            var answer = over is { } rated ? new PullAnswer(PullCall.Deadly, rated, _groupMembers.Count, $"the largest pull he survives there by its rating is {rated}", null) : GroupRule!(session, clock, _groupMembers);
            call = answer?.Call ?? PullCall.Unread;
            var why = $"group: {c.Name} 0x{c.Guid:X8}, {_groupMembers.Count} together: {(Leaves(call) ? "he leaves it alone as he is now" : "he takes them on")}: {answer?.Why ?? "he is not read"}";
            var said = Leaves(call) != (known && Leaves(last.Call));
            _groupAnswers[c.Guid] = (clock, call, said ? null : why);
            if (said)
            {
                _log.Info(LogCategory, why);
                _said = !Leaves(call) ? _said : (clock, over is { } came ? AutopilotPlain.MoreThanSheCameFor(c.Name, _groupMembers.Count, came) : AutopilotPlain.LeavesThemAlone(c.Name, _groupMembers.Count, call != PullCall.Deadly));
            }
        }

        forNow = call is PullCall.TooMany or PullCall.Losing;
        return Leaves(call);
    }

    /// <summary>Logs why he takes on the creature he goes to, where the log does not say it yet.</summary>
    private void SayTakenOn(uint guid)
    {
        if (_groupAnswers.TryGetValue(guid, out var last) && last.Why is { } why)
        {
            _log.Info(LogCategory, why);
            _groupAnswers[guid] = last with { Why = null };
        }
    }

    // A race that is not read keeps him from no fight: a creature with no facts is met as it comes
    private static bool Leaves(PullCall call) => call is PullCall.TooMany or PullCall.Losing or PullCall.Deadly;
}
