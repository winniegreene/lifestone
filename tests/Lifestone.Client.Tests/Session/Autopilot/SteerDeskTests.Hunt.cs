using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt order through the desk over the climb (docs/instructions.md sections 3, 6 and 16): a model's "hunt this dungeon until level N" reports from its take to its end by name while the run moves to the ground and back by
/// normal rung changes; and a trophy job that falls due while a hunt steers shows in the live picture, its line logged once, while the bounded hunt stands. Every ground, level and count is a test argument over the scripted world.
/// </summary>
public sealed partial class SteerDeskTests
{
    private static JsonObject HuntItem(string ground, string until, int n) => new() { ["do"] = "hunt", ["ground"] = ground, ["until"] = until, ["n"] = n };

    [Fact]
    public void The_proof_a_model_orders_a_hunt_in_a_dungeon_until_a_level_and_its_item_reports_to_its_end_by_name()
    {
        const string ground = LeaseLadderTests.Quarters;
        const int to = LeaseLadderTests.Level + 1; // one level up: she earns it on the hunt's ground
        AutopilotMoveOnLoopTests.Climb? climb = null;
        var leveled = false;
        var rig = new DeskRig(output, observeOnly: true, orders: true, host: o => climb = LeaseLadderTests.Climb(o, onKill: (w, _) =>
        {
            // the level-up at a scripted kill on the hunt's ground, after its first kill there
            if (!leveled && climb is { Ground.Key: ground, Options.Leases.Current: { Phase: LeasePhase.On, Kills: >= 1 } })
            {
                leveled = true;
                w.Level(to);
            }
        }));
        var c = rig.Climb!;
        c.Press();
        Assert.True(Frames(rig, () => c.FightsOn(LeaseLadderTests.Abode)), "she never fought on her own rung's ground");

        Send(rig, "m1", SteerKinds.Instruct, Body(HuntItem(ground, "level", to)), 1);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal("hunt", rig.Report("m1").GetProperty("evidence").GetProperty("items")[0].GetProperty("do").GetString());
        var waiting = Assert.Single(rig.Status.GetProperty("desk").GetProperty("waiting").EnumerateArray());
        Assert.Equal(("m1.1", "hunt " + ground + " level " + to.ToString(System.Globalization.CultureInfo.InvariantCulture)), (waiting.GetProperty("id").GetString(), waiting.GetProperty("line").GetString())); // the item bound to its chat line

        var ended = Frames(rig, () => rig.Result("m1").State != "running" && c.Grounds.Count >= 3, 30000);
        c.Print();
        Assert.True(ended, "the envelope never ended: " + string.Join(" | ", ItemEvents(rig)));

        // the item: taken (the lease armed), on its ground, then done by the level read; the envelope done
        Assert.True(leveled, "she was never levelled on the hunt's ground");
        var moves = ItemEvents(rig, "m1.1");
        Assert.Equal(["m1.1 hunt: running:waiting", $"m1.1 hunt: running:lease-armed:{ground}", $"m1.1 hunt: running:lease-on:{ground}", $"m1.1 hunt: done:hunt:{ground}:level"], moves);
        Assert.Equal(("done", $"hunt:{ground}:level"), rig.Result("m1.1"));
        Assert.StartsWith($"level {to} of {to} (PropertyInt 25)", rig.Report("m1.1").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.True(rig.View.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level) && level == to);
        Assert.Equal(("done", "done"), rig.Result("m1"));
        Assert.Null(rig.Orders.Lease);

        // the run: to the hunt's ground by a normal rung change, then back to her own rung by another, read at the level she earned there (the ladder's rung for it)
        var own = LadderLoader.WarMage.RungFor(to);
        Assert.Equal([LeaseLadderTests.Abode, ground, own.GroundKey!], c.Grounds);
        Assert.Single(c.Lines, l => l.StartsWith($"autopilot stop=rung-moved:{LadderLoader.WarMage.RungFor(LeaseLadderTests.Level).Key}: the ordered hunt m1.1 hunts {ground} ", StringComparison.Ordinal)); // the way there, by her rung at the take
        Assert.Single(c.Lines, l => l.StartsWith($"autopilot stop=rung-moved:{own.Key}: ", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith($"ladder: move-on: level {to}: the ordered hunt on {ground} is over: back to her own rung: rung {own.Key} ", StringComparison.Ordinal));
        Assert.Empty(c.Stopped);
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode);
    }

