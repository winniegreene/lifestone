using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

public sealed class GrowingEquipmentTests(ITestOutputHelper output)
{
    private const uint Old = 0x80001701, Higher = 0x80001702, Lower = 0x80001703, Ring = 0x80001704, Unread = 0x80001705;
    private const uint Back = (uint)EquipMask.Cloak, Blue = (uint)EquipMask.SigilOne;
    private const long Billion = 1_000_000_000;

    [Theory]
    [InlineData(81)]
    [InlineData(68)]
    public void Skill_cloak_must_match_the_cap_and_can_start_at_zero_even_against_an_active_weave(int set)
    {
        var worn = Piece(Old, Back, Read(Old, 70, 2, 3 * Billion, reduction: true));
        var same = Piece(Higher, Back, Read(Higher, set, 2, proc: 5753));
        var lower = Piece(Lower, Back, Read(Lower, set, 1, Billion, proc: 5753));
        var higher = Piece(Higher, Back, Read(Higher, set, 3, proc: 5753));
        Assert.Equal((9, 9), (worn.Current, worn.Potential));
        Assert.Equal((0, 10), (same.Current, same.Potential));
        Assert.Equal(14, higher.Potential);
        Assert.True(GrowingEquipment.Beats(same, worn));
        Assert.True(GrowingEquipment.Beats(higher, worn));
        Assert.False(GrowingEquipment.Beats(lower, worn));
        Assert.False(GrowingEquipment.Beats(worn, same));
        Assert.False(GrowingEquipment.Beats(lower, same));
        Assert.False(GrowingEquipment.Beats(same, higher));
        Assert.False(GrowingEquipment.Beats(same, same));
        var otherBonus = Piece(Old, Back, Read(Old, 70, 2, Billion, reduction: true) with { SpellBook = [1234] });
        Assert.False(GrowingEquipment.Beats(higher, otherBonus));
        Assert.False(GrowingEquipment.Beats(Piece(Higher, Back, Read(Higher, 71, 3, proc: 5753)), worn));
    }

    [Fact]
    public void One_reduction_proc_does_not_turn_an_irrelevant_cap_three_weave_into_an_upgrade()
    {
        var worn = Piece(Old, Back, Read(Old, 70, 2, 111_773_500, reduction: true));
        var offSkill = Piece(Lower, Back, Read(Lower, 76, 3, reduction: true));
        Assert.Equal((0, 9), (worn.Current, worn.Potential));
        Assert.Equal(5, offSkill.Potential);
        Assert.False(GrowingEquipment.Beats(offSkill, worn));
        var sigil = Piece(Higher, Blue, Read(Higher, 35, 2, Billion, proc: 5206));
        Assert.Equal((9, 18), (sigil.Current, sigil.Potential));
    }

