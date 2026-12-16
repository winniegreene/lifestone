using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The pins and keeps end to end over the desk rig (docs/instructions.md section 4, "Pins and keeps"; section 16, S7): the owner's <c>policy</c> order stored by the real runner, read by the real scenario at its next safe point and
/// obeyed by the real trip's gear pass, by an order's equip at its take and by the sale. Every guid, weenie and count is a test argument; the pieces are rig placeholders, no game fact is claimed of them.
/// </summary>
public sealed partial class SteerDeskTests
{
    /// <summary>ACE's <c>ItemType.Clothing</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/ItemType.cs).</summary>
    private const uint PieceType = 0x4;

    /// <summary>ACE's <c>EquipMask.HeadWear</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/EquipMask.cs): the caps' one valid location.</summary>
    private const uint CapLocation = 0x1;

    /// <summary>ACE's <c>CoverageMask.Head</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/CoverageMask.cs): the caps' coverage, so each is in the other's way.</summary>
    private const uint CapCoverage = 0x4000;

    /// <summary>The rig's placeholder weenie classes of the two caps.</summary>
    private const uint OldCapWcid = 9_401, BetterCapWcid = 9_402;

    /// <summary>The caps' armour levels (PropertyInt 28, ArmorLevel): the test's own, the better one far over the other so the gear pass's wear pick takes it with no pin.</summary>
    private const int OldCapArmour = 100, BetterCapArmour = 1000;

    /// <summary>ACE's <c>ItemType.Jewelry</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/ItemType.cs).</summary>
    private const uint RingType = 0x8;

    /// <summary>ACE's <c>EquipMask.FingerWearLeft</c> and <c>FingerWearRight</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/EquipMask.cs).</summary>
    private const uint LeftFinger = 0x40000, RightFinger = 0x80000;

    /// <summary>A ring's valid locations, both fingers: the two-sided mask every ring weenie of the world database holds (a read-only SELECT of PropertyInt 9, ValidLocations, over the weenies of ItemType 8, Jewelry, found 95 rings at 0xC0000 and 81 bracelets at 0x30000).</summary>
    private const uint RingLocations = LeftFinger | RightFinger;

    /// <summary>The rig's placeholder weenie class of her caster.</summary>
    private const uint CasterWcid = 9_400;

    /// <summary>ACE's <c>EquipMask.Held</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/EquipMask.cs): where she holds the caster.</summary>
    private const uint HandsSlot = 0x01000000;

    /// <summary>ACE's side of the gear for the pin proofs: each Identify answered from <see cref="Ints"/>, each wield put on, each move of a piece put where it was sent (the gear tests' answers).</summary>
    private sealed class PinAce(DeskRig rig)
    {
        private int _seen;
        private uint _seq = 5000;
        private byte _wield = 120;

        /// <summary>The int properties an Identify answers with, by guid; plain when absent.</summary>
        public Dictionary<uint, Dictionary<uint, int>> Ints { get; } = [];

        private VendorRig Vendor => rig.World.Trip.Vendor;

        /// <summary>A clothing piece in her main pack with its wear location and coverage, appraised with its armour level; worn when <paramref name="worn"/>.</summary>
        public uint Piece(string name, uint wcid, int armour, bool worn) => Wearable(name, wcid, PieceType, CapLocation, CapCoverage, new() { [28] = armour }, worn ? CapLocation : 0);

        /// <summary>A ring in her main pack (ACE's <c>ItemType.Jewelry</c>, 0x8), with both finger bits valid; worn at <paramref name="wornAt"/> when not 0.</summary>
        public uint Ring(string name, uint wcid, uint wornAt) => Wearable(name, wcid, RingType, RingLocations, null, [], wornAt);

