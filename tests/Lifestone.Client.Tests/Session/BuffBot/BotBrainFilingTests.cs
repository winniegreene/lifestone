using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The brain files his own materials out of the main pack, the bank's, by the kit's pack rule (<see cref="BotBrainScenario.Filing"/>, <see cref="BotKitSteps.PackStep"/>), and checks each step on the read model after (<see cref="BotBrainScenario.Filed"/>): onto a stack with room in any side pack, else into a
/// side pack with a free slot, else nowhere. The read model is built by the reducer from Koji's packs as his desk picture and the shard held them (2026-12-07): his Pack full, his Sack with room, two one-scarab stacks and his
/// new tapers in the main pack.
/// </summary>
public sealed class BotBrainFilingTests
{
    private const uint Me = ReducerHarness.PlayerGuid;
    private const uint Pack = 0x80006B54, Sack = 0x80006185, SackTapers = 0x800078D6, NewTapers = 0x80006FEA, StrayA = 0x80000B3A, StrayB = 0x80009F75, FirstScarabs = 0x800003AF, Fee = 0x8001F001;
    private const uint Taper = BuffBotWire.TaperWcid, Scarab = BuffBotWire.FeeWcid, Pyreal = BotKit.PyrealWcid, SackWcid = 166;
    private const uint Enchantment = 15268, Verdancy = 15270;
    private static readonly IReadOnlySet<uint> NoBank = new HashSet<uint>();

    private readonly record struct Item(uint Guid, uint Wcid, int Stack, uint Container);

    // MaxStackSize (PropertyInt 11) and ItemsCapacity (PropertyInt 6) of the world weenies: scarab 8897 100, taper 20631 1,000, pyreal 273 25,000; Pack 136 and Sack 166 24 slots each (a read-only SELECT on ace_world).
    private static ushort? MaxStack(uint wcid) => wcid switch { Scarab => 100, Taper => 1000, Pyreal => 25000, _ => null };

    private static byte? Slots(uint wcid) => wcid is BotKit.PackWcid or SackWcid ? (byte)24 : null;

    /// <summary>His packs on 2026-12-07 (his desk picture's inventory.json and the brain's start line, koji-run-20261207T095709Z.log 09:57:17: three items in the main pack it holds for no one).</summary>
    private static List<Item> Live() =>
    [
        new(0x80005916, Enchantment, 1, Me), new(0x80006063, Verdancy, 1, Me), new(Pack, BotKit.PackWcid, 1, Me), new(StrayA, Scarab, 1, Me), new(StrayB, Scarab, 1, Me), new(NewTapers, Taper, 650, Me),
        new(Sack, SackWcid, 1, Me), new(SackTapers, Taper, 336, Sack),
        new(0x8000617A, 31000, 1, Pack), new(0x80005A7A, 259, 1, Pack), new(0x80006807, 5084, 1, Pack), new(0x800067B4, 691, 10, Pack), new(0x8000595F, 30985, 1, Pack), new(0x80006301, 33613, 1, Pack),
        new(FirstScarabs, Scarab, 1, Pack), new(0x80000408, Scarab, 1, Pack), new(0x8000097D, Scarab, 1, Pack), new(0x80000B4C, Scarab, 1, Pack), new(0x80001905, Scarab, 1, Pack), new(0x80001CA4, Scarab, 13, Pack),
        new(0x80002015, Scarab, 1, Pack), new(0x80002BC7, Scarab, 1, Pack), new(0x800037E6, Scarab, 1, Pack), new(0x80005A8B, Scarab, 1, Pack), new(0x800061CA, Scarab, 1, Pack), new(0x80006A81, Scarab, 10, Pack),
        new(0x80007A97, Scarab, 1, Pack), new(0x800165BC, Scarab, 1, Pack), new(0x800063AB, Pyreal, 10000, Pack), new(0x8000674E, Pyreal, 15000, Pack), new(0x80006D1D, Pyreal, 25000, Pack), new(0x80005A45, 20646, 1, Pack),
    ];

