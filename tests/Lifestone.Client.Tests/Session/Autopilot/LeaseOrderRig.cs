using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The command runner over a climb, as the play host wires it (docs/instructions.md section 4): the registry's own rows, the dial as the runner sees it, and the run's end offered to the runner first. A test ticks it after each
/// frame by <see cref="AutopilotMoveOnLoopTests.Climb.Run"/>'s <c>each</c>.
/// </summary>
internal static class LeaseOrderRig
{
    /// <summary>The runner over <paramref name="c"/>'s dial, with <paramref name="book"/> as the host binds it (null: none); the dial's <see cref="AutopilotHostLogic.AfterRun"/> is its <see cref="CommandRunner.ClaimEnd"/>.</summary>
    public static CommandRunner Orders(AutopilotMoveOnLoopTests.Climb c, OrderBookBinding? book = null)
    {
        var runner = new CommandRunner(CommandRegistry.Default, Dial(c), c.World.Trip.Context().Log, book);
        c.Logic.AfterRun = runner.ClaimEnd;
        return runner;
    }

    /// <summary>
    /// A rig setting: every caster <paramref name="c"/>'s climber holds is appraised already, so a run's start-up audit restores her worn set with no appraisal asked of the scripted server (which answers none, so each would wait out its
    /// own time-out) and the run's first safe point lands in its first frames.
    /// </summary>
    public static void Appraised(AutopilotMoveOnLoopTests.Climb c)
    {
        var state = c.World.Trip.Vendor.State;
        foreach (var caster in state.Objects.All.Where(o => o.Weenie.WeenieClassId == Caster).ToList())
        {
            state.Appraisals.Add(Mage.KeepAsideRuleTests.Answer(caster.Guid), 0);
        }
    }

    /// <summary>The wand's weenie the climb's world gives her, in the hands and as a spare (<see cref="AutopilotMoveOnLoopTests.Climb.ClimberWorld"/>).</summary>
    private const uint Caster = 31336;

    /// <summary>The dial as the runner sees it over <paramref name="c"/>: the host's press and its /stop where she stands.</summary>
    public static DialCommandTarget Dial(AutopilotMoveOnLoopTests.Climb c) => new(
        c.Logic,
        () => c.World.Trip.View,
        person =>
        {
            c.Logic.Toggle(c.World.Trip.View, person ? null : "steer");
            return "pressed";
        },
        via => c.Logic.StopHere(c.World.Trip.View, via));
}
