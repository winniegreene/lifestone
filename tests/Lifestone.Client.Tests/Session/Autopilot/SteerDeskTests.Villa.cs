using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The villa order through the desk over the climb (docs/instructions.md section 3, the villa row): a model's <c>instruct</c> of the villa's next step runs one step and reports it by the station's own line; a step not yet due
/// holds the item by name in the live picture until the world makes one due; and at the purchase every model role is refused by name with its TODO, nothing sent. The climb is the hunt's (<see cref="LeaseLadderTests.Climb"/>),
/// fighting on her own rung's ground; the villa stations are scripted (<see cref="VillaRig"/>), and every count, wcid and level is <see cref="VillaFacts"/>'s, <see cref="WritFacts"/>'s or the trade notes'.
/// </summary>
public sealed partial class SteerDeskTests
{
    private static JsonObject VillaItem(string until) => new() { ["do"] = "villa", ["until"] = until };

    /// <summary>Drops an <c>instruct</c> the MCP's own builder wrote, issued now by <paramref name="by"/>, guarded by the scripted player's guid (<see cref="AsPlayer"/>).</summary>
    private static void VillaSend(DeskRig rig, string id, JsonObject body, int sequence, string by = "director")
    {
        var now = rig.View.Clock.Time.GetUtcNow();
        rig.Disk.Drop($"{sequence}-{id}.json", SteerEnvelope.Text(id, SteerKinds.Instruct, body, by, "the villa tests", now, 60, VendorRig.Player, boot: null, dryRun: false), now);
    }

    /// <summary>The desk over the climb, its villa stations scripted into <paramref name="steps"/> (<paramref name="work"/> at each one's first frame), <paramref name="world"/> set before the press; pressed and fighting on her own rung's ground.</summary>
    private DeskRig VillaDesk(List<string> steps, Action<AutopilotRig.ApWorld>? world = null, Action<string>? work = null)
    {
        var rig = new DeskRig(output, observeOnly: true, orders: true, host: o =>
        {
            var c = LeaseLadderTests.Climb(o);
            VillaRig.Stations(c.World, steps, work: work);
            world?.Invoke(c.World);
            return c;
        });
        AsPlayer(rig); // the scripted server's pack is the scripted player's: what the test puts in it later is hers
        var c = rig.Climb!;
        c.Press();
        Assert.True(Frames(rig, () => c.FightsOn(LeaseLadderTests.Abode)), "she never fought on her own rung's ground");
        return rig;
    }

    [Fact]
    public void The_proof_a_models_villa_order_runs_the_schedules_next_step_once_and_its_item_reports_the_stations_line()
    {
        var steps = new List<string>();
        PlainNow? during = null;
        DeskRig rig = null!;
        rig = VillaDesk(steps, VillaRig.StonesHeld, work: _ => during = rig.Logic.Scenario!.Plain);
        VillaRig.NoHouse(rig.World); // the server's answer: no house; the stones held make the hand-in the schedule's next step
        Assert.Empty(steps);

        VillaSend(rig, "m1", Body(VillaItem("step")), 1);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        var waiting = Assert.Single(rig.Status.GetProperty("desk").GetProperty("waiting").EnumerateArray());
        Assert.Equal(("m1.1", "villa step"), (waiting.GetProperty("id").GetString(), waiting.GetProperty("line").GetString())); // the item bound to its chat line

        var ended = Frames(rig, () => rig.Result("m1").State != "running", 30000);
        rig.Climb!.Print();
        Assert.True(ended, "the envelope never ended: " + string.Join(" | ", ItemEvents(rig)));
        Frames(rig, () => false, 400); // past its end: no second villa station follows it

        Assert.Equal([WritHandInStation.StationName], steps); // one villa station made, and no other after it
        Assert.Equal(("done", "villa:" + WritHandInStation.StationName), rig.Result("m1.1"));
        Assert.Contains("villa: ended step=writ-hand-in ok=yes reason=bought", rig.Report("m1.1").GetProperty("detail").GetString(), StringComparison.Ordinal); // the station's own line
        Assert.Equal(("done", "done"), rig.Result("m1"));
        var moves = ItemEvents(rig, "m1.1");
        Assert.Equal("m1.1 villa: running:waiting", moves.First());
        Assert.Equal("m1.1 villa: done:villa:writ-hand-in", moves.Last());

        // the HUD named the ordered step while it ran (docs/session.md section 212)
        var words = AutopilotPlain.VillaWords(VillaStep.WritHandIn)!.Value;
        Assert.Equal((words.Doing, AutopilotPlain.Ordered), (during?.Doing, during?.Why));
    }

