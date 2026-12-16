using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner, 2026-12-13: a portal gem she keeps (the Aphus Lassel gem of each tusk quest, wcid 22729, stacks to 25) lives in the components pack, merged into one stack. Five stacks of 1 in the main pack become one stack of 5 in the
/// components pack; a full components pack leaves them where they are, named in the log. The packs sorter (the start-up audit and the sort after a death) runs it; the town visit's is in <c>ResupplyStationTests</c>.
/// </summary>
public sealed class PackGemTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint PackA = 0x80000021, PackB = 0x80000022, PackC = 0x80000023;
    private const uint GemWcid = 22729;
    private const string GemName = "Aphus Lassel Portal Gem";
    private const uint Gem1 = 0x80000A01;

    private byte _seq = 50;

    private static void Make(WorldActionRig r, uint guid, uint container, string name, uint wcid, uint type, ushort size = 1, ushort max = 0)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: type);
        var header = WeenieHeaderFlags.Container;
        if (max > 0)
        {
            header |= WeenieHeaderFlags.StackSize | WeenieHeaderFlags.MaxStackSize;
        }

        r.H.R.Reducer.OnCreateObject(r.H.R.Context, basis with { Weenie = basis.Weenie with { Header = header, ContainerId = container, WeenieClassId = wcid, StackSize = size, MaxStackSize = max } }, isUpdate: false);
        if (container != Player)
        {
            r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, container, 0, 0)); // the server's word that it lies in the side pack
        }
    }

    /// <summary>Three empty packs and five single gems in the main pack; <paramref name="filler"/> spell components fill the first pack.</summary>
    private static WorldActionRig Rig(int filler = 0, int gems = 5)
    {
        var r = new WorldActionRig();
        var content = new List<ContentDesc> { new(PackA, 1), new(PackB, 1), new(PackC, 1) };
        for (var i = 0; i < gems; i++)
        {
            content.Add(new ContentDesc(Gem1 + (uint)i, 0));
        }

        r.Describe([.. content]);
        foreach (var guid in (uint[])[PackA, PackB, PackC])
        {
            r.Item(guid, Player);
        }

        for (var i = 0; i < gems; i++)
        {
            Make(r, Gem1 + (uint)i, Player, GemName, GemWcid, 0x800, 1, 25);
        }

        for (var i = 0; i < filler; i++)
        {
            Make(r, 0x80000B00 + (uint)i, PackA, "Prismatic Taper", 20631, 0x1000);
        }

        r.Tick();
        return r;
    }

    /// <summary>Steps the sorter and answers each send as ACE does (the merge's removal and new size, the move's 0022), until it ends.</summary>
    private int Drive(WorldActionRig r, PackSorter sorter, bool refuseMoves = false)
    {
        var view = new RigView(r);
        var merges = 0;
        var seenMerge = 0;
        var seenMove = 0;
        for (var i = 0; i < 200 && sorter.Step(view); i++)
        {
            r.Tick(0.1);
            var sent = r.H.Net.Of(FakeSendKind.StackableMerge);
            if (sent.Count > seenMerge)
            {
                var m = sent[^1];
                seenMerge = sent.Count;
                merges++;
                var to = Convert.ToUInt32(m.Target, 16);
                r.Raw(AceM3Writers.InventoryRemoveObject(m.Guid));
                r.Raw(AceM3Writers.SetStackSize(++_seq, to, (uint)(GearInventory.StackOf(r.H.State, r.H.State.Objects.TryGet(to, out var tgt) ? tgt : throw new InvalidOperationException()) + m.Index), 0));
                r.Tick(0.1);
            }

            var moves = r.H.Net.Of(FakeSendKind.PutItemInContainer);
            if (moves.Count > seenMove)
            {
                var m = moves[^1];
                seenMove = moves.Count;
                if (!refuseMoves)
                {
                    r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, m.Guid, Convert.ToUInt32(m.Target, 16), 0, 0));
                }

                r.Tick(0.1);
            }
        }

        return merges;
    }

    private static List<uint> GemStacks(WorldActionRig r) =>
        [.. r.H.State.Self.Inventory.Pack.Concat(r.H.State.Self.Inventory.SidePacks.SelectMany(p => r.H.State.Self.Inventory.ItemsIn(p.Guid)))
            .Select(e => e.Guid).Where(g => r.H.State.Objects.TryGet(g, out var o) && o.Weenie.WeenieClassId == GemWcid)];

    [Fact]
    public void Five_single_gems_in_the_main_pack_become_one_stack_of_five_in_the_components_pack()
    {
        var r = Rig();
        var log = new RecordingLogSink();
        var sorter = new PackSorter(new PackRules(null, new PackMemory()), _ => false, _ => false, log, "test", "the start-up audit");

        var merges = Drive(r, sorter);

        Assert.Equal(4, merges);
        var stacks = GemStacks(r);
        var stack = Assert.Single(stacks);
        Assert.True(r.H.State.Self.Inventory.TryGetStack(stack, out var size, out _));
        Assert.Equal(5u, size);
        Assert.Equal(PackA, r.H.State.Self.Inventory.Find(stack).Container); // the components pack: the first, by slot order
        Assert.Equal(0, r.H.State.Self.Inventory.Pack.Count(e => e.ContainerType == 0)); // 5 main slots freed
        Assert.Equal((4, 0, 1), (sorter.Merged, sorter.MergeRefused, sorter.Moved));
        Assert.Contains(log.Lines, l => l.Contains($"packs: move '{GemName}'", StringComparison.Ordinal) && l.Contains("a portal gem she keeps", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.Contains($"packs: merge '{GemName}'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_full_components_pack_leaves_the_gems_where_they_are_named_in_the_log()
    {
        var r = Rig(filler: 24);
        var log = new RecordingLogSink();
        var sorter = new PackSorter(new PackRules(null, new PackMemory()), _ => false, _ => false, log, "test", "the start-up audit");

        Drive(r, sorter);

        var stack = Assert.Single(GemStacks(r)); // merged to one slot, still in the main pack
        Assert.Equal(InventoryPlaceKind.MainPack, r.H.State.Self.Inventory.Find(stack).Kind);
        Assert.Equal(1, sorter.Stayed);
        Assert.Contains(log.Lines, l => l.Contains($"packs: '{GemName}'", StringComparison.Ordinal) && l.Contains("it is full: stays in the main pack", StringComparison.Ordinal));
    }

    [Fact]
    public void A_part_stack_in_the_components_pack_takes_the_main_packs_gems_in()
    {
        var r = Rig(gems: 2);
        Make(r, Gem1 + 9, PackA, GemName, GemWcid, 0x800, 3, 25);
        r.Tick();
        var sorter = new PackSorter(new PackRules(null, new PackMemory()), _ => false, _ => false, new RecordingLogSink(), "test", "the sort after the death");

        Drive(r, sorter);

        var stack = Assert.Single(GemStacks(r));
        Assert.True(r.H.State.Self.Inventory.TryGetStack(stack, out var size, out _));
        Assert.Equal((5u, PackA), (size, r.H.State.Self.Inventory.Find(stack).Container));
    }

    [Fact]
    public void A_gem_that_does_not_stack_is_moved_to_the_components_pack_with_no_merge()
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(PackA, 1), new ContentDesc(Gem1, 0)]);
        r.Item(PackA, Player);
        Make(r, Gem1, Player, "Facility Hub Portal Gem", 49563, 0x800);
        r.Tick();
        var sorter = new PackSorter(new PackRules(null, new PackMemory()), _ => false, _ => false, new RecordingLogSink(), "test", "the start-up audit");

        Assert.Equal(0, Drive(r, sorter));

        Assert.Equal(PackA, r.H.State.Self.Inventory.Find(Gem1).Container);
    }

    [Fact]
    public void Blackmoors_Favor_is_moved_to_the_components_pack_as_a_gem_she_keeps()
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(PackA, 1), new ContentDesc(Gem1, 0)]);
        r.Item(PackA, Player);
        var favor = SelfBuffGems.All.Single();
        Make(r, Gem1, Player, favor.Name, favor.Wcid, 0x800);
        r.Tick();
        var log = new RecordingLogSink();
        var sorter = new PackSorter(new PackRules(null, new PackMemory()), _ => false, _ => false, log, "test", "the start-up audit");

        Assert.Equal(0, Drive(r, sorter));

        Assert.Equal(PackA, r.H.State.Self.Inventory.Find(Gem1).Container);
        Assert.Contains(log.Lines, l => l.Contains($"packs: move '{favor.Name}'", StringComparison.Ordinal) && l.Contains("an eternal buff gem she keeps", StringComparison.Ordinal));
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