    /// <summary>The read model of <paramref name="items"/>, as ACE's login builds it: the description's main pack (side packs type 1, foci type 2), each item's CreateObject, then each side pack's ViewContents.</summary>
    private static GameState State(IReadOnlyList<Item> items)
    {
        var h = new ReducerHarness(track: false);
        h.EnterWorld();
        uint TypeOf(Item i) => Slots(i.Wcid) is not null ? 1u : i.Wcid is Enchantment or Verdancy ? 2u : 0u;
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(Me, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Inventory = [.. items.Where(i => i.Container == Me).Select(i => new ContentDesc(i.Guid, TypeOf(i)))] });
        foreach (var i in items)
        {
            var basis = ReducerHarness.Create(i.Guid, ReducerHarness.Stamps(), name: "Item " + i.Wcid);
            h.Reducer.OnCreateObject(
                h.Context,
                basis with { Weenie = basis.Weenie with { WeenieClassId = i.Wcid, ContainerId = i.Container, StackSize = MaxStack(i.Wcid) is null ? null : (ushort)i.Stack, MaxStackSize = MaxStack(i.Wcid), ItemsCapacity = Slots(i.Wcid) } },
                isUpdate: false);
        }

        foreach (var pack in new[] { Pack, Sack })
        {
            h.Reducer.OnViewContents(h.Context, new GameEventHeader(Me, 2, 0x0196), new ViewContentsEvent(pack, [.. items.Where(i => i.Container == pack).Select(i => new ViewContentsEntry(i.Guid, 0))]));
        }

