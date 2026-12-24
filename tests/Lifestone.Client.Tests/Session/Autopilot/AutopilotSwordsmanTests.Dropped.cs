using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>A station of the job that ends in the middle of his fight-back.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    /// <summary>The job drops a station without stepping it again, and the server would swing on: the attack is taken back in the same frame. The walk after it is <c>SwingFightBackTests</c>'.</summary>
    [Fact]
    public void A_station_the_job_drops_in_the_middle_of_a_fight_back_takes_his_attack_back()
    {
        const uint Creature = 0x80001001;
        var (w, hands) = AfterHisFirstJourney();
        var world = w.Trip.Vendor.R;
        var script = w.Factory.Script!;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.RungChange)
            {
                return script(spec);
            }

            var here = w.Trip.Vendor.State.Self.Position!.Value;
            var basis = ReducerHarness.Create(Creature, ReducerHarness.Stamps(), ReducerHarness.Position(here.CellId, here.Origin.X, here.Origin.Y + 2, here.Origin.Z), name: "Drudge Slinker");
            world.H.R.Reducer.OnCreateObject(world.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, ObjectDescriptionFlags = 0x10 } }, isUpdate: false);
            world.Api.UseShots(new OpenFloor());
            return new HarmHealStation().Start(w.Context());
        };
        var autopilot = w.Autopilot(Climb);
        FakeSend[] Of(FakeSendKind kind) => [.. world.H.Net.Of(kind)];

        w.Run(autopilot, _ => Of(FakeSendKind.MeleeAttack).Length > 0, 9000, _ =>
        {
            hands.Pump();
            if (world.H.State.Objects.TryGet(Creature, out var _))
            {
                world.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Slinker", 4, 0.01, 1, 4, false, 0));
            }
        });
        new AttackRig(world, 100).OwnMotion(AttackRig.SlashMed, Creature); // the server took it up: he swings
        world.Tick(0.1);
        Assert.Equal((1, 0), (Of(FakeSendKind.MeleeAttack).Length, Of(FakeSendKind.CancelAttack).Length));

        autopilot.Dispose();

        world.Tick(0.1);
        Assert.Single(Of(FakeSendKind.CancelAttack));
    }
}