    [Fact]
    public void Skill_cloak_priority_respects_character_level_pins_and_the_incumbent_cap()
    {
        const uint equalCap = 0x80001706, reduction = 0x80001707;
        var rig = new WorldActionRig();
        var state = rig.H.State;
        Stage(rig, Old, 44858, Back, Read(Old, 70, 2, 111_773_500, reduction: true));
        Stage(rig, Lower, 44850, Back, Read(Lower, 81, 1, proc: 5753));
        Stage(rig, Higher, 44850, Back, Read(Higher, 68, 4, proc: 5753));
        Stage(rig, equalCap, 44850, Back, Read(equalCap, 81, 2, proc: 5753));
        Stage(rig, reduction, 44850, Back, Read(reduction, 81, 3, reduction: true));
        rig.Describe([new(Lower, 0), new(Higher, 0), new(equalCap, 0), new(reduction, 0)], [new EquippedDesc(Old, Back, 0)]);
        rig.PrivateInt(25, 114);
        Assert.False(GrowingEquipment.KeepsCloak(state, Object(state, Lower)));
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Higher)));
        Assert.Contains("keep for later level", GrowingEquipment.CloakReview(state, Object(state, Higher)), StringComparison.Ordinal);
        Assert.Equal(equalCap, GrowingEquipment.Best(state, Back)?.Item.Guid);
        rig.PrivateInt(25, 120);
        Assert.Equal(Higher, GrowingEquipment.Best(state, Back)?.Item.Guid);
        Wardrobe.For(state).StatePins(new HashSet<uint> { Old }, 1);
        Assert.Null(GrowingEquipment.Best(state, Back));
    }

    [Theory]
    [InlineData(81, 111_773_500)]
    [InlineData(68, Billion)]
    public void Confirmed_skill_cloak_swap_protects_only_the_actual_backup_at_the_merchant(int set, long xp)
    {
        var rig = new WorldActionRig();
        var state = rig.H.State;
        state.Policy = Policies.ModelClimber();
        Stage(rig, Old, 44858, Back, Read(Old, 70, 2, xp, reduction: true));
        Stage(rig, Lower, 44858, Back, Read(Lower, 70, 2, reduction: true));
        Stage(rig, Higher, 44850, Back, Read(Higher, set, 2, proc: 5753));
        rig.Describe([new(Higher, 0), new(Lower, 0)], [new EquippedDesc(Old, Back, 0)]);
        rig.PrivateInt(25, 114);
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Higher)));
        var lines = new List<string>();
        using var swap = GrowingEquipment.WearBest(new J3aView(rig), Back, lines.Add).GetEnumerator();
        Assert.True(swap.MoveNext());
        rig.Tick();
        rig.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Old, WorldActionRig.Player, 0, 0));
        rig.Tick();
        Assert.True(swap.MoveNext());
        rig.Tick();
        Assert.Null(Wardrobe.For(state).CloakBackupGuid);
        rig.Server((p, s) => AceM3Writers.WieldObject(p, s, Higher, (int)Back));
        rig.Tick();
        Assert.False(swap.MoveNext());
        Assert.Equal(Old, Wardrobe.For(state).CloakBackupGuid);
        Assert.Null(GrowingEquipment.Best(state, Back));
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Old)));
        Assert.False(GrowingEquipment.KeepsCloak(state, Object(state, Lower)));
        var book = SaleContext.For(state, GroundCatalog.Get("tusker-armory"), "Qwinnie",
            new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>());
        var answer = SaleVerdict.Of(Old, Object(state, Old), false, book);
        Assert.Equal(PackAction.Keep, answer.Action);
        Assert.Equal("combat-cloak", answer.Rule);
    }

    [Fact]
    public void A_fresh_session_restores_the_exact_backup_before_review_even_after_a_run_tag_change()
    {
        var store = new MemoryCheckpointStore();
        void Start(string tag, uint? initial)
        {
            var (world, model) = TrophyQuestTests.MakeClimber(output, tusk: false);
            var wardrobe = Wardrobe.For(world.Trip.Vendor.State);
            wardrobe.CloakBackupGuid = initial;
            var job = world.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, RunTag = tag }, store);
            job.BuffsForTest = model.BuffsForTest;
            job.TrophyQuests = model.TrophyQuests;
            world.Run(job, a => a.State == AutopilotState.Fight, 6000);
            Assert.Equal(Old, wardrobe.CloakBackupGuid);
        }
        Start("first", Old);
        Start("second", null);
    }

    [Fact]
    public void Backup_survives_a_changed_run_tag_with_no_banked_items_only_for_the_same_character()
    {
        const uint guid = 0x500001D3;
        var store = new MemoryCheckpointStore
        {
            Json = new AutopilotCheckpoint { Character = "Qwinnie", CharacterGuid = guid, RunTag = "old", Completed = true, CloakBackupGuid = Old }.ToJson(),
        };
        Assert.Null(AutopilotCheckpoint.ReadStoredGear(store, "Qwinnie", guid, out var backup, out _));
        Assert.Equal(Old, backup);
        AutopilotCheckpoint.ReadStoredGear(store, "Qwinnie", guid + 1, out var other, out _);
        Assert.Null(other);
    }

    [Fact]
    public void Keeps_the_incumbent_when_the_combat_cloak_requires_a_higher_character_level()
    {
        var rig = new WorldActionRig();
        Stage(rig, Old, 44850, Back, Read(Old, 55, 2, 155_590_747, proc: 1784));
        Stage(rig, Higher, 44850, Back, Read(Higher, 81, 4, reduction: true));
        Stage(rig, Lower, 44850, Back, Read(Lower, 68, 3, reduction: true));
        Stage(rig, Ring, 44850, Back, Read(Ring, 81, 3, proc: 1784));
        rig.Describe([new ContentDesc(Higher, 0), new ContentDesc(Lower, 0), new ContentDesc(Ring, 0)],
            [new EquippedDesc(Old, Back, 0)]);
        rig.PrivateInt(25, 94);

        var state = rig.H.State;
        Assert.Equal(Lower, GrowingEquipment.Best(state, Back)?.Item.Guid);
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Old)));
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Higher)));
        Assert.False(GrowingEquipment.KeepsCloak(state, Object(state, Ring)));
        Assert.False(ArmourStore.IsWeighed(new GearCandidate(Old, "cloak", 4, Back, 1, 0, null)));

        rig.PrivateInt(25, 120);
        Assert.Equal(Higher, GrowingEquipment.Best(state, Back)?.Item.Guid);
    }

    [Fact]
    public void Protects_ranked_combat_bonuses_and_does_not_rotate_equal_cloaks()
    {
        var worn = Piece(Old, Back, Read(Old, 68, 2, Billion, reduction: true));
        var equal = Piece(Lower, Back, Read(Lower, 68, 2, Billion, reduction: true));
        var unranked = Piece(Higher, Back, Read(Higher, 68, 5, reduction: true));
        var higher = Piece(Higher, Back, Read(Higher, 68, 5, Billion, reduction: true));
        var changedDefense = Piece(Higher, Back, Read(Higher, 81, 5, 2 * Billion, reduction: true));

        Assert.False(GrowingEquipment.Beats(equal, worn));
        Assert.False(GrowingEquipment.Beats(unranked, worn));
        Assert.False(GrowingEquipment.Beats(changedDefense, worn));
        Assert.True(GrowingEquipment.Beats(higher, worn));
        Assert.Equal((1, 5, (ulong)Billion, 3 * (ulong)Billion), (higher.Growth.Rank, higher.Growth.Cap, higher.Growth.TotalXp, higher.Growth.NextXp));

        var activeLore = Piece(Old, Back, Read(Old, 50, 2, 3 * Billion, proc: 5753));
        var saferButLessLore = Piece(Higher, Back, Read(Higher, 50, 3, Billion, reduction: true));
        Assert.False(GrowingEquipment.Beats(saferButLessLore, activeLore));
    }

    [Fact]
    public void Blue_needs_level_slot_unlock_and_revealed_appraisal()
    {
        var rig = new WorldActionRig();
        Stage(rig, Higher, 42635, Blue, Read(Higher, 35, 2, proc: 5206));
        Stage(rig, Lower, 42635, Blue, Read(Lower, 37, 2, proc: 5205));
        Stage(rig, Unread, 42635, 0, Read(Unread, 35, 5, proc: 5206));
        rig.Describe([new ContentDesc(Higher, 0), new ContentDesc(Lower, 0), new ContentDesc(Unread, 0)]);
        rig.PrivateInt(25, 74);
        rig.PrivateInt(322, 1);

        Assert.Null(GrowingEquipment.Best(rig.H.State, Blue));
        rig.PrivateInt(25, 94);
        rig.PrivateInt(322, 2);
        Assert.Null(GrowingEquipment.Best(rig.H.State, Blue));
        rig.PrivateInt(322, 3);
        Assert.Equal(Higher, GrowingEquipment.Best(rig.H.State, Blue)?.Item.Guid);
    }

    [Fact]
    public void Yellow_selects_its_own_revealed_color_and_checks_level_150_and_bit_two()
    {
        const uint yellow = (uint)EquipMask.SigilTwo;
        var rig = new WorldActionRig();
        Stage(rig, Higher, 42637, yellow, Read(Higher, 35, 2, proc: 5206));
        Stage(rig, Lower, 42636, yellow, Read(Lower, 35, 5, proc: 5206));
        Stage(rig, Unread, 42637, 0, Read(Unread, 35, 5, proc: 5206));
        rig.Describe([new ContentDesc(Higher, 0), new ContentDesc(Lower, 0), new ContentDesc(Unread, 0)]);
        rig.PrivateInt(25, 149);
        rig.PrivateInt(322, 2);

        Assert.Null(GrowingEquipment.Best(rig.H.State, yellow));
        rig.PrivateInt(25, 150);
        rig.PrivateInt(322, 1);
        Assert.Null(GrowingEquipment.Best(rig.H.State, yellow));
        rig.PrivateInt(322, 3);
        Assert.Equal(Higher, GrowingEquipment.Best(rig.H.State, yellow)?.Item.Guid);
    }

    [Fact]
    public void Locked_blue_backlog_releases_only_the_43_verified_cap_ones_and_respects_holds()
    {
        var rig = new WorldActionRig();
        var state = rig.H.State;
        state.Policy = Policies.ModelClimber();
        var ids = Enumerable.Range(0, 61).Select(i => 0x80007100u + (uint)i).ToArray();
        foreach (var id in ids) Stage(rig, id, 42635, 0, Read(id, 0, id < ids[43] ? 1 : 2));
        Stage(rig, Unread, 42635, 0, null);
        Stage(rig, Lower, GrowingEquipment.YellowWcid, 0, Read(Lower, 0, 1));
        Stage(rig, Old, 42635, Blue, Read(Old, 38, 1, proc: 5206));
        rig.Describe([.. ids.Select(g => new ContentDesc(g, 0)), new(Unread, 0), new(Lower, 0), new(Old, 0)], []);
        rig.PrivateInt(25, 110);
        var book = SaleContext.For(state, GroundCatalog.Get("tusker-armory"), "Qwinnie",
            new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>());
        Assert.True(GrowingEquipment.SigilSurplus(state).SetEquals(ids.Take(43)));
        foreach (var id in ids.Take(43))
        {
            var item = Object(state, id);
            Assert.Equal(PackAction.Sell, SaleVerdict.Of(id, item, true, book).Action);
            Assert.Equal(PackAction.Keep, SaleVerdict.Of(id, item, false, book with { OrderPinned = _ => true }).Action);
            Assert.Equal(PackAction.Keep, SaleVerdict.Of(id, item, true, book with { OrderKept = _ => "keep" }).Action);
        }
        foreach (var id in ids.Skip(43).Concat([Unread, Lower, Old]))
            Assert.Equal(PackAction.Keep, SaleVerdict.Of(id, Object(state, id), false, book).Action);
        rig.PrivateInt(322, 1);
        Assert.Empty(GrowingEquipment.SigilSurplus(state));
    }

    [Fact]
    public void Two_higher_cap_blues_are_not_enough_to_sell_a_sealed_starter()
    {
        var rig = new WorldActionRig();
        Stage(rig, Lower, 42635, 0, Read(Lower, 0, 1));
        Stage(rig, Higher, 42635, 0, Read(Higher, 0, 2));
        Stage(rig, Old, 42635, 0, Read(Old, 0, 2));
        rig.Describe([new(Lower, 0), new(Higher, 0), new(Old, 0)], []);
        Assert.Empty(GrowingEquipment.SigilSurplus(rig.H.State));
    }

    [Fact]
    public void A_full_blue_backlog_sells_only_reviewed_extras_after_wield_in_either_pack()
    {
        var rig = new WorldActionRig();
        var state = rig.H.State;
        state.Policy = Policies.ModelClimber();
        Stage(rig, Old, 42635, Blue, Read(Old, 35, 2, proc: 5206));
        Stage(rig, Higher, 42635, Blue, Read(Higher, 36, 2, proc: 5206));
        Stage(rig, Lower, 42635, Blue, Read(Lower, 35, 2, proc: 5204));
        Stage(rig, Unread, 42635, Blue, null);
        Stage(rig, Ring, 42635, 0, null);
        var extras = Enumerable.Range(0, 58).Select(i => 0x80007100u + (uint)i).ToArray();
        foreach (var id in extras) Stage(rig, id, 42635, Blue, Read(id, 37, 1, proc: 5205));
        rig.Describe([new(Higher, 0), new(Lower, 0), new(Unread, 0), new(Ring, 0),
            ..extras.Select(g => new ContentDesc(g, 0))], [new EquippedDesc(Old, Blue, 0)]);
        rig.PrivateInt(25, 110);
        Assert.Empty(GrowingEquipment.SigilSurplus(state));
        Assert.Equal(0, GrowingEquipment.ReviewRoom(state, Blue));
        rig.PrivateInt(322, 1);
        Assert.Equal(2, GrowingEquipment.ReviewRoom(state, Blue));
        Assert.Equal(3, GrowingEquipment.ReviewRoom(state, GrowingEquipment.YellowSlot));
        Assert.True(GrowingEquipment.SigilSurplus(state).SetEquals(extras));
        var book = SaleContext.For(state, GroundCatalog.Get("tusker-armory"), "Qwinnie",
            new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>());
        foreach (var guid in new[] { Old, Higher, Lower, Ring, Unread })
            Assert.Equal(PackAction.Keep, SaleVerdict.Of(guid, Object(state, guid), false, book).Action);
        var extra = Object(state, extras[0]);
        Assert.DoesNotContain(CantripRoom.SellLoot(state, book), loot => loot.Guid == extra.Guid);
        Assert.Equal(PackAction.Sell, SaleVerdict.Of(extra.Guid, extra, false, book).Action);
        Assert.Equal(PackAction.Sell, SaleVerdict.Of(extra.Guid, extra, true, book).Action);
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(extra.Guid, extra, true, book with { OrderPinned = _ => true }).Action);
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(extra.Guid, extra, false, book with { OrderKept = _ => "keep" }).Action);
    }

    [Fact]
    public void No_sigil_sale_before_a_confirmed_equipment_review_even_with_more_than_two_spares()
    {
        var rig = new WorldActionRig();
        foreach (var id in new[] { Higher, Lower, Ring })
            Stage(rig, id, 42635, Blue, Read(id, 35, 2, proc: 5206));
        Stage(rig, Old, 42635, Blue, null);
        rig.Describe([new(Higher, 0), new(Lower, 0), new(Ring, 0)], []);
        rig.PrivateInt(25, 110);
        rig.PrivateInt(322, 1);
        Assert.Empty(GrowingEquipment.SigilSurplus(rig.H.State));
        rig.Describe([new(Higher, 0), new(Lower, 0), new(Ring, 0)], [new EquippedDesc(Old, Blue, 0)]);
        Assert.Empty(GrowingEquipment.SigilSurplus(rig.H.State));
    }

    [Fact]
    public void A_sigil_past_the_review_limit_cannot_reenter_on_quest_protection_or_coin_value()
    {
        var piece = new MageLootItem(Higher, "Coalesced Aetheria", 0x800, 10000, 50, KeepAside: "mage quest or growing equipment",
            Wcid: 42635) { SigilReviewFull = true };
        var plan = new MageLootRules().Plan("Corpse", "mage", [piece], 0, 50000, 50);
        Assert.Equal(MageLootVerdict.SigilReviewFull, plan.VerdictOf(Higher));
        Assert.Empty(plan.Kept);
    }

    [Fact]
    public void Ranked_cooking_and_horizons_blades_do_not_lock_out_a_fresh_combat_cloak()
    {
        const uint cooking = 0x80005BDC;
        var rig = new WorldActionRig();
        var state = rig.H.State;
        state.Policy = Policies.ModelClimber();
        Stage(rig, cooking, 44850, Back, Read(cooking, 55, 2, 1344006223, 1784) with { SpellBook = [1784] });
        Stage(rig, Lower, 44850, Back, Read(Lower, 68, 1, proc: 5754));
        Stage(rig, Higher, 44850, Back, Read(Higher, 81, 1, reduction: true));
        Stage(rig, Ring, 44850, Back, Read(Ring, 71, 3, proc: 1783));
        rig.Describe([new(Lower, 0), new(Higher, 0), new(Ring, 0)], [new EquippedDesc(cooking, Back, 0)]);
        rig.PrivateInt(25, 110);
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Lower)));
        Assert.True(GrowingEquipment.KeepsCloak(state, Object(state, Higher)));
        Assert.False(GrowingEquipment.KeepsCloak(state, Object(state, Ring)));
        Assert.Equal(Higher, GrowingEquipment.Best(state, Back)?.Item.Guid);
        var book = SaleContext.For(state, GroundCatalog.Get("tusker-armory"), "Qwinnie",
            new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>());
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(Higher, Object(state, Higher), false, book).Action);
        Assert.Contains("decision=keep for outfit review", GrowingEquipment.CloakReview(state, Object(state, Lower)), StringComparison.Ordinal);
        var protectedBonus = Piece(cooking, Back, Read(cooking, 55, 2, Billion, 1784) with { SpellBook = [1784, 1234] });
        Assert.False(GrowingEquipment.Beats(Piece(Higher, Back, Read(Higher, 81, 1, reduction: true)), protectedBonus));
    }

    [Fact]
    public void An_unread_incumbent_is_never_removed_for_a_known_candidate()
    {
        var rig = new WorldActionRig();
        Stage(rig, Unread, 44850, Back, null);
        Stage(rig, Higher, 44850, Back, Read(Higher, 81, 2, reduction: true));
        rig.Describe([new ContentDesc(Higher, 0)], [new EquippedDesc(Unread, Back, 0)]);
        rig.PrivateInt(25, 94);

        Assert.Null(GrowingEquipment.Best(rig.H.State, Back));
        Assert.True(GrowingEquipment.KeepsCloak(rig.H.State, Object(rig.H.State, Higher)));
    }

    [Fact]
    public void A_failed_sigil_wield_restores_the_old_piece_and_does_not_repeat_the_swap()
    {
        var rig = new WorldActionRig();
        Stage(rig, Old, 42635, Blue, Read(Old, 37, 2, proc: 5205));
        Stage(rig, Higher, 42635, Blue, Read(Higher, 35, 2, proc: 5206));
        rig.Describe([new ContentDesc(Higher, 0)], [new EquippedDesc(Old, Blue, 0)]);
        rig.PrivateInt(25, 94);
        rig.PrivateInt(322, 1);
        var lines = new List<string>();
        var session = new J3aView(rig);

        using var swap = GrowingEquipment.WearBestBlue(session, lines.Add).GetEnumerator();
        Assert.True(swap.MoveNext());
        rig.Tick();
        Assert.Equal(Old, Assert.Single(rig.H.Net.Of(FakeSendKind.PutItemInContainer)).Guid);
        rig.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Old, WorldActionRig.Player, 0, 0));
        rig.Tick();

        Assert.True(swap.MoveNext());
        rig.Tick();
        Assert.Equal(Higher, Assert.Single(rig.H.Net.Of(FakeSendKind.GetAndWieldItem)).Guid);
        rig.Server((p, s) => AceM3Writers.InventoryServerSaysFailed(p, s, Higher, 0));
        rig.Tick();

        Assert.True(swap.MoveNext());
        Assert.Null(swap.Current); // bounded wait for a possible late equip event
        rig.Tick(1.1);
        Assert.True(swap.MoveNext());
        rig.Tick();
        Assert.Equal([Higher, Old], rig.H.Net.Of(FakeSendKind.GetAndWieldItem).Select(s => s.Guid));
        rig.Server((p, s) => AceM3Writers.WieldObject(p, s, Old, (int)Blue));
        rig.Tick();

        Assert.False(swap.MoveNext());
        Assert.Equal(Blue, rig.H.State.Self.Inventory.Find(Old).Location);
        Assert.Contains(lines, l => l.StartsWith("growing gear recovery:", StringComparison.Ordinal));
        Assert.Empty(GrowingEquipment.WearBestBlue(session, lines.Add));
    }

    [Fact]
    public void The_gear_sheet_reports_appraised_xp_and_marks_a_coalesced_sigil_unwearable()
    {
        var rig = new WorldActionRig();
        Stage(rig, Old, 44850, Back, Read(Old, 55, 2, 155_590_747, proc: 1784));
        Stage(rig, Unread, 42635, 0, Read(Unread, 0, 2));
        rig.Describe([new ContentDesc(Unread, 0)], [new EquippedDesc(Old, Back, 0)]);
        rig.PrivateInt(25, 94);

        using var json = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.ArmourSection, new J3aView(rig), null));
        var cloak = Assert.Single(json.RootElement.GetProperty("worn").EnumerateArray()).GetProperty("growth");
        Assert.Equal("Weave of Cooking", cloak.GetProperty("set").GetString());
        Assert.Equal((0, 2, 155_590_747L, Billion),
            (cloak.GetProperty("rank").GetInt32(), cloak.GetProperty("cap").GetInt32(),
                cloak.GetProperty("xp").GetInt64(), cloak.GetProperty("next_xp").GetInt64()));
        var sigil = Assert.Single(json.RootElement.GetProperty("carried").EnumerateArray());
        Assert.True(sigil.GetProperty("growth").GetProperty("coalesced").GetBoolean());
        Assert.False(sigil.GetProperty("wearable").GetProperty("ok").GetBoolean());
    }

    private static WorldObject Object(GameState state, uint guid) =>
        state.Objects.TryGet(guid, out var item) ? item : throw new InvalidOperationException("Missing gear");

    private static void Stage(WorldActionRig rig, uint guid, uint wcid, uint slot, IdentifyResponseMsg? read)
    {
        var sigil = GrowingEquipment.SigilSlotFor(wcid) != 0;
        var instance = LootRulesTests.Item(sigil ? 0x800u : 4u, 1000, guid: guid, wcid: wcid,
            name: sigil ? (slot == 0 ? "Coalesced Aetheria" : "Aetheria") : "Thing");
        var weenie = instance.Weenie with
        {
            Header = instance.Weenie.Header | WeenieHeaderFlags.ValidLocations | WeenieHeaderFlags.Container,
            ContainerId = WorldActionRig.Player,
            ValidLocations = slot,
        };
        rig.H.R.Reducer.OnCreateObject(rig.H.R.Context, instance.Created with { Weenie = weenie }, isUpdate: false);
        if (read is not null)
        {
            rig.H.State.Appraisals.Add(read, 0);
        }
    }

    private static GrowingEquipment.Piece Piece(uint guid, uint slot, IdentifyResponseMsg read) =>
        GrowingEquipment.Read(new GearCandidate(guid, "gear", 4, slot, 0, 0, new Appraisal(read, 1, 0)))
        ?? throw new InvalidOperationException("Failed to appraise gear");

    internal static IdentifyResponseMsg Read(uint guid, int set, int cap, long xp = 0, uint proc = 0, bool reduction = false)
    {
        return new IdentifyResponseMsg(guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.Int64StatsTable | IdentifyResponseFlags.DidStatsTable,
            true,
            new Dictionary<uint, int> { [265] = set, [319] = cap, [320] = 2, [352] = reduction ? 2 : 1 }.ToImmutableDictionary(),
            new Dictionary<uint, long> { [4] = xp, [5] = Billion }.ToImmutableDictionary(),
            ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty,
            proc == 0 ? ImmutableDictionary<uint, uint>.Empty : ImmutableDictionary<uint, uint>.Empty.Add(55, proc),
            [], null, null, null, null, null, null, null, null);
    }
}