    /// <summary>A level inside the Female Tusk's stand (tusker-burrow.json), as the ordered rung's tests stand her: a test argument the profile's stand is read to hold.</summary>
    private const int TuskLevel = 18;

    [Fact]
    public void A_trophy_job_due_under_a_hunt_shows_in_the_picture_as_displaced_and_due_its_line_logged_once_and_the_hunt_stands()
    {
        const string ground = "tusker-cave"; // a ground the order may name at her level: the ordered rung's tests read it steering
        var quest = TrophyQuestTests.TuskFemale();
        var stand = GroundCatalog.Get("tusker-burrow").Hunt!.Pulls.Select(p => p.Stand).First(s => s?.Quest == quest.Key)!;
        Assert.InRange(TuskLevel, stand.FromLevel, stand.ToLevel);

        var selection = LadderQuestSelection.Parse(quest.Key, QuestCatalog.All, out _)!;
        var rig = new DeskRig(output, observeOnly: true, orders: true, host: o =>
        {
            var climb = new AutopilotMoveOnLoopTests.Climb(o, tripFirst: false, level: TuskLevel, withOptions: x => x with { LadderQuests = true, QuestSelection = selection }, trophyQuests: [quest]);
            foreach (var line in GroundCatalog.Get(ground).Supplies.Stock)
            {
                climb.World.Trip.Own(line.Name, line.Wcid, VendorRig.MiscType, 1, (ushort)line.Keep);
            }

            return climb;
        });
        var c = rig.Climb!;
        var lease = new HuntLease("t1", ground, new HuntUntil(HuntUntilKind.Kills, 500), rig.View.Clock.Time.GetUtcNow());
        c.Options.Leases.Arm(lease); // armed before the press, as the take arms it: the dial's start builds the run on its ground
        c.Press();
        var fought = Frames(rig, () => c.FightsOn(ground) && lease.Kills >= 1 && LeaseLadderTests.Count(c, "ladder: check before (cycle ") >= 2, 8000); // two cycle checks, each a rung read under the hunt
        c.Print();
        Assert.True(fought, "she never fought on the hunt's ground");

        var job = RungOwner.JobPrefix + quest.Key;
        var scenario = rig.Logic.Scenario!;
        Assert.Equal(("order-hunt:t1", job), (scenario.RungReason, scenario.RungDisplaced));
        Assert.Equal([ground], c.Grounds); // the hunt stands: no rung change for the job
        Assert.True(lease.Steers);
        Assert.Contains(c.Lines, l => l.StartsWith("ladder: rung: asked by the cycle's check: ", StringComparison.Ordinal) && l.EndsWith($"reason=order-hunt:t1 ordered=t1@{ground}:steers displaced={job}", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l == $"autopilot order: t1 hunt {ground}: a trophy job is due ({job}): the bounded hunt stands (owner decision 7)"); // once over every read while it stays the same

        // the desk's picture: the rung's reason and what it displaced, and the lease's due job
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var status = rig.Status;
        var rung = status.GetProperty("rung");
        Assert.Equal(("order-hunt:t1", job), (rung.GetProperty("reason").GetString(), rung.GetProperty("displaced").GetString()));
        var picture = status.GetProperty("queue").GetProperty("lease");
        Assert.Equal(("t1", ground, "on", job), (picture.GetProperty("id").GetString(), picture.GetProperty("ground").GetString(), picture.GetProperty("phase").GetString(), picture.GetProperty("due").GetString()));
        Assert.Equal(JsonValueKind.Number, picture.GetProperty("kills").ValueKind);
    }
}