        private uint Wearable(string name, uint wcid, uint itemType, uint valid, uint? coverage, Dictionary<uint, int> ints, uint wornAt)
        {
            var guid = Vendor.NextGuid();
            Vendor.Arrive(guid, name, wcid, itemType, 100, validLocations: valid, priority: coverage);
            Vendor.Put(guid);
            Ints[guid] = ints;
            Answer(guid);
            if (wornAt != 0)
            {
                Vendor.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)wornAt));
            }

            Vendor.Tick();
            return guid;
        }

        /// <summary>A caster she holds in her hands (a placeholder weenie of ACE's <c>ItemType.Caster</c>, 0x8000), so the trip's caster check finds one.</summary>
        public uint Caster()
        {
            var guid = Vendor.NextGuid();
            Vendor.Arrive(guid, "Test Wand", CasterWcid, 0x8000, 100);
            Vendor.Put(guid);
            Answer(guid);
            Vendor.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)HandsSlot));
            Vendor.Tick();
            return guid;
        }

        public void Pump()
        {
            var r = Vendor.R;
            var sends = r.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                var s = sends[_seen];
                switch (s.Kind)
                {
                    case FakeSendKind.Identify:
                        Answer(s.Guid);
                        break;
                    case FakeSendKind.GetAndWieldItem:
                        r.Raw(AceM3Writers.PublicUpdateInstanceId(++_wield, s.Guid, 3, 0));
                        r.Raw(AceM3Writers.PublicUpdatePropertyInt(_wield, s.Guid, 10, 0));
                        r.Server((p, q) => AceM3Writers.WieldObject(p, q, s.Guid, (int)s.Amount));
                        break;
                    case FakeSendKind.PutItemInContainer:
                        var target = uint.Parse(s.Target!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        if (Vendor.State.Self.Inventory.Find(s.Guid).Kind == InventoryPlaceKind.Equipped)
                        {
                            r.Raw(AceM3Writers.PublicUpdateInstanceId(++_wield, s.Guid, 3, 0));
                            r.Raw(AceM3Writers.PublicUpdatePropertyInt(_wield, s.Guid, 10, 0));
                        }

                        Vendor.Put(s.Guid, target);
                        break;
                }
            }
        }

        private void Answer(uint guid)
        {
            var r = Vendor.R; // the seven protections are read at 1, as ACE sends them (an unread piece scores armour 0)
            r.H.R.Reducer.OnIdentifyResponse(r.H.R.Context, new GameEventHeader(VendorRig.Player, ++_seq, 0x00C9), new IdentifyResponseMsg(
                guid, IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable, true, Ints.TryGetValue(guid, out var ints) ? ints.ToImmutableDictionary() : ImmutableDictionary<uint, int>.Empty, ImmutableDictionary<uint, long>.Empty,
                ImmutableDictionary<uint, bool>.Empty, new Dictionary<uint, double> { [13] = 1, [14] = 1, [15] = 1, [16] = 1, [17] = 1, [18] = 1, [19] = 1 }.ToImmutableDictionary(), ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null));
        }
    }

    /// <summary>Drops an order the MCP's own builder wrote, issued now, guarded by the scripted player's guid (the rig is <see cref="AsPlayer"/>).</summary>
    private static void PlayerSend(DeskRig rig, string id, string kind, JsonNode? args, int sequence, string by)
    {
        var now = rig.View.Clock.Time.GetUtcNow();
        rig.Disk.Drop($"{sequence}-{id}.json", SteerEnvelope.Text(id, kind, args, by, "the pin proofs", now, 60, VendorRig.Player, boot: null, dryRun: false), now);
    }

    /// <summary>Frames of the world, ACE's gear answers, the dial, the runner and the desk, as the play host runs them, until <paramref name="until"/>.</summary>
    private static bool Frames(DeskRig rig, PinAce ace, Func<bool> until, int frames = 40000)
    {
        for (var i = 0; i < frames && !until(); i++)
        {
            rig.DialFrame();
            ace.Pump();
            rig.Orders.Tick();
            rig.Turn();
        }

        return until();
    }

    /// <summary>
    /// The proofs' rig: the scripted player's own world with an order book bound to her. Its trips are the real trip with the loot and the gear on, as the climber's (<see cref="ResupplyOptions"/>), and an order's compiled errand
    /// is the real quest station over the quest the scenario compiled (<see cref="AutopilotScenario.QuestOf"/>), or, with <paramref name="errand"/>, that script. <paramref name="townSale"/> is the town stop's sale at the run's start
    /// (null: the option's default).
    /// </summary>
    private (DeskRig Rig, PinAce Ace) PinRig(Func<StationSpec, AutopilotRig.ApWorld, Func<AutopilotScenario?>, IStationRun?>? errand = null, TownSaleMode? townSale = null)
    {
        DeskRig rig = null!;
        rig = AsPlayer(new DeskRig(output, observeOnly: true, orders: true, book: new OrderBookBinding(new MemoryCheckpointStore(), ErrandCharacter, 1), townSale: townSale, setUp: w =>
        {
            w.Trip.Ground = w.Trip.Ground.WithBlows(); // the Den names no damage types, so the armour has none to weigh without this
            w.Factory.Script = spec =>
        {
            if (spec.Kind == StationKinds.Logistics)
            {
                return new LogisticsStation(forced: true, resupply: new ResupplyOptions(true, () => [], Gear: true)).Start(w.Context());
            }

            if (spec.Kind != StationKinds.Quest || spec.Arguments.GetValueOrDefault(JourneyPlans.QuestArgument) is not { } key || !key.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            if (errand is not null)
            {
                return errand(spec, w, () => rig.Logic.Scenario);
            }

            var context = w.Context();
            context.OrderQuests.Put(rig.Logic.Scenario!.QuestOf(key)!);
            return new QuestStation(key).Start(context);
        };
        }));
        rig.World.Trip.Vendor.Tick();
        rig.Orders.Tick(); // her guid and name are read: the book binds
        return (rig, new PinAce(rig));
    }

    /// <summary>The rig's run started at home and fighting, ACE's gear answered.</summary>
    private static void Fighting(DeskRig rig, PinAce ace)
    {
        rig.Logic.Toggle(rig.View);
        Assert.True(Frames(rig, ace, () => rig.Fighting), "the run never fought");
    }

    /// <summary>Drops a model's <c>instruct</c> of one item, then frames until its item ends; its item's result.</summary>
    private static (string? State, string? Name) Instructed(DeskRig rig, PinAce ace, string id, JsonObject item, int sequence)
    {
        PlayerSend(rig, id, SteerKinds.Instruct, Body(item), sequence, "director");
        var ended = Frames(rig, ace, () => rig.Disk.HasReport(id + ".1") && rig.Result(id + ".1").State is not "running");
        Assert.True(ended, $"{id} never ended: " + string.Join(" | ", ItemEvents(rig)));
        return rig.Result(id + ".1");
    }

    /// <summary>Drops the owner's <c>policy</c> order and answers it in one desk turn; its result.</summary>
    private static (string? State, string? Name) Policy(DeskRig rig, string id, string set, string value, int sequence)
    {
        PlayerSend(rig, id, SteerKinds.Policy, new JsonObject { ["set"] = set, ["value"] = value }, sequence, CommandRunner.OwnerBy);
        rig.Turn();
        return rig.Result(id);
    }

    private static JsonObject EquipItem(uint guid) => new() { ["do"] = "equip", ["guid"] = $"0x{guid:X8}" };

    private static string Detail(DeskRig rig, string id) => rig.Report(id).GetProperty("detail").GetString()!;

    private static List<uint> Sent(DeskRig rig, FakeSendKind kind) => [.. rig.World.Trip.Vendor.H.Net.Of(kind).Select(s => s.Guid)];

    private static List<uint> Sold(DeskRig rig) => [.. rig.World.Trip.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item)];

    // ------------------------------------------------------------------------------------------------ who may pin

    [Fact]
    public void A_directors_equip_with_pin_through_instruct_or_the_command_kind_is_refused_owner_only_and_the_owners_pins_its_piece()
    {
        var (rig, ace) = PinRig();
        ace.Caster();
        var cap = ace.Piece("Old Cap", OldCapWcid, OldCapArmour, worn: false);
        var policy = rig.Logic.Options.Policy;
        var pinned = EquipItem(cap);
        pinned["pin"] = "yes";
        PlayerSend(rig, "e1", SteerKinds.Instruct, Body(pinned), 1, "director");
        PlayerSend(rig, "c1", SteerKinds.Command, new JsonObject { ["line"] = $"/equip 0x{cap:X8} pin" }, 2, "director");
        rig.Turn();
        Assert.Equal(("refused", "owner-only"), rig.Result("e1")); // the group refused whole at submit: no item joined the queue
        Assert.Equal(("refused", "owner-only"), rig.Result("c1"));
        Assert.Equal($"pin is the {CommandRunner.OwnerBy} role's alone, or a person's; director may not set it; nothing was stored", Detail(rig, "c1"));
        Assert.Empty(policy.Pins);
        Assert.Empty(rig.Orders.Queued);

        Fighting(rig, ace);
        PlayerSend(rig, "e2", SteerKinds.Instruct, Body(pinned.DeepClone().AsObject()), 3, CommandRunner.OwnerBy);
        Assert.True(Frames(rig, ace, () => rig.Disk.HasReport("e2.1") && rig.Result("e2.1").State is not "running"), "e2's equip never ended: " + string.Join(" | ", ItemEvents(rig)));
        Assert.Equal("done", rig.Result("e2.1").State); // done, or done:already when her start's gear pass wore the only cap first
        var pin = Assert.Single(policy.Pins);
        Assert.Equal((cap, "e2.1"), (pin.Guid, pin.By.Single())); // the owner's claim, made at its ask
        Assert.Equal(cap, rig.View.State.Self.Inventory.EquippedAt(CapLocation));
    }

    // ------------------------------------------------------------------------------------------------ her own gear pass

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the control: the same rig with no pin swaps
    public void A_pinned_piece_stays_on_through_her_own_gear_pass_and_without_the_pin_the_same_trip_swaps(bool pin)
    {
        var (rig, ace) = PinRig();
        ace.Caster();
        var old = ace.Piece("Old Cap", OldCapWcid, OldCapArmour, worn: true);
        var better = ace.Piece("Better Cap", BetterCapWcid, BetterCapArmour, worn: false);
        var inventory = rig.View.State.Self.Inventory;
        Assert.Equal(old, inventory.EquippedAt(CapLocation));
        if (pin)
        {
            Assert.Equal(("done", "stored"), Policy(rig, "p1", "pin", $"0x{old:X8}", 1)); // the owner's, on the desk
        }

        Fighting(rig, ace);
        Assert.Equal(("done", "trip-done"), Instructed(rig, ace, "t1", Item("trip"), 2));

        var lines = rig.World.Lines.ToList();
        var why = lines.FindIndex(l => l.Contains($"gear: no gain from 'Better Cap' 0x{better:X8}: wear pick: the worn 'Old Cap' 0x{old:X8} is pinned (policy): never taken off; 'Better Cap' not worn", StringComparison.Ordinal));
        if (!pin)
        {
            Assert.Equal(better, inventory.EquippedAt(CapLocation));
            Assert.Contains(old, Sent(rig, FakeSendKind.PutItemInContainer)); // taken off
            Assert.Equal(-1, why);
            return;
        }

        Assert.Equal(old, inventory.EquippedAt(CapLocation));
        Assert.DoesNotContain(old, Sent(rig, FakeSendKind.PutItemInContainer)); // never taken off
        Assert.DoesNotContain(better, Sent(rig, FakeSendKind.GetAndWieldItem));
        var read = lines.FindIndex(l => l.StartsWith($"autopilot policy: read at the known state: 1 pin(s), 0 keep(s), revision {rig.Logic.Options.Policy.Revision}: pins 0x{old:X8}", StringComparison.Ordinal));
        Assert.True(read >= 0 && read < why, $"the run's read (line {read}) before the gear pass's why (line {why})"); // the trip's log names the pin

        // The better piece left in her pack by the gear pass is loot the gear score does not keep, so the same visit's sale sells it: no rule keeps a piece a pin passed over.
        Assert.True(lines.FindIndex(l => l.Contains($"pack rule gear-loot (Gear): sell 'Better Cap' x1 0x{better:X8}", StringComparison.Ordinal)) > why);
        Assert.Contains(better, Sold(rig));
    }

    // ------------------------------------------------------------------------------------------------ an order's equip of the slot

    [Fact]
    public void A_models_equip_over_the_pinned_piece_is_refused_slot_pinned_an_unpin_lets_it_wear_and_a_persons_equip_wears_warned_with_the_pin_still_listed()
    {
        var (rig, ace) = PinRig(townSale: TownSaleMode.Off); // on, the start's stop at home sells the cap in her pack (loot the gear score does not keep) before the order wears it
        ace.Caster();
        var old = ace.Piece("Old Cap", OldCapWcid, OldCapArmour, worn: true);
        var better = ace.Piece("Better Cap", BetterCapWcid, BetterCapArmour, worn: false);
        var inventory = rig.View.State.Self.Inventory;
        Assert.Equal(("done", "stored"), Policy(rig, "p1", "pin", $"0x{old:X8}", 1));
        Fighting(rig, ace);

        // a model's equip that would take the pinned piece off: refused at its take, a fact, nothing sent
        Assert.Equal(("refused", "slot-pinned"), Instructed(rig, ace, "e1", EquipItem(better), 2));
        var why = $"0x{old:X8} 'Old Cap' is pinned: wearing 'Better Cap' 0x{better:X8} would take it off; send policy unpin 0x{old:X8} (the owner) or /unpin 0x{old:X8}";
        Assert.StartsWith(why, Detail(rig, "e1.1"), StringComparison.Ordinal);
        Assert.Equal(old, inventory.EquippedAt(CapLocation));
        Assert.DoesNotContain(better, Sent(rig, FakeSendKind.GetAndWieldItem));

        // the owner's unpin, read at her next safe point: the same order wears it
        Assert.Equal(("done", "stored"), Policy(rig, "p2", "unpin", $"0x{old:X8}", 3));
        Assert.Equal(("done", "done"), Instructed(rig, ace, "e2", EquipItem(better), 4));
        Assert.Equal(better, inventory.EquippedAt(CapLocation));

        // a person's /equip over a pinned piece wears, warned: the pin stays on the piece, not worn
        Assert.Equal(("done", "stored"), Policy(rig, "p3", "pin", $"0x{better:X8}", 5));
        var person = rig.Orders.Submit($"/equip 0x{old:X8}", "chat", person: true);
        Assert.True(Frames(rig, ace, () => person.Final), "the person's equip never ended");
        Assert.Equal((CommandEntryState.Done, "done"), (person.State, person.Name));
        Assert.Equal(old, inventory.EquippedAt(CapLocation));
        var warning = $"warning {CompiledWearGuard.SlotPinned}:0x{better:X8}: 'Better Cap' is pinned; a person's wear wins: it comes off and stays pinned, not worn";
        Assert.Equal(1, person.Detail.Split(warning).Length - 1); // named once: the take's warning and the wear step's are one risk
        Assert.Equal($"Lifestone: pins (1): 'Better Cap' 0x{better:X8} not worn, forever (by p3).", rig.Orders.Submit("pin", "chat", person: true).Lines.Single());
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var shown = rig.Status.GetProperty("queue").GetProperty("policy").GetProperty("pins")[0];
        Assert.Equal(($"0x{better:X8}", false), (shown.GetProperty("guid").GetString(), shown.GetProperty("worn").GetBoolean()));
    }

    [Fact]
    public void A_models_ring_wear_with_one_ring_pinned_takes_the_other_side_and_takes_nothing_pinned_off()
    {
        var (rig, ace) = PinRig(townSale: TownSaleMode.Off); // on, the start's stop at home sells the ring in her pack (loot the gear score does not keep) before the order wears it
        ace.Caster();
        var left = ace.Ring("Left Ring", 9_411, LeftFinger);
        var right = ace.Ring("Right Ring", 9_412, RightFinger);
        var third = ace.Ring("Third Ring", 9_413, 0);
        var inventory = rig.View.State.Self.Inventory;
        Assert.Equal(("done", "stored"), Policy(rig, "p1", "pin", $"0x{right:X8}", 1));
        Fighting(rig, ace);

        Assert.Equal(("done", "done"), Instructed(rig, ace, "e1", EquipItem(third), 2));

        Assert.Equal((third, right), (inventory.EquippedAt(LeftFinger), inventory.EquippedAt(RightFinger))); // the pinned side's slot is taken: the wear takes the other
        Assert.DoesNotContain(right, Sent(rig, FakeSendKind.PutItemInContainer));
        Assert.True(inventory.Contains(left) && inventory.Find(left).Kind != InventoryPlaceKind.Equipped);
        Assert.Contains($"warning took-off: 'Left Ring' 0x{left:X8}", Detail(rig, "e1.1"), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ a kept weenie an order bought

    /// <summary>
    /// <see cref="ErrandAt"/>'s errand with a second ware the sale sells when no keep names it: each ware is asked of the sale's own verdict (<see cref="SaleVerdict.Of"/>) over a copy held for the question and handed back after, so
    /// the proof's "the next sale offers it" is the table's answer, not a typed one.
    /// </summary>
    private static TownErrand SoldErrandAt(DeskRig rig, OrderTurn turn)
    {
        var state = rig.View.State;
        var book = SaleContext.For(state, rig.World.Ground, null, new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>());
        bool Sells(Lifestone.Client.Session.Grounds.VendorWare ware)
        {
            var copy = rig.World.Trip.Own(ware.Name, ware.Wcid, VendorRig.MiscType, 1, 1);
            rig.World.Trip.Vendor.Tick();
            var sells = state.Objects.TryGet(copy, out var o) && SaleVerdict.Of(copy, o, false, book).Action == Lifestone.Client.Session.Mage.PackAction.Sell;
            rig.World.Trip.Vendor.Remove(copy);
            rig.World.Trip.Vendor.Tick();
            return sells;
        }

        foreach (var listing in PlaceStands.Vendors)
        {
            if (listing.Stand is not { } stand || stand.PlaceKey == turn.BodyPlace || PlaceStands.VendorRefusal(listing.Key) is not null || PlaceStands.Place(stand.PlaceKey) is not { } place)
            {
                continue;
            }

            if (Kinds.Go.Reach(turn, place, null).Refusal is not null || Kinds.Buy.Counter(turn, stand) is not null)
            {
                continue;
            }

            var sold = listing.Sells.FirstOrDefault(w => turn.Held(w.Wcid) == 0 && Sells(w));
            if (sold is not null)
            {
                return new TownErrand(stand.PlaceKey, listing.Key, 0, sold.Wcid);
            }
        }

        throw new InvalidOperationException("no catalog vendor away from home that the town trip reaches sells a ware the sale would sell");
    }

    /// <summary>The first catalog vendor a buy names without a refusal at its bind (<see cref="PlaceStands.VendorRefusal"/>) whose counter the take refuses (<see cref="Kinds.Buy.Counter"/>), and a ware of his she does not hold.</summary>
    private static (string Vendor, uint Wcid, string Refusal) RefusedAtTheTake(OrderTurn turn)
    {
        foreach (var listing in PlaceStands.Vendors)
        {
            if (listing.Stand is { } stand && PlaceStands.VendorRefusal(listing.Key) is null && Kinds.Buy.Counter(turn, stand) is { } refusal && listing.Sells.FirstOrDefault(w => turn.Held(w.Wcid) == 0) is { } ware)
            {
                return (listing.Key, ware.Wcid, refusal.Token);
            }
        }

        throw new InvalidOperationException("no catalog vendor's counter is refused at the take");
    }

    [Fact]
    public void A_weenie_an_orders_buy_keeps_is_not_sold_an_unkeep_lets_the_next_sale_offer_it_and_a_buy_refused_at_its_take_keeps_nothing()
    {
        var keys = new List<string>();
        var (rig, ace) = PinRig((spec, w, scenario) => ErrandStation(spec, w, scenario, keys, _ => true));
        ace.Caster();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Logic.Scenario is not null), "the dial made no scenario");
        var turn = rig.Logic.Scenario!.TurnOf(rig.View);
        var errand = SoldErrandAt(rig, turn);
        Assert.True(Frames(rig, ace, () => rig.Fighting), "the run never fought");
        var policy = rig.Logic.Options.Policy;

        // a model's go and buy: done, and the buy's keep claimed at its ask by the item's id
        PlayerSend(rig, "b1", SteerKinds.Instruct, ErrandBody(errand, buyOnly: true), 1, "director");
        Assert.True(Frames(rig, ace, () => rig.Disk.HasReport("b1") && rig.Result("b1").State is not "running"), "the buy never ended: " + string.Join(" | ", ItemEvents(rig)));
        Assert.Equal((("done", "done"), ("done", "done")), (rig.Result("b1.2"), rig.Result("b1")));
        var keep = Assert.Single(policy.Keeps);
        Assert.Equal((errand.W2, ErrandHave, "b1.2"), (keep.Wcid, keep.Have, keep.By.Single()));
        var bought = Assert.Single(rig.View.State.Self.Inventory.Pack, e => rig.View.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == errand.W2).Guid;

        // the next sale trip offers none of it
        Assert.Equal(("done", "trip-done"), Instructed(rig, ace, "t1", Item("trip"), 2));
        Assert.DoesNotContain(bought, Sold(rig));
        Assert.Contains(rig.World.Lines, l => l.Contains($"0x{bought:X8} is kept by an order (keep {errand.W2} ({ErrandHave}) by b1.2): not offered", StringComparison.Ordinal));

        // a person's /unkeep, read at her next safe point: the next sale offers it
        var unkeep = rig.Orders.Submit($"/unkeep {errand.W2}", "chat", person: true);
        Assert.Equal((CommandEntryState.Answered, "stored"), (unkeep.State, unkeep.Name));
        Assert.Empty(policy.Keeps);
        Assert.Equal(("done", "trip-done"), Instructed(rig, ace, "t2", Item("trip"), 3));
        Assert.Contains(bought, Sold(rig));

        // A buy the take refuses gives its claim back, and no keep stands. Asked in a fight, the errand is taken at the lull for the way home, then refused by the check before at home.
        // The ware is picked now, one she holds none of: the trips bought their own.
        var refused = RefusedAtTheTake(rig.Logic.Scenario!.TurnOf(rig.View));
        var body = new JsonObject { ["iv"] = InstructBody.Version, ["items"] = new JsonArray(new JsonObject { ["do"] = "buy", ["wcid"] = refused.Wcid, ["have"] = 1, ["vendor"] = refused.Vendor }) };
        PlayerSend(rig, "b2", SteerKinds.Instruct, body, 4, "director");
        Assert.True(Frames(rig, ace, () => rig.Disk.HasReport("b2.1") && rig.Result("b2.1").State is not "running"), "the refused buy never ended");
        Assert.Equal(("refused", refused.Refusal), rig.Result("b2.1"));
        Assert.Contains(rig.World.Lines, l => l.StartsWith("autopilot policy: claimed at the ask of b2.1: keep ", StringComparison.Ordinal));
        Assert.Contains(rig.World.Lines, l => l.Contains("b2.1 errand order.b2.1 (1 item(s)): taken at the lull ", StringComparison.Ordinal));
        Assert.Empty(policy.Keeps);
        Assert.Contains(rig.World.Lines, l => l.Contains("(b2.1) ended refused at its take's check before, nothing of it begun: its 1 claim(s) are withdrawn", StringComparison.Ordinal));
    }
}
