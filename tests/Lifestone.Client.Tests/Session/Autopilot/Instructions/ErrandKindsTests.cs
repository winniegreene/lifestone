using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.Autopilot.Instructions.InstructionKindsTests;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 B13 (section C4 of the S5 plan): the six town errand rows' halves. The catalog half (each row's binder and its check over the chat line) answers every catalog refusal by name; the live half runs <see cref="IErrandKind.Before"/>,
/// <see cref="IErrandKind.Already"/>, <see cref="IErrandKind.Plan"/> and <see cref="IErrandKind.Proof"/> over a scripted game state and an <see cref="OrderTurn"/> (no session, no dial). Every place, edge, vendor, ware and target
/// is read from the catalogs (the travel file, the profiles, the scrivener catalog, the quest files); the loot items' weenies,
/// masks and guids are placeholders, since no catalog holds them.
/// </summary>
public sealed class ErrandKindsTests
{
    /// <summary>ACE's EquipMask HeadWear and CoverageMask Head (ACE.Entity/Enum @95ef426d): a placeholder cap's slot and parts.</summary>
    private const uint Head = 0x1, HeadCoverage = 0x4000, ArmourType = 0x2;

    /// <summary>A placeholder great cantrip: its id is the scripted spell table's, named as the SpellTable names a Major Strength (a basic attribute: useful to her).</summary>
    private const uint MajorStrength = 2576;

    private static TravelRoutes Routes => TravelRoutes.Default;

    private static string Home => Routes.StartPlace;

    private static uint HomeCell => Routes.StartLifestone.Cell;

    // ---- the rows ----
    [Fact]
    public void The_six_errand_rows_are_built_and_carry_their_live_halves_and_line_checks()
    {
        foreach (var name in new[] { "go", "get", "buy", "equip", "use", "give" })
        {
            var row = InstructionKinds.Find(name)!;
            Assert.True(row.Built);
            Assert.Null(row.Todo);
            Assert.NotNull(row.Errand);
            Assert.NotNull(row.LineRefusal);
            Assert.Same(row, InstructionKinds.ForCommand(name));
            Assert.Equal(name, row.Command);
            Assert.Equal("bad-args", row.Bind(Json($$"""{"do":"{{name}}"}""")).Refusal); // the row's binding, no stub's: an item with no arguments is bad-args
            Assert.Contains("busy", row.Refusals); // an errand is a scenario order
        }

        Assert.Null(InstructionKinds.Find("quest")!.Errand);
        Assert.Null(InstructionKinds.Find("hunt")!.Errand);
    }

    // ---- go ----
    [Fact]
    public void A_go_binds_a_place_or_an_npc_and_refuses_the_rest_by_name()
    {
        Assert.Equal("go " + Home, Bound("""{"do":"go","place":"%"}""".Replace("%", Home)).Line);
        Assert.Equal("go npc pathwarden-thorolf", Bound("""{"do":"go","npc":"pathwarden-thorolf"}""").Line);

        RefusedAs(Bound("""{"do":"go","place":"no-such-place"}"""), "unknown-place");
        var ground = GroundCatalog.All.First(g => g.Kind == GroundKind.Dungeon).Key; // a hunting ground goes by hunt
        RefusedAs(Bound($$"""{"do":"go","place":"{{ground}}"}"""), "go-ground:use-hunt");
        RefusedAs(Bound("""{"do":"go","npc":"no-such-npc"}"""), "unknown-target");
        RefusedAs(Bound("""{"do":"go","npc":"training-master"}"""), "no-route:training-master"); // the Academy is in no travel place
        RefusedAs(Bound($$"""{"do":"go","place":"{{Home}}","npc":"pathwarden-thorolf"}"""), "bad-args");
        RefusedAs(Bound("""{"do":"go"}"""), "bad-args");
        Assert.Equal("bad-args", Kinds.Go.LineRefusal(["npc"])!.Refusal);
        Assert.Null(Kinds.Go.LineRefusal([Home]));
    }

    [Fact]
    public void Before_a_go_names_the_portal_level_of_a_gated_hop()
    {
        // An edge of the travel file with a level floor, the one way into its place, from the town network (which the start reaches).
        var gated = Routes.Edges.First(e => e.MinLevel is > 1 && e.From == "town-network" && Routes.Edges.Count(x => x.To == e.To) == 1);
        var rig = new ErrandRig();
        rig.At(HomeCell);

        var refused = Kinds.Go.Instance.Before(rig.Turn(Town(level: gated.MinLevel!.Value - 1)), Item("go " + gated.To));

        Assert.Equal("portal-level:" + gated.Key, refused!.Token);
        Assert.Null(Kinds.Go.Instance.Before(rig.Turn(Town(level: gated.MinLevel.Value)), Item("go " + gated.To)));
    }

