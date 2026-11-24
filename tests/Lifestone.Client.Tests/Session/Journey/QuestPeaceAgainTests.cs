using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-peace-asked-again</c>, docs/session.md section 148): a peace check that another's stance change broke is asked again, by name, and does not fail the step. Run 8 (2026-11-20 UTC): the quest's peace was confirmed
/// at 18:46:50.247 (<c>action #779 SetCombatMode (Host) Confirmed ... combat mode 8 -> 1</c>), the vitals guard entered the magic mode for Heal Self at 18:46:50.814 (<c>#780 SetCombatMode (Automation) ... 1 -> 8</c>) while
/// the survival layer held the station, and at 18:47:02.015 the check failed (<c>peace: the combat mode is 8 after asking for peace</c>): the stone fetch that had picked its stone up (+79,007 experience) was scored failed.
/// The leg here is the shared step runners' peace (<see cref="QuestStepLeg"/>, the quest station's and the Academy's); the rig answers each mode change as ACE does, and the guard's change lands while the leg is held.
/// </summary>
public sealed class QuestPeaceAgainTests
{
    /// <summary>A leg that asks for peace and nothing else.</summary>
    private sealed class PeaceLeg(JourneyContext context) : QuestStepLeg("peace-test", context)
    {
        protected override IEnumerable<ActionHandle?> Script()
        {
            foreach (var h in PeaceMode()) { yield return h; }
        }
    }

    /// <summary>Runs the peace with the rig answering by hand: ours 8 -> 1, then (when <paramref name="guard"/>) the guard's 1 -> 8 in the same frame, before the leg reads the mode again; a second ask is answered 8 -> 1.</summary>
    private static (PeaceLeg Leg, QuestRig Rig, ActionHandle? Guard) Run(bool guard)
    {
        var rig = new QuestRig { ModeIgnored = true };
        rig.R.CombatModeIs(CombatModes.Magic);
        rig.R.Tick();
        var leg = new PeaceLeg(rig.Context());
        var answered = 0;
        ActionHandle? guardAsk = null;
        rig.Run(leg, 60, pump: () =>
        {
            var peaceAsks = rig.Acts.Count(a => a == "mode:1");
            if (peaceAsks <= answered)
            {
                return;
            }

            answered = peaceAsks;
            rig.R.CombatModeIs(CombatModes.NonCombat); // ACE: 8 -> 1
            rig.R.Tick();
            if (guard && answered == 1)
            {
                guardAsk = rig.R.Api.SetCombatMode(CombatMode.Magic, ActionSource.Automation); // the vitals guard: the magic mode for Heal Self
                rig.R.Tick();
                rig.R.CombatModeIs(CombatModes.Magic); // ACE: 1 -> 8
                rig.R.Tick();
            }
        });
        return (leg, rig, guardAsk);
    }

    [Fact]
    public void A_peace_a_guards_stance_change_broke_is_asked_again_by_name_and_holds()
    {
        var (leg, rig, guard) = Run(guard: true);

        Assert.Equal(ActionOutcomeKind.Confirmed, guard?.Outcome?.Kind);
        Assert.True(leg.Ok, string.Join(" | ", rig.Lines("peace")));
        Assert.Empty(rig.Lines("CHECK FAILED"));
        Assert.Equal(CombatModes.NonCombat, rig.R.H.State.Self.Qualities.CombatMode);
        Assert.Equal(2, rig.Acts.Count(a => a == "mode:1")); // asked twice
        var again = Assert.Single(rig.Lines("peace: recovery=peace-again: peace was asked"));
        Assert.Contains($"then action #{guard!.Id} SetCombatMode (Automation", again, StringComparison.Ordinal);
        Assert.Contains("(m6-peace-asked-again)", again, StringComparison.Ordinal);
    }

    [Fact]
    public void A_peace_no_one_else_changed_is_asked_once()
    {
        var (leg, rig, _) = Run(guard: false);

        Assert.True(leg.Ok);
        Assert.Single(rig.Acts, a => a == "mode:1");
        Assert.Empty(rig.Lines("recovery=peace-again"));
    }
}
