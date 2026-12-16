using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The pack sort of the start-up audit and of the known state after a death puts the side column in order after its item moves (<see cref="PackSorter"/>, <see cref="SideColumn"/>): each move is a GameAction 0x0019 into the
/// player at its place, checked by the place ACE's 0x0022 puts it at; a refused move is counted and the next one is sent. The server's answers are ACE's bytes, written by the test.
/// </summary>
public sealed class PackSorterColumnTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint PackA = 0x80000021, PackB = 0x80000022, PackC = 0x80000023, Focus1 = 0x80000031, Focus2 = 0x80000032;

    /// <summary>Three empty packs with two foci between them, as a bought pack and a corpse's take-back leave the column: PackC, the third, is the review pack by slot order.</summary>
    private static WorldActionRig Rig()
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(PackA, 1), new ContentDesc(Focus1, 2), new ContentDesc(PackB, 1), new ContentDesc(Focus2, 2), new ContentDesc(PackC, 1)]);
        foreach (var guid in (uint[])[PackA, PackB, PackC, Focus1, Focus2])
        {
            r.Item(guid, Player);
        }

        return r;
    }

    private static PackSorter Sorter(RecordingLogSink log) => new(new PackRules(null, new PackMemory()), _ => false, _ => false, log, "test", "the start-up audit");

    private static uint[] Column(WorldActionRig r) => [.. r.H.State.Self.Inventory.SidePacks.Select(e => e.Guid)];

    [Fact]
    public void The_foci_go_to_the_top_one_move_each_checked_by_the_place_ACE_answers()
    {
        var r = Rig();
        var view = new RigView(r);
        var sorter = Sorter(new RecordingLogSink());

        Assert.True(sorter.Step(view));
        r.Tick();
        var first = Assert.Single(r.H.Net.Of(FakeSendKind.PutItemInContainer));
        Assert.Equal((Focus1, 0, Player.ToString("X8")), (first.Guid, first.Index, first.Target));

        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Focus1, Player, 0, 2));
        r.Tick();
        Assert.True(sorter.Step(view));
        r.Tick();
        var second = r.H.Net.Of(FakeSendKind.PutItemInContainer).Last();
        Assert.Equal((Focus2, 1), (second.Guid, second.Index));

        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Focus2, Player, 1, 2));
        r.Tick();
        Assert.False(sorter.Step(view));

        Assert.Equal([Focus1, Focus2, PackA, PackB, PackC], Column(r));
        Assert.Equal((2, 0), (sorter.Reordered, sorter.ReorderRefused));
        Assert.Equal("0/0+column2/2", sorter.Finding());
        Assert.Contains(PackSwapDesk.For(r.H.State).TakeNews(), n => n.Kind == PackNewsKind.Ordered);
    }

    [Fact]
    public void A_refused_move_is_counted_and_the_next_move_is_still_sent()
    {
        var r = Rig();
        var view = new RigView(r);
        var log = new RecordingLogSink();
        var sorter = Sorter(log);

        Assert.True(sorter.Step(view));
        r.Tick();
        r.Server((p, s) => AceM3Writers.InventoryServerSaysFailed(p, s, Focus1, 0));
        r.Tick();
        Assert.True(sorter.Step(view));
        r.Tick();

        Assert.Equal(Focus2, r.H.Net.Of(FakeSendKind.PutItemInContainer).Last().Guid);
        Assert.Equal((0, 1), (sorter.Reordered, sorter.ReorderRefused));
        Assert.Contains(log.Lines, l => l.Contains("packs: column: move", StringComparison.Ordinal) && l.Contains("the next sort puts it in order", StringComparison.Ordinal));
    }

    [Fact]
    public void A_column_in_order_sends_nothing()
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(Focus1, 2), new ContentDesc(PackA, 1), new ContentDesc(PackB, 1), new ContentDesc(PackC, 1)]);
        var sorter = Sorter(new RecordingLogSink());

        Assert.False(sorter.Step(new RigView(r)));
        r.Tick();

        Assert.Empty(r.H.Net.Of(FakeSendKind.PutItemInContainer));
        Assert.Equal("0/0", sorter.Finding());
    }

    private sealed class RigView(WorldActionRig rig) : IGameSessionView
    {
        public GameState State => rig.H.State;

        public IEventBus Events => rig.H.R.Bus;

        public IActionApi Actions => rig.Api;

        public PlayerTools Tools => rig.Api.Tools;

        public SessionClock Clock => rig.H.R.Clock;

        public ActionLog ActionLog => rig.H.ActionLog;

        public LinkStats Link => default;
    }
}
