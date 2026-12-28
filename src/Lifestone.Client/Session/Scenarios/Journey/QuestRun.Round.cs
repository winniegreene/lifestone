using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A walk that asks for the buff bot's round (<see cref="QuestRound"/>; docs/session.md section 58). With less of the round left than it asks she does not set out: the errand ends by name, and a later call goes on from
/// what she holds.
/// </summary>
public sealed partial class QuestRun
{
    /// <summary>The stop of a walk or a wait that asks for more of the buff bot's round than stands on her.</summary>
    public const string RoundShort = "round:short";

    /// <summary>Before the walk of <paramref name="step"/> to <paramref name="place"/>: nothing is asked of one who stands there already (the second thing from one corpse).</summary>
    private void RoundForTheWalk(QuestStep step, QuestPlace place)
    {
        var here = Here();
        if (QuestRound.SecondsFor([_quest], Context.Routes, here.CellId, place.Cell, step.RoundSeconds) is > 0 and var seconds && !(here.CellId >> 16 == place.Cell >> 16 && place.Point is { } point && Vector3.Distance(here.Origin, point) <= SearchMetres))
        {
            RequireRound(step.What, seconds, left => AutopilotPlain.RoundTooShort(step.What, left));
        }
    }

    /// <summary>Before the wait of the pick-up <paramref name="step"/> for its creature: the round has to last the wait and, after it, what the walk there asked for.</summary>
    private void RoundForTheWait(QuestStep step, string creature, int waitSeconds)
    {
        if (step.Index > 0 && _quest.Steps[step.Index - 1].RoundSeconds is { } seconds)
        {
            RequireRound($"the wait for {creature}", waitSeconds + seconds, left => AutopilotPlain.RoundTooShortToWait(creature, left));
        }
    }

    private void RequireRound(string what, int seconds, Func<double, string> sentence)
    {
        var profile = BuffBotWire.ForRecipient(Context.Facts.BuffBotProfile, S.State.Self.Name);
        var left = BuffBotRule.SecondsLeft(profile, S.State.Self.Qualities, S.Clock.Now);
        var read = string.Create(CultureInfo.InvariantCulture, $"every line of '{profile.Key}' stands for {left:0} s more at the least, and {what} asks for {seconds}");
        if (left >= seconds)
        {
            Log("round: it lasts: " + read);
            return;
        }

        Say(sentence(left));
        Stop(RoundShort, read);
    }
}
