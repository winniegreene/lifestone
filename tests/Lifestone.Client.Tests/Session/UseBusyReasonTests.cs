using Lifestone.Client.Movement;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// <see cref="IActionApi.UseBusyReason"/> (docs/session.md section 147.3): a pick-up's chain keeps a Use waiting only until ACE's own end of it, <c>EnqueuePickupDone</c>'s one pick-up motion after the return stance
/// (Player_Inventory.cs:765-787 @95ef426d), while the Inventory lane still holds the next move for its longer chain.
/// </summary>
public sealed class UseBusyReasonTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Player = WorldActionRig.Player;
    private const uint Corpse = 0x80000201;
    private const uint CorpseItem = 0x80000211;
    private uint _event = 100;

    private WorldActionRig Rig(bool herTable)
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(WorldActionRig.Staff, 0)], []);
        r.Item(WorldActionRig.Staff, Player);
        if (herTable)
        {
            var motions = new DatAnimationSource(fixture.Dats);
            r.Api.MotionTableLookup = motions.GetMotionTable;
            r.Api.Animations = motions;
            r.H.R.Reducer.OnCreateObject(
                r.H.R.Context,
                ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Gravity, motionTable: OfflineWalker.HumanMotionTableId),
                isUpdate: true);
            r.Tick();
            Assert.True(r.Api.HandsLoading!.Wait(TimeSpan.FromSeconds(30)), "her motion table decoded within 30 s");
            r.Tick();
        }

        var basis = ReducerHarness.Create(Corpse, ReducerHarness.Stamps(), null, name: "Corpse of Tusker");
        r.H.R.Reducer.OnCreateObject(r.H.R.Context, basis, isUpdate: false);
        r.H.R.Reducer.OnViewContents(r.H.R.Context, new GameEventHeader(Player, ++_event, GameEventTypes.ViewContents), new ViewContentsEvent(Corpse, [new ViewContentsEntry(CorpseItem, 0)]));
        r.Item(CorpseItem, Corpse);
        r.Tick();
        return r;
    }

    // The pick-up from the open corpse, its 0022 and the own return stance in the same tick (capture C2: the F74C 31 ms after the 0022).
    private static void PickUpLands(WorldActionRig r)
    {
        var pick = r.Api.PickUp(CorpseItem, 0, 0, ActionSource.Automation);
        r.Tick();
        r.Tick(1.35);
        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, CorpseItem, Player, 0, 0));
        r.H.R.Bus.Publish(new ObjectMotionChanged(Player, true, false, new ServerMotionState { MovementType = MovementType.Interpreted }));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, pick.Outcome!.Value.Kind);
    }

    [RequiresDatsFact]
    public void A_pick_ups_chain_keeps_a_use_waiting_only_until_ACEs_EnqueuePickupDone_ends_it()
    {
        var r = Rig(herTable: true);
        Assert.Equal(0.733, r.Api.PickUpReturnSeconds()!.Value, 3); // the human table's Pickup reach in NonCombat, the longest of the five
        PickUpLands(r);

        r.Tick(0.733 + ActionPolicy.BusyChainMarginSeconds - 0.05);
        Assert.Contains("return motion", r.Api.UseBusyReason, StringComparison.Ordinal);
        r.Tick(0.1);
        Assert.Null(r.Api.UseBusyReason);
        Assert.NotNull(r.Api.ActionBusyReason); // the lane still holds the next move: 1.35 s and the margin after the return stance
    }

    [Fact]
    public void Without_her_motion_table_a_use_waits_out_the_lanes_whole_hold_and_says_so_once()
    {
        var r = Rig(herTable: false);
        PickUpLands(r);

        r.Tick(1.0);
        Assert.Equal(r.Api.ActionBusyReason, r.Api.UseBusyReason);
        Assert.NotNull(r.Api.UseBusyReason);
        _ = r.Api.UseBusyReason;
        Assert.Equal(1, r.H.R.Log.Lines.Count(l => l.Contains("TODO(m6-loot-open-pickup-length)", StringComparison.Ordinal)));
        r.Tick(ActionPolicy.BusyChainContainerSeconds);
        Assert.Null(r.Api.UseBusyReason);
    }
}