    [Fact]
    public void Before_a_go_names_a_trip_the_town_network_cannot_make()
    {
        var rig = new ErrandRig();
        rig.At(HomeCell);
        var reached = Routes.Places.First(p => p.Key != Home && Routes.WayHomeFrom(p.Key, 50).Outcome == TravelOutcome.Admitted && LeverDoors.Default.Doors.All(d => !Routes.WayHomeFrom(p.Key, 50).WayHome!.Steps.Any(s => d.Behind.Contains(s.Edge.Guid)))).Key;
        var noWayBack = Routes.Places.First(p => p.Key != Home && Routes.WayHomeFrom(p.Key, 50).Outcome != TravelOutcome.Admitted && Routes.Edges.Any(e => e.To == p.Key && e.From == Home)).Key;
        var door = Routes.Places.Select(p => (p.Key, Way: Routes.WayHomeFrom(p.Key, 50))).Where(x => x.Way.Outcome == TravelOutcome.Admitted && x.Key != Home)
            .Select(x => (x.Key, Door: LeverDoors.Default.Before(x.Way.WayHome!.Steps[0].Edge.Guid))).First(x => x.Door is not null);

        Assert.Equal("no-route:" + reached, Kinds.Go.Instance.Before(rig.Turn(Town(start: null)), Item("go " + reached))!.Token); // the trip's start is in no place
        Assert.Equal("no-way-back:" + noWayBack, Kinds.Go.Instance.Before(rig.Turn(Town(recall: false)), Item("go " + noWayBack))!.Token);
        Assert.Equal("no-way-home:" + reached, Kinds.Go.Instance.Before(rig.Turn(Town(recall: false, homeIsStart: false)), Item("go " + reached))!.Token);
        Assert.Equal("lever-door:" + door.Door!.Key, Kinds.Go.Instance.Before(rig.Turn(Town(recall: false)), Item("go " + door.Key))!.Token);
    }

    [Fact]
    public void A_go_is_already_true_where_she_stands_in_the_place_and_otherwise_plans_the_drop_of_its_last_hop()
    {
        var rig = new ErrandRig();
        rig.At(HomeCell);
        var into = Routes.Edges.First(e => e.From == "town-network" && e.To != Home && Routes.Edges.Count(x => x.To == e.To) == 1 && e.MinLevel is null);
        var turn = rig.Turn(Town());

        Assert.Equal("already", Kinds.Go.Instance.Already(turn, Item("go " + Home))!.Name);
        Assert.Null(Kinds.Go.Instance.Already(turn, Item("go " + into.To)));

        var step = Assert.Single(Kinds.Go.Instance.Plan(turn, Item("go " + into.To)));
        Assert.Equal(QuestStepKind.Go, step.Kind);
        Assert.Equal((into.DestCell, (Vector3?)into.DestOrigin), (step.Place!.Cell, step.Place.Point));
        Assert.Null(step.Target);
        Assert.Contains("edge " + into.Key, step.Fact, StringComparison.Ordinal);
        Assert.Equal("done", Kinds.Go.Instance.Proof(turn, Item("go " + into.To), stepsPassed: true)!.Name);
        Assert.Null(Kinds.Go.Instance.Proof(turn, Item("go " + into.To), stepsPassed: false));
    }

    [Fact]
    public void A_go_to_an_npc_walks_to_its_stand_with_its_target()
    {
        var stand = PlaceStands.Target("pathwarden-thorolf")!;
        var rig = new ErrandRig();
        rig.At(HomeCell);

        var step = Assert.Single(Kinds.Go.Instance.Plan(rig.Turn(Town()), Item("go npc pathwarden-thorolf")));

        Assert.Equal((stand.Cell, stand.Point, (uint?)stand.Wcid), (step.Place!.Cell, step.Place.Point, step.Target!.Wcid));
        Assert.Equal(stand.Source, step.Fact);
    }

    // ---- buy ----
    [Fact]
    public void A_buy_binds_its_line_and_refuses_a_vendor_the_catalogs_do_not_name_for_the_ware()
    {
        var vendor = HomeVendor();
        var ware = vendor.Sells[0];
        Assert.Equal($"buy {ware.Wcid} 3", Bound($$"""{"do":"buy","wcid":{{ware.Wcid}},"have":3}""").Line);
        Assert.Equal($"buy {ware.Wcid} 3 {vendor.Key}", Bound($$"""{"do":"buy","wcid":{{ware.Wcid}},"have":3,"vendor":"{{vendor.Key}}"}""").Line);

        RefusedAs(Bound($$"""{"do":"buy","wcid":{{ware.Wcid}},"have":3,"vendor":"no.such-vendor"}"""), "no-vendor:" + ware.Wcid);
        var other = PlaceStands.Vendors.First(v => v.PlaceKey is not null && v.Sells.All(s => s.Wcid != ware.Wcid));
        RefusedAs(Bound($$"""{"do":"buy","wcid":{{ware.Wcid}},"have":3,"vendor":"{{other.Key}}"}"""), "no-vendor:" + ware.Wcid);
        var reward = QuestCatalog.All.Select(q => q.Done.Item?.Wcid).OfType<uint>().First(w => !PlaceStands.ListedBy(w).Any());
        RefusedAs(Bound($$"""{"do":"buy","wcid":{{reward}},"have":1}"""), "no-vendor:" + reward);
        RefusedAs(Bound($$"""{"do":"buy","wcid":{{ware.Wcid}},"have":0}"""), "bad-args");
        var unrouted = PlaceStands.Vendors.First(v => v.PlaceKey is null && v.Sells.Count > 0);
        RefusedAs(Bound($$"""{"do":"buy","wcid":{{unrouted.Sells[0].Wcid}},"have":1,"vendor":"{{unrouted.Key}}"}"""), "no-route:" + unrouted.Key);
    }

    [Fact]
    public void Before_a_buy_reads_the_purse_and_the_pack_and_the_way_there()
    {
        var ware = HomeVendor().Sells[0];
        var line = Item($"buy {ware.Wcid} 3");

        var unread = new ErrandRig(coins: null);
        Assert.Equal("purse-unread", Kinds.Buy.Instance.Before(unread.Turn(Town()), line)!.Token);

        var full = new ErrandRig();
        full.At(HomeCell);
        for (var i = 0; i < GearKit.PackCapacity; i++)
        {
            full.Hold("Loot", 9000);
        }

        Assert.Equal("pack-full", Kinds.Buy.Instance.Before(full.Turn(Town()), line)!.Token);

        var side = new ErrandRig();
        side.SidePack();
        Assert.Equal("pack-unread", Kinds.Buy.Instance.Before(side.Turn(Town()), line)!.Token); // a side pack whose capacity is not known

        var away = new ErrandRig();
        away.At(AcademyCell());
        Assert.Equal("no-route:" + Home, Kinds.Buy.Instance.Before(away.Turn(Town(start: null)), line)!.Token); // the go's own rule, to the vendor's place

        var ready = new ErrandRig();
        ready.At(HomeCell);
        Assert.Null(Kinds.Buy.Instance.Before(ready.Turn(Town()), line));
    }