    [Fact]
    public void A_villa_item_with_no_step_due_is_held_by_name_in_the_picture_and_its_report_until_the_world_makes_a_step_due()
    {
        var steps = new List<string>();
        var rig = VillaDesk(steps, VillaRig.OwnedNothingDue);
        VillaSend(rig, "m1", Body(VillaItem("step")), 1);
        Frames(rig, () => false, 40);

        const string Held = "held:" + VillaOrderRule.PacePrefix + VillaOrderRule.NothingDue;
        Assert.Equal(("running", Held), rig.Result("m1.1"));
        var detail = rig.Report("m1.1").GetProperty("detail").GetString()!;
        Assert.StartsWith("no villa step is due now: the writ pace ", detail, StringComparison.Ordinal);
        foreach (var step in new[] { VillaStep.Rent, VillaStep.Purchase, VillaStep.WritHandIn, VillaStep.Storage })
        {
            Assert.Contains(VillaSchedule.Name(step) + ": ", detail, StringComparison.Ordinal); // each weighed step by name with its token
        }

        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var queue = rig.Status.GetProperty("queue");
        var next = Assert.Single(queue.GetProperty("next").EnumerateArray());
        Assert.Equal(("m1.1", Held), (next.GetProperty("id").GetString(), next.GetProperty("name").GetString()));
        Assert.Equal(1, queue.GetProperty("held").GetProperty(VillaOrderRule.PacePrefix + VillaOrderRule.NothingDue).GetInt32());
        Assert.Empty(steps); // she does not move for a hold

        // the change that makes a step due: two stones in the pack; the hold is read again at once and the hand-in runs
        VillaRig.Stones(rig.World);
        Assert.Equal(WritFacts.StonesPerWrit, VillaReads.Stones(rig.View.State, [])); // the change landed in her packs
        Assert.True(Frames(rig, () => rig.Result("m1").State != "running", 30000), "the envelope never ended: " + string.Join(" | ", ItemEvents(rig)));
        Assert.Contains(rig.World.Lines, l => l.StartsWith("villa: order m1.1: run writ-hand-in: ", StringComparison.Ordinal)); // the hold read again on the change
        Assert.Equal(("done", "villa:" + WritHandInStation.StationName), rig.Result("m1.1"));
        Assert.Equal([WritHandInStation.StationName], steps);
        Assert.Contains($"m1.1 villa: running:{Held}", ItemEvents(rig, "m1.1"));
    }

    [Theory]
    [InlineData("director")]
    [InlineData("owner")]
    public void At_the_purchase_a_models_villa_item_by_any_role_is_refused_not_built_with_its_todo_and_nothing_is_sent(string by)
    {
        var steps = new List<string>();
        var rig = VillaDesk(steps);
        VillaRig.PriceHeld(rig.World); // the whole price in her packs at the block's level: the purchase is the schedule's next step
        VillaRig.NoHouse(rig.World);
        Assert.Equal(VillaSchedule.FromLevel, rig.View.State.Self.Qualities.Level); // the level PriceHeld stands at

        VillaSend(rig, "m1", Body(VillaItem("step")), 1, by);
        VillaSend(rig, "m2", Body(VillaItem("owned")), 2, by);
        rig.Turn();
        Frames(rig, () => rig.Result("m1").State != "running" && rig.Result("m2").State != "running", 400);

        foreach (var id in new[] { "m1.1", "m2.1" })
        {
            Assert.Equal(("refused", VillaOrderRule.PurchaseToken), rig.Result(id));
            var detail = rig.Report(id).GetProperty("detail").GetString()!;
            Assert.StartsWith($"TODO({VillaOrderRule.PurchaseTodo}): ", detail, StringComparison.Ordinal);
            Assert.Contains("no model order runs it", detail, StringComparison.Ordinal);
            Assert.Single(rig.World.Lines, l => l.StartsWith($"villa: order {id}: TODO({VillaOrderRule.PurchaseTodo}): ", StringComparison.Ordinal)); // the loud stub's warning, once
        }

        Frames(rig, () => false, 400);
        Assert.Empty(steps); // no villa station was made
        Assert.Equal(0, rig.World.Trip.Vendor.Sent(FakeSendKind.BuyHouse));
        Assert.Null(rig.Orders.Active);
    }
}