        return h.State;
    }

    /// <summary>The server's answer to a step: a move puts the item in the side pack; a merge adds the amount to the stack it goes onto and takes it from the source (gone when whole).</summary>
    private static List<Item> Apply(IReadOnlyList<Item> items, BotKitStep step) => step.Kind switch
    {
        BotKitStepKind.Pack => [.. items.Where(i => i.Guid != step.Item), items.Single(i => i.Guid == step.Item) with { Container = step.Container }],
        BotKitStepKind.Merge => [.. items
            .Select(i => i.Guid == step.Container ? i with { Stack = i.Stack + (int)step.Amount } : i.Guid == step.Item ? i with { Stack = i.Stack - (int)step.Amount } : i)
            .Where(i => i.Stack > 0)],
        _ => throw new InvalidOperationException("no answer for " + step.Kind),
    };

    private static (BotKitStepKind Kind, uint Item, uint Container, long Amount) Of(BotKitStep? step) => step is null ? default : (step.Kind, step.Item, step.Container, step.Amount);

    [Fact]
    public void His_two_stray_scarabs_and_his_new_tapers_leave_the_bank_onto_stacks_with_room_though_his_Pack_is_full()
    {
        // Before the fix the brain sent each to the first Pack (weenie 136), 24 of 24 items, and ACE refused the move (koji-run-20261207T095709Z.log 09:57:18: MoveToPack 0x80006FEA -> 0x80006B54, ServerError).
        // A merge takes no slot: ACE checks the burden and the stack's maximum only (Player_Inventory.cs HandleActionStackableMerge, Container.cs CanMergeToInventory 483-493 @95ef426d).
        var items = Live();
        var steps = new List<(BotKitStepKind, uint, uint, long)>();
        for (var turn = 0; turn < 8 && BotBrainScenario.Filing(State(items), NoBank, _ => false) is { } step; turn++)
        {
            steps.Add(Of(step));
            var before = BotKitScenario.Held(State(items));
            var after = Apply(items, step);

            // The check after reads the read model: filed once the server's answer is in it, not while nothing changed (a refusal).
            Assert.True(BotBrainScenario.Filed(step, before, BotKitScenario.Held(State(after))));
            Assert.False(BotBrainScenario.Filed(step, before, before));
            items = after;
        }

        Assert.Equal(
            [(BotKitStepKind.Merge, StrayA, FirstScarabs, 1L), (BotKitStepKind.Merge, StrayB, FirstScarabs, 1L), (BotKitStepKind.Merge, NewTapers, SackTapers, 650L)],
            steps);
        Assert.DoesNotContain(items, i => i.Container == Me && i.Wcid is Scarab or Taper or Pyreal);
        Assert.Equal((24, 1, 3, 986), (items.Count(i => i.Container == Pack), items.Count(i => i.Container == Sack), items.Single(i => i.Guid == FirstScarabs).Stack, items.Single(i => i.Guid == SackTapers).Stack));
    }

    [Fact]
    public void His_trade_notes_leave_the_bank_for_a_side_pack_and_a_banked_one_stays()
    {
        const uint Note = 0x8001F002;
        List<Item> items = [.. Live().Where(i => i.Guid is not (StrayA or StrayB or NewTapers)), new Item(Note, BotKit.NoteWcid, 1, Me)];

        Assert.Equal((BotKitStepKind.Pack, Note, Sack, 0L), Of(BotBrainScenario.Filing(State(items), NoBank, _ => false)));
        Assert.Null(BotBrainScenario.Filing(State(items), new HashSet<uint> { Note }, _ => false));
        Assert.Equal("material", BotPicture.KindOf(new BotCarried(Note, BotKit.NoteWcid, null, 1, BotCarriedWhere.Side, Sack, false, null, null), new BotBank()));
    }

    [Fact]
    public void A_fee_is_filed_once_its_give_line_is_read_onto_a_scarab_stack_else_into_the_Sack_else_left_by_name()
    {
        var filed = Live().Where(i => i.Guid is not (StrayA or StrayB or NewTapers)).ToList();
        var fee = new Item(Fee, Scarab, 1, Me);
        List<Item> With(Func<Item, Item> change, params Item[] more) => [.. filed.Select(change), fee, .. more];
        Item Topped(Item i) => i.Container == Pack && i.Wcid == Scarab ? i with { Stack = 100 } : i;
        var sackFull = Enumerable.Range(0, 23).Select(n => new Item(0x8000F000 + (uint)n, 30985, 1, Sack)).ToArray();

        var table = new (string Case, List<Item> Items, Func<uint, bool> Waits, (BotKitStepKind, uint, uint, long) Step)[]
        {
            ("its give line not read yet: it waits", With(i => i), g => g == Fee, default),
            ("read: onto his Pack's first scarab stack with room", With(i => i), _ => false, (BotKitStepKind.Merge, Fee, FirstScarabs, 1)),
            ("every scarab stack at its most: into the Sack's free slot", With(Topped), _ => false, (BotKitStepKind.Pack, Fee, Sack, 0)),
            ("no room anywhere: left in the main pack, nothing sent", With(Topped, sackFull), _ => false, (BotKitStepKind.Fault, 0, 0, 0)),
            ("no room for the fee, room for tapers: the tapers go", With(Topped, [.. sackFull, new Item(NewTapers, Taper, 5, Me)]), _ => false, (BotKitStepKind.Merge, NewTapers, SackTapers, 5)),
        };
        foreach (var row in table)
        {
            var step = BotBrainScenario.Filing(State(row.Items), NoBank, row.Waits);
            Assert.Equal((row.Case, row.Step), (row.Case, Of(step)));
            if (row.Step.Item1 == BotKitStepKind.Fault)
            {
                Assert.Contains("no side pack has room", step!.Label, StringComparison.Ordinal);
            }
        }

        // A move is filed only into the side pack it was sent to.
        var into = With(Topped);
        var move = BotBrainScenario.Filing(State(into), NoBank, _ => false)!;
        var wrong = into.Select(i => i.Guid == Fee ? i with { Container = Pack } : i).ToList();
        Assert.True(BotBrainScenario.Filed(move, BotKitScenario.Held(State(into)), BotKitScenario.Held(State(Apply(into, move)))));
        Assert.False(BotBrainScenario.Filed(move, BotKitScenario.Held(State(into)), BotKitScenario.Held(State(wrong))));
    }
}