    [Fact]
    public void A_buy_is_already_true_at_the_count_and_otherwise_plans_the_go_to_the_stand_and_the_rest_with_the_reserve_kept()
    {
        var vendor = HomeVendor();
        var ware = vendor.Sells[0];
        var rig = new ErrandRig();
        rig.At(HomeCell);
        rig.Hold(ware.Name, ware.Wcid);
        var line = Item($"buy {ware.Wcid} 3");
        var turn = rig.Turn(Town(), reserve: 4321);

        Assert.Null(Kinds.Buy.Instance.Already(turn, line));
        var steps = Kinds.Buy.Instance.Plan(turn, line);
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Buy], steps.Select(s => s.Kind));
        var stand = PlaceStands.VendorsSelling(ware.Wcid).First();
        Assert.Equal((stand.Cell, stand.Point, (uint?)stand.Wcid), (steps[0].Place!.Cell, steps[0].Place!.Point, steps[0].Target!.Wcid));
        Assert.Equal((2, 4321L, (uint?)ware.Wcid, (uint?)stand.Wcid), (steps[1].Count!.Value, steps[1].KeepCoin, steps[1].Item!.Wcid, steps[1].Target!.Wcid)); // have 3, held 1
        Assert.Null(Kinds.Buy.Instance.Proof(turn, line, stepsPassed: true)); // the count is not held: no proof, whatever the steps said

        rig.Hold(ware.Name, ware.Wcid);
        rig.Hold(ware.Name, ware.Wcid);
        Assert.Equal("already", Kinds.Buy.Instance.Already(rig.Turn(Town()), line)!.Name);
        Assert.Equal("done", Kinds.Buy.Instance.Proof(rig.Turn(Town()), line, stepsPassed: true)!.Name);
    }

    // ---- get ----
    [Fact]
    public void A_get_binds_its_line_and_refuses_by_the_item_sources()
    {
        var ware = HomeVendor().Sells[0];
        Assert.Equal($"get {ware.Wcid} 2", Bound($$"""{"do":"get","wcid":{{ware.Wcid}},"have":2}""").Line);
        Assert.Equal($"get {ware.Wcid} 2 vendor", Bound($$"""{"do":"get","wcid":{{ware.Wcid}},"have":2,"from":"vendor"}""").Line);
        RefusedAs(Bound($$"""{"do":"get","wcid":{{ware.Wcid}},"have":2,"from":"ground"}"""), "not-built");
        RefusedAs(Bound($$"""{"do":"get","wcid":{{ware.Wcid}},"have":0}"""), "bad-args");
        Assert.Equal("bad-args", Kinds.Get.LineRefusal([ware.Wcid.ToString(System.Globalization.CultureInfo.InvariantCulture), "2", "chest"])!.Refusal);
        var unknown = ItemSources.Items.Max(i => i.Wcid) + 1;
        RefusedAs(Bound($$"""{"do":"get","wcid":{{unknown}},"have":1}"""), "unknown-item");
        var pick = QuestCatalog.All.SelectMany(q => q.Steps).First(s => s.Kind == QuestStepKind.PickUp && !PlaceStands.ListedBy(s.Item!.Wcid!.Value).Any());
        var floor = Bound($$"""{"do":"get","wcid":{{pick.Item!.Wcid}},"have":1}""");
        RefusedAs(floor, "not-built");
        Assert.Contains("TODO(m7-instr-get-world-object)", floor.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_get_from_a_quests_buy_step_plans_the_go_to_that_steps_place_and_the_buy_from_its_vendor()
    {
        var quest = QuestCatalog.All.First(q => q.Steps.Any(s => s.Kind == QuestStepKind.Buy && !PlaceStands.ListedBy(s.Item!.Wcid!.Value).Any()));
        var buy = quest.Steps.First(s => s.Kind == QuestStepKind.Buy);
        var go = quest.Steps.Take(buy.Index).Last(s => s.Kind == QuestStepKind.Go && s.Place is not null);
        var rig = new ErrandRig();
        rig.At(HomeCell);
        var line = Item($"get {buy.Item!.Wcid} 1 quest");

        Assert.Null(Kinds.Get.LineRefusal(line.Args));
        var steps = Kinds.Get.Instance.Plan(rig.Turn(Town()), line);

        Assert.Equal([QuestStepKind.Go, QuestStepKind.Buy], steps.Select(s => s.Kind));
        Assert.Equal((go.Place!.Cell, go.Place.Point), (steps[0].Place!.Cell, steps[0].Place!.Point));
        Assert.Equal((buy.Target!.Wcid, buy.Item.Wcid, 1), (steps[1].Target!.Wcid, steps[1].Item!.Wcid, steps[1].Count!.Value));
        Assert.Contains(buy.Source, steps[1].Fact, StringComparison.Ordinal);
        Assert.Null(Kinds.Get.Instance.Already(rig.Turn(Town()), line));
        rig.Hold(buy.Item.Name, buy.Item.Wcid!.Value);
        Assert.Equal("already", Kinds.Get.Instance.Already(rig.Turn(Town()), line)!.Name);
        Assert.Equal("done", Kinds.Get.Instance.Proof(rig.Turn(Town()), line, stepsPassed: false)!.Name); // held is the proof
    }

    [Fact]
    public void Before_a_get_from_a_vendor_reads_what_a_buy_reads()
    {
        var ware = HomeVendor().Sells[0];
        Assert.Equal("purse-unread", Kinds.Get.Instance.Before(new ErrandRig(coins: null).Turn(Town()), Item($"get {ware.Wcid} 1"))!.Token);
        var ready = new ErrandRig();
        ready.At(HomeCell);
        Assert.Null(Kinds.Get.Instance.Before(ready.Turn(Town()), Item($"get {ware.Wcid} 1")));
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Buy], Kinds.Get.Instance.Plan(ready.Turn(Town()), Item($"get {ware.Wcid} 1")).Select(s => s.Kind));
    }

    // ---- equip ----
    [Fact]
    public void An_equip_binds_a_guid_or_a_wcid_a_guid_with_a_pin_and_refuses_best_and_a_weenies_pin_as_not_built()
    {
        Assert.Equal("equip 0x80001234", Bound("""{"do":"equip","guid":"0x80001234"}""").Line);
        Assert.Equal("equip 1234", Bound("""{"do":"equip","wcid":1234}""").Line);
        Assert.Equal("equip 1234", Bound("""{"do":"equip","wcid":1234,"pin":"no"}""").Line);
        Assert.Equal("equip 0x80001234 pin", Bound("""{"do":"equip","guid":"0x80001234","pin":"yes"}""").Line); // the pin is the line's word: the book saves it
        Assert.Equal(0x80001234u, Kinds.Equip.PinOf(["0x80001234", "pin"]));
        var pinned = Bound("""{"do":"equip","wcid":1234,"pin":"yes"}""");
        RefusedAs(pinned, "not-built");
        Assert.Contains("TODO(m7-instr-pin-wcid)", pinned.Detail, StringComparison.Ordinal); // a weenie names no one copy
        Assert.Null(Kinds.Equip.LineRefusal(["0x80001234", "pin"]));
        Assert.Equal("not-built", Kinds.Equip.LineRefusal(["1234", "pin"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Equip.LineRefusal(["0x80001234", "wear"])!.Refusal);
        RefusedAs(Bound("""{"do":"equip","guid":"0x80001234","wcid":1234}"""), "bad-args");
        RefusedAs(Bound("""{"do":"equip"}"""), "bad-args");
        var best = Kinds.Equip.LineRefusal(["best"])!;
        Assert.Equal("not-built", best.Refusal);
        Assert.Contains("TODO(m7-instr-equip-best)", best.Detail, StringComparison.Ordinal);
        Assert.Equal("bad-args", Kinds.Equip.LineRefusal(["a-cap"])!.Refusal);
    }

    [Fact]
    public void Before_an_equip_names_what_it_cannot_wear()
    {
        var rig = new ErrandRig(level: 5);
        var turn = rig.Turn(Town());
        Assert.Equal("not-held", Kinds.Equip.Instance.Before(turn, Item("equip 0x80009999"))!.Token);
        Assert.Equal("not-held", Kinds.Equip.Instance.Before(turn, Item("equip 4242"))!.Token);

        var trinket = rig.Hold("Trinket", 4243);
        Assert.Equal("not-wearable", Kinds.Equip.Instance.Before(rig.Turn(Town()), Item($"equip 0x{trinket:X8}"))!.Token);

        var cap = rig.Hold("Cap", 4244, ArmourType, valid: Head, coverage: HeadCoverage);
        var blind = Item($"equip 0x{cap:X8}");
        Assert.Null(Kinds.Equip.Instance.Before(rig.Turn(Town()), blind)); // the owner's ruling 5: an unread requirement is a risk; the server's answer at the wield is the fact
        Assert.StartsWith("cant-wield:unappraised: ", Assert.Single(Kinds.Equip.Instance.Warnings(rig.Turn(Town()), blind)), StringComparison.Ordinal);

        rig.Appraise(cap, new() { [AppraisalIds.WieldType] = 7, [AppraisalIds.WieldDifficulty] = 10 }); // a level 10 wield requirement: she is level 5
        Assert.Equal("cant-wield:level", Kinds.Equip.Instance.Before(rig.Turn(Town()), blind)!.Token); // ACE refuses this wield: a fact

        var odd = rig.Hold("Odd Cap", 4253, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Appraise(odd, new() { [AppraisalIds.WieldType] = 9, [AppraisalIds.WieldDifficulty] = 1 }); // a requirement type the wield read does not read (an int stat): unread, never met
        var unread = Item($"equip 0x{odd:X8}");
        Assert.Null(Kinds.Equip.Instance.Before(rig.Turn(Town()), unread));
        Assert.StartsWith($"cant-wield:{SelfEquipJudge.WieldUnread}: ", Assert.Single(Kinds.Equip.Instance.Warnings(rig.Turn(Town()), unread)), StringComparison.Ordinal);
    }

    [Fact]
    public void Before_an_equip_that_takes_off_a_worn_great_cantrip_piece_for_one_that_casts_none_warns_naming_it_and_its_cantrips()
    {
        var spells = new Dictionary<uint, SpellInfo> { [MajorStrength] = WorldActionRig.Spell(MajorStrength, DatReaderWriter.Enums.SpellType.Enchantment) with { Name = "Major Strength" } };
        Assert.NotNull(AceCantripStatMods.Of(MajorStrength)); // a cantrip of the spell table's extract: it is named among the take-off's cantrips
        var rig = new ErrandRig();
        var worn = rig.Hold("Strength Cap", 4245, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Wear(worn, Head);
        rig.Appraise(worn, [], MajorStrength);
        var plain = rig.Hold("Plain Cap", 4246, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Appraise(plain, []);
        var turn = rig.Turn(Town(), spells: spells);
        Assert.True(CantripRoom.IsUsefulGreatPiece(rig.State, worn, spells));
        var line = Item($"equip 0x{plain:X8}");

        Assert.Null(Kinds.Equip.Instance.Before(turn, line)); // the owner's ruling 5: the order runs

        var warning = Assert.Single(Kinds.Equip.Instance.Warnings(turn, line));
        Assert.StartsWith($"keeps-great-cantrip:0x{worn:X8}: 'Strength Cap' 0x{worn:X8}", warning, StringComparison.Ordinal); // every take-off is named
        Assert.Contains("cantrips: Major Strength", warning, StringComparison.Ordinal);
        Assert.Contains("never taken off", warning, StringComparison.Ordinal); // the guard's own words
        Assert.Equal(CompiledWearGuard.Judge(rig.State, turn.Ground, turn.Context.Spells, plain).KeptWarnings(), Kinds.Equip.Instance.Warnings(turn, line)); // the station's one rule, read at the take

        var strong = rig.Hold("Strength Helm", 4247, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Appraise(strong, [], MajorStrength);
        var helm = Item($"equip 0x{strong:X8}");
        Assert.Null(Kinds.Equip.Instance.Before(rig.Turn(Town(), spells: spells), helm));
        Assert.Empty(Kinds.Equip.Instance.Warnings(rig.Turn(Town(), spells: spells), helm)); // a piece that casts one too takes it off with no risk named
    }

    [Fact]
    public void Before_an_equip_that_takes_off_a_pinned_piece_refuses_a_models_line_slot_pinned_and_warns_a_persons()
    {
        var rig = new ErrandRig();
        var worn = rig.Hold("Old Cap", 4251, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Wear(worn, Head);
        rig.Appraise(worn, []);
        var cap = rig.Hold("New Cap", 4252, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Appraise(cap, []);
        var line = Item($"equip 0x{cap:X8}");
        Assert.Null(Kinds.Equip.Instance.Before(rig.Turn(Town()), line)); // no pin: today's answer
        Assert.Empty(Kinds.Equip.Instance.Warnings(rig.Turn(Town()), line));

        Wardrobe.For(rig.State).StatePins(new HashSet<uint> { worn }, 1);
        var refused = Kinds.Equip.Instance.Before(rig.Turn(Town()), line)!;
        Assert.Equal("slot-pinned", refused.Token); // a fact, after the wield read and before the warnings
        Assert.Contains($"0x{worn:X8} 'Old Cap' is pinned", refused.Detail, StringComparison.Ordinal);
        Assert.Contains($"/unpin 0x{worn:X8}", refused.Detail, StringComparison.Ordinal);
        Assert.Equal("slot-pinned", Kinds.Equip.Instance.Before(rig.Turn(Town()), Item($"equip 0x{cap:X8} pin"))!.Token); // a pin of its own does not undo another

        var person = line with { Person = true };
        Assert.Null(Kinds.Equip.Instance.Before(rig.Turn(Town()), person)); // a person's own wear always wins
        Assert.StartsWith($"slot-pinned:0x{worn:X8}: 'Old Cap' is pinned; a person's wear wins: it comes off and stays pinned, not worn", Assert.Single(Kinds.Equip.Instance.Warnings(rig.Turn(Town()), person)), StringComparison.Ordinal);
    }

    [Fact]
    public void An_equip_with_a_pin_is_already_and_done_by_its_guid_worn()
    {
        var rig = new ErrandRig();
        var cap = rig.Hold("Cap", 4254, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Appraise(cap, []);
        var line = Item($"equip 0x{cap:X8} pin");
        Assert.Null(Kinds.Equip.Instance.Before(rig.Turn(Town()), line));
        Assert.Null(Kinds.Equip.Instance.Already(rig.Turn(Town()), line));
        Assert.Equal([QuestStepKind.Wear], Kinds.Equip.Instance.Plan(rig.Turn(Town()), line).Select(s => s.Kind));
        Assert.Equal(cap, Kinds.Equip.Instance.Plan(rig.Turn(Town()), line).Single().ItemGuid);

        rig.Wear(cap, Head);
        Assert.Equal("already", Kinds.Equip.Instance.Already(rig.Turn(Town()), line)!.Name);
        Assert.Equal("done", Kinds.Equip.Instance.Proof(rig.Turn(Town()), line, stepsPassed: true)!.Name);
    }

    [Fact]
    public void Before_an_equip_needs_main_pack_room_for_its_take_offs_and_warns_of_a_held_back_caster()
    {
        var rig = new ErrandRig();
        var worn = rig.Hold("Old Cap", 4248, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Wear(worn, Head);
        rig.Appraise(worn, []);
        var cap = rig.Hold("New Cap", 4249, ArmourType, valid: Head, coverage: HeadCoverage);
        rig.Appraise(cap, []);
        while (PackView.MainPackFree(rig.State) > 0)
        {
            rig.Hold("Loot", 9000);
        }

        Assert.Equal("pack-full", Kinds.Equip.Instance.Before(rig.Turn(Town()), Item($"equip 0x{cap:X8}"))!.Token);

        var caster = new ErrandRig();
        var wand = caster.Hold("Wand", 4250, SelfEquipJudge.CasterType, valid: SelfEquipJudge.Held);
        caster.Appraise(wand, []);
        Wardrobe.For(caster.State).HeldBack.Hold(wand, "a refused wield (the test's)");
        var held = Item($"equip 0x{wand:X8}");
        Assert.Null(Kinds.Equip.Instance.Before(caster.Turn(Town()), held)); // the memory of a refused wield is a risk; the server answers the order's wield
        var warning = Assert.Single(Kinds.Equip.Instance.Warnings(caster.Turn(Town()), held));
        Assert.StartsWith("held-back: ", warning, StringComparison.Ordinal);
        Assert.Contains("a refused wield (the test's)", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void An_equip_of_a_weenie_no_copy_of_which_is_held_plans_an_unpinned_wear_and_is_left_to_its_step_only_after_a_buy_or_get_of_it()
    {
        var rig = new ErrandRig();
        var turn = rig.Turn(Town());
        var byWcid = Item("equip 4254", "g8.3");

        var wear = Assert.Single(Kinds.Equip.Instance.Plan(turn, byWcid)); // nothing held: the step wears the first held unworn copy
        Assert.Equal((QuestStepKind.Wear, (uint?)null, (uint?)4254u), (wear.Kind, wear.ItemGuid, wear.Item!.Wcid));
        Assert.Contains("TODO(m7-equip-best-copy)", wear.Fact, StringComparison.Ordinal);

        Assert.Equal("g8.1", Kinds.Equip.BroughtBy(byWcid, [Item("buy 4254 1", "g8.1"), Item("buy 4255 1", "g8.2")]));
        Assert.Equal("g8.2", Kinds.Equip.BroughtBy(byWcid, [Item("buy 4255 1", "g8.1"), Item("get 4254 2 vendor", "g8.2")]));
        Assert.Null(Kinds.Equip.BroughtBy(byWcid, [Item("buy 4255 1", "g8.1")])); // nothing earlier brings it
        Assert.Null(Kinds.Equip.BroughtBy(Item("equip 0x80004254", "g8.3"), [Item("buy 4254 1", "g8.1")])); // a guid must be held at the take
    }

    [Fact]
    public void An_equip_is_already_true_for_a_worn_guid_or_any_worn_copy_and_otherwise_plans_a_pinned_wear()
    {
        var rig = new ErrandRig();
        var first = rig.Hold("Cap", 4251, ArmourType, valid: Head, coverage: HeadCoverage);
        var second = rig.Hold("Cap", 4251, ArmourType, valid: Head, coverage: HeadCoverage);
        var turn = rig.Turn(Town());

        var byGuid = Assert.Single(Kinds.Equip.Instance.Plan(turn, Item($"equip 0x{second:X8}")));
        Assert.Equal((QuestStepKind.Wear, (uint?)second, (uint?)4251u), (byGuid.Kind, byGuid.ItemGuid, byGuid.Item!.Wcid));
        var byWcid = Assert.Single(Kinds.Equip.Instance.Plan(turn, Item("equip 4251")));
        var firstInPack = rig.State.Self.Inventory.Pack.First(e => e.Guid == first || e.Guid == second).Guid; // the pack's order (a put at slot 0 goes first)
        Assert.Equal((uint?)firstInPack, byWcid.ItemGuid); // the first held unworn copy (TODO(m7-equip-best-copy))
        Assert.Contains("TODO(m7-equip-best-copy)", byWcid.Fact, StringComparison.Ordinal);
        Assert.Null(Kinds.Equip.Instance.Already(turn, Item($"equip 0x{second:X8}")));

        rig.Wear(first, Head);
        turn = rig.Turn(Town());
        Assert.Equal("already", Kinds.Equip.Instance.Already(turn, Item("equip 4251"))!.Name);
        Assert.Equal("already", Kinds.Equip.Instance.Already(turn, Item($"equip 0x{first:X8}"))!.Name);
        Assert.Null(Kinds.Equip.Instance.Already(turn, Item($"equip 0x{second:X8}"))); // the order named the other copy
        Assert.Equal("done", Kinds.Equip.Instance.Proof(turn, Item($"equip 0x{first:X8}"), stepsPassed: true)!.Name);
        Assert.Null(Kinds.Equip.Instance.Proof(turn, Item($"equip 0x{second:X8}"), stepsPassed: true));
    }

    // ---- use ----
    [Fact]
    public void A_use_binds_a_catalog_target_with_a_check_and_refuses_one_with_none()
    {
        // quests/pathwarden.json: the chest is used with the supply key, and the step's place is its check.
        var use = QuestCatalog.Get("pathwarden").Steps.First(s => s.Kind == QuestStepKind.Use && s.Item is not null);
        var key = PlaceStands.Targets.Single(t => t.Wcid == use.Target!.Wcid).Key;
        Assert.Equal($"use {key} {use.Item!.Wcid}", Bound($$"""{"do":"use","target":"{{key}}","item":{{use.Item.Wcid}}}""").Line);

        RefusedAs(Bound("""{"do":"use","target":"no-such-thing"}"""), "unknown-target");
        RefusedAs(Bound("""{"do":"use","target":"training-master"}"""), "no-route:training-master");
        var none = Bound("""{"do":"use","target":"pathwarden-thorolf"}"""); // no catalog use step names him
        RefusedAs(none, "use:no-check");
        Assert.Contains("TODO(m7-instr-use-check)", none.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_use_needs_its_item_held_and_plans_the_go_and_the_paired_steps_check()
    {
        var use = QuestCatalog.Get("pathwarden").Steps.First(s => s.Kind == QuestStepKind.Use && s.Item is not null);
        var target = PlaceStands.Targets.Single(t => t.Wcid == use.Target!.Wcid);
        var line = Item($"use {target.Key} {use.Item!.Wcid}");
        var rig = new ErrandRig();
        rig.At(HomeCell);

        Assert.Equal("not-held", Kinds.Use.Instance.Before(rig.Turn(Town()), line)!.Token);
        rig.Hold(use.Item.Name, use.Item.Wcid!.Value);
        Assert.Null(Kinds.Use.Instance.Before(rig.Turn(Town()), line));
        Assert.Null(Kinds.Use.Instance.Already(rig.Turn(Town()), line)); // resume uncertain: never already

        var steps = Kinds.Use.Instance.Plan(rig.Turn(Town()), line);
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Use], steps.Select(s => s.Kind));
        Assert.Equal((use.Place, use.Expect, use.Target, use.Item), (steps[1].Place, steps[1].Expect, steps[1].Target, steps[1].Item));
        Assert.StartsWith(use.Source, steps[1].Fact, StringComparison.Ordinal); // the paired step's source, copied
        Assert.Equal("done", Kinds.Use.Instance.Proof(rig.Turn(Town()), line, stepsPassed: true)!.Name);
        Assert.Null(Kinds.Use.Instance.Proof(rig.Turn(Town()), line, stepsPassed: false));
    }

    // ---- give ----
    [Fact]
    public void A_give_binds_a_catalog_npc_and_an_item_and_refuses_the_rest_by_name()
    {
        Assert.Equal("give pathwarden-thorolf 1234", Bound("""{"do":"give","target":"pathwarden-thorolf","item":1234}""").Line);
        RefusedAs(Bound("""{"do":"give","target":"pathwarden-thorolf"}"""), "bad-args"); // the item is needed
        RefusedAs(Bound("""{"do":"give","target":"no-such-npc","item":1234}"""), "unknown-target");
        RefusedAs(Bound("""{"do":"give","target":"training-master","item":1234}"""), "no-route:training-master");
        Assert.Equal("bad-args", Kinds.Give.LineRefusal(["pathwarden-thorolf"])!.Refusal);
    }

    [Fact]
    public void A_give_needs_its_item_held_and_takes_its_check_from_a_paired_catalog_step_or_names_the_todo()
    {
        // quests/tusk-armored.json: the give of the tusk to Brighteyes, with its check.
        var give = QuestCatalog.Get("tusk-armored").Steps.First(s => s.Kind == QuestStepKind.Give);
        var target = PlaceStands.Targets.Single(t => t.Wcid == give.Target!.Wcid);
        var line = Item($"give {target.Key} {give.Item!.Wcid}");
        var rig = new ErrandRig();
        rig.At(HomeCell);

        Assert.Equal("not-held", Kinds.Give.Instance.Before(rig.Turn(Town()), line)!.Token);
        rig.Hold(give.Item.Name, give.Item.Wcid!.Value);
        Assert.Null(Kinds.Give.Instance.Before(rig.Turn(Town()), line));
        var paired = Kinds.Give.Instance.Plan(rig.Turn(Town()), line);
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Give], paired.Select(s => s.Kind));
        Assert.Equal((give.Expect, give.Target, (string?)null), (paired[1].Expect, paired[1].Target, paired[1].Todo));

        var unpaired = Kinds.Give.Instance.Plan(rig.Turn(Town()), Item($"give pathwarden-thorolf {give.Item.Wcid}"));
        Assert.True(unpaired[1].Expect.IsEmpty);
        Assert.StartsWith("TODO(m7-instr-give-unpaired)", unpaired[1].Todo, StringComparison.Ordinal);
        Assert.Null(Kinds.Give.Instance.Already(rig.Turn(Town()), line));
        Assert.Equal("done", Kinds.Give.Instance.Proof(rig.Turn(Town()), line, stepsPassed: true)!.Name);
    }

    [Fact]
    public void Before_a_give_or_a_use_reads_the_way_there_first_so_not_held_alone_can_be_left_to_an_earlier_buy()
    {
        var give = QuestCatalog.Get("tusk-armored").Steps.First(s => s.Kind == QuestStepKind.Give);
        var giveTo = PlaceStands.Targets.Single(t => t.Wcid == give.Target!.Wcid);
        var use = QuestCatalog.Get("pathwarden").Steps.First(s => s.Kind == QuestStepKind.Use && s.Item is not null);
        var useOn = PlaceStands.Targets.Single(t => t.Wcid == use.Target!.Wcid);
        var away = new ErrandRig(); // nothing held
        away.At(AcademyCell());
        var turn = away.Turn(Town(start: null));
        var giveLine = Item($"give {giveTo.Key} {give.Item!.Wcid}", "g9.2");
        var useLine = Item($"use {useOn.Key} {use.Item!.Wcid}", "g9.2");

        Assert.StartsWith("no-route:", Kinds.Give.Instance.Before(turn, giveLine)!.Token, StringComparison.Ordinal); // a fact of the way there, read before the item
        Assert.StartsWith("no-route:", Kinds.Use.Instance.Before(turn, useLine)!.Token, StringComparison.Ordinal);

        Assert.Equal("g9.1", Kinds.Buy.BroughtBy(giveLine, [Item($"buy {give.Item.Wcid} 1", "g9.1")]));
        Assert.Equal("g9.1", Kinds.Buy.BroughtBy(useLine, [Item($"get {use.Item.Wcid} 1", "g9.1")]));
        Assert.Null(Kinds.Buy.BroughtBy(giveLine, [Item($"buy {give.Item.Wcid + 1} 1", "g9.1")])); // another weenie
        Assert.Null(Kinds.Buy.BroughtBy(Item($"use {useOn.Key}", "g9.2"), [Item($"buy {use.Item.Wcid} 1", "g9.1")])); // a use of the target alone holds nothing
        Assert.Null(Kinds.Buy.BroughtBy(Item("equip 0x80004254", "g9.2"), [Item("buy 4254 1", "g9.1")])); // an equip by guid names one held copy
        Assert.Equal("g9.1", Kinds.Buy.BroughtBy(Item("equip 4254", "g9.2"), [Item("buy 4254 1", "g9.1")]));
    }

    // ---- the plans compile ----
    [Fact]
    public void Every_kinds_plan_compiles_through_the_one_loader_and_the_stand_reached_is_one_go()
    {
        var vendor = HomeVendor();
        var ware = vendor.Sells[0];
        var give = QuestCatalog.Get("tusk-armored").Steps.First(s => s.Kind == QuestStepKind.Give);
        var giveTo = PlaceStands.Targets.Single(t => t.Wcid == give.Target!.Wcid);
        var rig = new ErrandRig();
        rig.At(HomeCell);
        rig.Hold(give.Item!.Name, give.Item.Wcid!.Value);
        var cap = rig.Hold("Cap", 4252, ArmourType, valid: Head, coverage: HeadCoverage);
        var turn = rig.Turn(Town(), reserve: 100);
        var lines = new[] { $"go {giveTo.PlaceKey}", $"give {giveTo.Key} {give.Item.Wcid}", $"buy {ware.Wcid} 2 {vendor.Key}", $"buy {ware.Wcid} 3 {vendor.Key}", $"equip 0x{cap:X8}" };
        var items = lines.Select((l, i) => Item(l, "g7." + (i + 1))).Select(i => (i, InstructionKinds.Find(i.Do)!.Errand!.Plan(turn, i))).ToList();

        Assert.True(ErrandCompiler.TryCompile("order.g7.1", "order g7", new QuestPlace(HomeCell, null, "home"), items, DateTimeOffset.UnixEpoch, out var compiled, out var failure), failure?.Detail);
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Go, QuestStepKind.Give, QuestStepKind.Go, QuestStepKind.Buy, QuestStepKind.Buy, QuestStepKind.Wear], compiled.Quest.Steps.Select(s => s.Kind));
        Assert.True(compiled.Quest.Compiled);
    }

    private static InstructionBind Bound(string json)
    {
        var element = Json(json);
        return InstructionKinds.Find(element.GetProperty("do").GetString()!)!.Bind(element);
    }

    private static ErrandItem Item(string line, string id = "t.1")
    {
        Assert.True(CommandLine.TryParse(line, out var request, out var error), error);
        return new ErrandItem(id, request!.Name, request.Args, line);
    }

    private static TownTripInput Town(string? start = "", int level = 50, bool recall = true, bool homeIsStart = true) => new(start == string.Empty ? Home : start, level, recall, homeIsStart);

    /// <summary>The first routed home vendor that lists a ware, by the profiles.</summary>
    private static VendorListing HomeVendor() => PlaceStands.Vendors.First(v => v.PlaceKey == Home && v.Sells.Count > 0);

    /// <summary>A cell in the Academy's landblock, which no travel place holds (quests/academy.json's go to the Training Master).</summary>
    private static uint AcademyCell() => QuestCatalog.Get("academy").Steps.First(s => s.Kind == QuestStepKind.Go && s.Target?.Name == "Training Master").Place!.Cell;

    /// <summary>A scripted read model: the climber at a level, her coin (or none read), what she holds and wears, and the take's read view.</summary>
    private sealed class ErrandRig
    {
        private static uint _event = 7000;
        private readonly int _level;

        private readonly VendorRig? _vendor;
        private readonly WorldActionRig? _unread;

        public ErrandRig(int level = 30, int? coins = 100_000)
        {
            _level = level;
            var description = new PlayerDescriptionMsg { IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, level) };
            if (coins is { } c)
            {
                _vendor = new VendorRig(c, description);
            }
            else
            {
                _unread = new WorldActionRig(); // no CoinValue ever arrives: the purse is unread
                _unread.H.Describe(description);
            }

            State.Self.Name = MageTemplate.ClimberName;
            State.Policy = Policies.Climber();
        }

        public VendorRig V => _vendor ?? throw new InvalidOperationException("a rig with an unread purse holds nothing");

        public GameState State => _vendor?.State ?? _unread!.H.State;

        public uint Hold(string name, uint wcid, uint itemType = 0x80, uint? valid = null, uint? coverage = null)
        {
            var guid = V.NextGuid();
            V.Arrive(guid, name, wcid, itemType, 10, validLocations: valid, priority: coverage);
            V.Put(guid);
            V.Tick();
            return guid;
        }

        public void SidePack()
        {
            var guid = V.NextGuid();
            V.Arrive(guid, "Pack", 136, 0x200, 65);
            V.Put(guid, containerType: 1);
            V.Tick();
        }

        public void Wear(uint guid, uint at)
        {
            V.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)at));
            V.Tick();
        }

        public void At(uint cell) => V.StandAt(cell, new Vector3(100f, 100f, 0f));

        public void Appraise(uint guid, Dictionary<uint, int> ints, params uint[] spells) => V.R.H.R.Reducer.OnIdentifyResponse(V.R.H.R.Context, new GameEventHeader(VendorRig.Player, ++_event, 0x00C9), new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | (spells.Length == 0 ? 0 : IdentifyResponseFlags.SpellBook),
            true,
            ints.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. spells],
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null));

        public OrderTurn Turn(TownTripInput town, long reserve = 0, Dictionary<uint, SpellInfo>? spells = null)
        {
            var context = new JourneyContext { Character = MageTemplate.ClimberName, Account = "test", Log = NullLogSink.Instance, Travel = new PlaceTravel(), Spells = spells ?? [] };
            return new OrderTurn { State = State, Level = _level, Now = DateTimeOffset.UnixEpoch, Ground = context.Dungeon, Context = context, Town = town, Reserve = reserve };
        }
    }
}
