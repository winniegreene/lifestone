using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M5 7 D139 rows (d), (k), (l), (m): the home visit's gear phase on round 13's packs (2026-10-30 03:06 UTC): the held Wand, a better Fire Sceptre unwielded in the main pack and a kit pack full of empty mana stones. The stones beyond the
/// keep go to the sale first, so the kit pack has room; the pick runs before the sort, so the sceptre is wielded instead of sent to the review pack; the Wand goes to a pack with a free slot; and when ACE refuses the move of the held caster
/// (its fallback leaves the hands empty) the pick is wielded at once.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const uint HeldSlot = 0x01000000;

    /// <summary>The round-13 packs at the home: the components pack, the kit pack full of empty Greater Mana Stones, the review Sack, the Wand held and the Fire Sceptre in the main pack.</summary>
    private sealed class GearHome
    {
        private uint _seq = 700;
        private int _seen;

        public GearHome(int emptyStones = 24, bool refuseHeldMove = false, bool refuseSceptre = false)
        {
            Home = new Home(Den, 1000);
            RefuseHeldMove = refuseHeldMove;
            RefuseSceptre = refuseSceptre;
            var r = Home.Vendor.R;
            r.PrivateInt(25, 81); // level 81: the den's plan at 81 is Fire (element 0x10)
            Components = Pack("Pack");
            Kit = Pack("Pack");
            Sack = Pack("Sack");
            Comp = Item("Pyreal Scarab", 690, 0x1000, Components);
            for (var i = 0; i < emptyStones; i++)
            {
                Stones.Add(Item("Greater Mana Stone", 2436, 0x80000, Kit, 1000));
            }

            Wand = Item("Wand", 2472, 0x8000, VendorRig.Player);
            r.Server((p, s) => AceM3Writers.WieldObject(p, s, Wand, (int)HeldSlot));
            Sceptre = Item("Fire Sceptre", 29262, 0x8000, VendorRig.Player, 2312);
        }

        public Home Home { get; }

        public bool RefuseHeldMove { get; }

        /// <summary>M6 14 (m6-caster-spend): ACE refuses the sceptre's wield as under a wield requirement: 0x00A0 with SkillTooLow 0x0468 (Player_Inventory.cs:1655-1661 @95ef426d), the sceptre left in its pack.</summary>
        public bool RefuseSceptre { get; }

        public uint Components { get; }

        public uint Kit { get; }

        public uint Sack { get; }

        public uint Comp { get; }

        public uint Wand { get; }

        public uint Sceptre { get; }

        public List<uint> Stones { get; } = [];

        public PlayerInventory Inventory => Home.Vendor.State.Self.Inventory;

        private uint Pack(string name)
        {
            var guid = Home.Vendor.NextGuid();
            Home.Vendor.Arrive(guid, name, 136, 0x200, 65);
            Home.Vendor.R.Raw(AceM3Writers.PutObjInContainer(VendorRig.Player, ++_seq, guid, VendorRig.Player, 0, 1));
            return guid;
        }

        private uint Item(string name, uint wcid, uint itemType, uint container, uint value = 10)
        {
            var guid = Home.Vendor.NextGuid();
            Home.Vendor.Arrive(guid, name, wcid, itemType, value);
            Home.Vendor.Put(guid, container);
            return guid;
        }

        /// <summary>ACE's side of the gear phase: each Identify answered (an empty stone with its efficiency, the sceptre's fire bonus, the rest plain), each move and wield as ACE answers it.</summary>
        public void Pump()
        {
            Home.Shops.Pump();
            var r = Home.Vendor.R;
            var sends = r.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                var s = sends[_seen];
                switch (s.Kind)
                {
                    case FakeSendKind.Identify:
                        Appraise(s.Guid);
                        break;
                    case FakeSendKind.GetAndWieldItem:
                        if (RefuseSceptre && s.Guid == Sceptre)
                        {
                            r.Raw(AceM3Writers.InventoryServerSaysFailed(VendorRig.Player, ++_seq, s.Guid, SelfEquipJudge.SkillTooLow));
                            break;
                        }

                        r.Raw(AceM3Writers.PublicUpdateInstanceId(++_wield, s.Guid, 3, 0));
                        r.Raw(AceM3Writers.PublicUpdatePropertyInt(_wield, s.Guid, 10, 0));
                        r.Server((p, q) => AceM3Writers.WieldObject(p, q, s.Guid, (int)s.Amount));
                        break;
                    case FakeSendKind.PutItemInContainer:
                        var target = uint.Parse(s.Target!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        var held = Inventory.Find(s.Guid).Kind == InventoryPlaceKind.Equipped;
                        if (held)
                        {
                            r.Raw(AceM3Writers.PublicUpdateInstanceId(++_wield, s.Guid, 3, 0)); // TryDequipObjectWithNetworking (Player_Inventory.cs 396-405)
                            r.Raw(AceM3Writers.PublicUpdatePropertyInt(_wield, s.Guid, 10, 0));
                        }

                        if ((held && RefuseHeldMove) || (target != VendorRig.Player && Inventory.ItemsIn(target).Count >= 24))
                        {
                            Refusals++;
                            Home.Vendor.Transient("Unable to put the item into container"); // 1320-1323, then the silent fallback (1335)
                            Home.Vendor.ItemRefusal(s.Guid);
                            break;
                        }

                        Home.Vendor.Put(s.Guid, target);
                        break;
                }
            }
        }

        public int Refusals { get; private set; }

        private byte _wield = 40;

        private void Appraise(uint guid)
        {
            var ints = new Dictionary<uint, int>();
            var floats = new Dictionary<uint, double>();
            if (Stones.Contains(guid))
            {
                floats[87] = 2.0; // ItemEfficiency; no ItemCurMana: an empty stone
            }
            else if (guid == Sceptre)
            {
                ints[45] = 0x10;
                floats[AppraisalIds.ElementalDamageMod] = 1.03;
                floats[144] = 0.102;
            }
            else if (guid == Wand)
            {
                floats[144] = 0.085;
            }

            var r = Home.Vendor.R;
            r.H.R.Reducer.OnIdentifyResponse(r.H.R.Context, new GameEventHeader(VendorRig.Player, ++_seq, 0x00C9), new IdentifyResponseMsg(
                guid, IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable, true, ints.ToImmutableDictionary(), ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty, floats.ToImmutableDictionary(),
                ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null));
        }

        public ScenarioStatus Run(ResupplyRun run) => Home.Stations.Run(run, 600, pump: Pump);
    }

    [Fact]
    public void M6_sprint_the_oil_she_carries_makes_her_Training_Wand_an_Academy_Wand_before_the_caster_pick()
    {
        // The Oil of Rendering (12711) on the Training Wand (12748) makes the Academy Wand (12759): ace_world recipe 2470 (cook_book source 12711, target 12748; no skill, no difficulty; source and target destroyed). ACE's answer:
        // the oil and the wand leave the pack (0x0024 each), the Academy Wand arrives, and the UseDone ends the use.
        var g = new GearHome(emptyStones: 0);
        var oil = g.Home.Own("Oil of Rendering", ResupplyRun.OilOfRenderingWcid, 0x80, 0);
        var training = g.Home.Own("Training Wand", ResupplyRun.TrainingWandWcid, 0x8000, 25);
        var used = new List<(uint Item, uint Target)>();
        g.Home.Shops.OnUseWithTarget = (item, target) =>
        {
            used.Add((item, target));
            g.Home.Vendor.Remove(item);
            g.Home.Vendor.Remove(target);
            g.Home.Own("Academy Wand", ResupplyRun.AcademyWandWcid, 0x8000, 200);
            g.Home.Vendor.UseDone();
        };
        var run = g.Home.Start(new ResupplyOptions(true, () => [], Gear: true));

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(run));
        Assert.Equal([(oil, training)], used); // once, the oil on the wand
        Assert.False(g.Inventory.Contains(training));
        Assert.Contains(g.Inventory.Pack, e => g.Home.Vendor.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == ResupplyRun.AcademyWandWcid);
        var order = g.Home.Lines.ToList();
        var after = order.FindIndex(l => l.Contains("gear: academy oil: check after: the Academy Wand", StringComparison.Ordinal));
        Assert.InRange(after, 0, order.FindIndex(l => l.Contains("gear: caster pick:", StringComparison.Ordinal)) - 1); // before the pick, which judges the new wand with the rest
    }

    [Fact]
    public void M5_7_D139_d_k_m_the_empty_stones_beyond_the_keep_are_sold_the_kit_pack_gets_room_and_the_sceptre_is_wielded_before_the_sort()
    {
        var g = new GearHome();
        var run = g.Home.Start(new ResupplyOptions(true, () => [], Gear: true));

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(run));
        Assert.Equal(g.Sceptre, g.Inventory.EquippedAt(HeldSlot)); // (m): wielded, never sent to the review pack first
        Assert.DoesNotContain(g.Home.Lines, l => l.Contains("packs: move 'Fire Sceptre'", StringComparison.Ordinal));
        Assert.Equal(g.Kit, g.Inventory.Find(g.Wand).Container); // (k): the kit pack had room once the stones left
        Assert.Equal(0, g.Refusals);
        Assert.Equal(4, g.Stones.Count(s => g.Inventory.Contains(s))); // (d): the keep of 4 kept, 20 sold at Archmage Cindrue
        Assert.True(g.Home.Logged("gear stones (the visit's start): keep 0 charged and 4 empty of 24 (the keep is 4 stones, the charged first); 20 empty to sell"));
        Assert.True(g.Home.Logged("stones_kept=4 stones_shed=20 stones_sold=20"));
        Assert.True(g.Home.Logged("gear: the held caster 0x" + g.Wand.ToString("X8", CultureInfo.InvariantCulture) + " to the kit pack 0x" + g.Kit.ToString("X8", CultureInfo.InvariantCulture)));
        Assert.True(g.Home.Logged("packs free: main="));
        var order = g.Home.Lines.ToList();
        var pick = order.FindIndex(l => l.Contains("gear: caster pick:", StringComparison.Ordinal));
        Assert.InRange(pick, 0, order.FindIndex(l => l.Contains("packs: layout (the visit's start)", StringComparison.Ordinal)) - 1);
    }

    [Fact]
    public void M5_7_D139_l_a_refused_move_of_the_held_caster_leaves_the_hands_empty_and_the_pick_is_wielded_at_once()
    {
        // ACE (Player_Inventory.cs 1268-1340): unwield, the pack refuses, the silent fallback puts the Wand in the main pack. Round 13 logged "no swap" and went on with empty hands.
        var g = new GearHome(emptyStones: 0, refuseHeldMove: true);
        var run = g.Home.Start(new ResupplyOptions(true, () => [], Gear: true));

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(run));

        Assert.Equal(1, g.Refusals);
        Assert.Equal(g.Sceptre, g.Inventory.EquippedAt(HeldSlot));
        Assert.Equal(InventoryPlaceKind.InSidePack, g.Inventory.Find(g.Wand).Kind); // ACE's fallback put it in the main pack (rotation gear: not offered to the sale there); the sort after the buys took it to the kit pack
        Assert.True(g.Home.Logged("inventory: the server refused the move of a wielded item after it had unwielded it"));
        Assert.True(g.Home.Logged("the hands hold nothing now (the server's updates)"));
        Assert.True(g.Home.Logged("gear: the hands hold no caster after the refused move (ACE's fallback put 0x" + g.Wand.ToString("X8", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void M6_14_a_caster_swap_in_the_magic_mode_sets_peace_itself_and_the_sceptre_is_wielded_on_the_same_visit()
    {
        // Live 2026-11-14: the Fire Sceptre's swap waited two visits ("gear: no swap: the combat mode is 8, not peace") because she stood in the magic mode at home. Check, act, check: the station asks peace, reads the
        // server's answer, then swaps.
        var g = new GearHome(emptyStones: 0);
        g.Home.Vendor.AnswersCombatMode = true;
        g.Home.Vendor.R.CombatModeIs(CombatModes.Magic);
        Assert.Equal(ScenarioStatus.Succeeded, g.Run(g.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));

        Assert.Equal(g.Sceptre, g.Inventory.EquippedAt(HeldSlot));
        Assert.Contains(g.Home.Lines, l => l.Contains("setting peace for the swap of 'Fire Sceptre'", StringComparison.Ordinal));
        Assert.Contains(g.Home.Lines, l => l.Contains("gear: peace for the swap: ", StringComparison.Ordinal));
        Assert.DoesNotContain(g.Home.Lines, l => l.Contains("waits for the next visit", StringComparison.Ordinal));
        Assert.True(g.Home.Vendor.R.H.Net.Of(FakeSendKind.ChangeCombatMode).Count >= 1);
    }

    [Fact]
    public void M6_14_caster_spend_a_refused_wield_is_a_named_failure_the_old_caster_goes_back_on_and_the_sceptre_is_held_back_for_the_run()
    {
        // The check after the swap: ACE refuses the sceptre (0x00A0, SkillTooLow 0x0468: a wield requirement the client read wrong), so the server's answer is a refusal and the hands do not hold it.
        var g = new GearHome(emptyStones: 0, refuseSceptre: true);
        var heldBack = Lifestone.Client.Session.Quartermaster.Wardrobe.For(g.Home.Vendor.State).HeldBack; // M6 16 E5e2: the session's one memory, where the journey carried its own
        var sceptre = g.Sceptre.ToString("X8", CultureInfo.InvariantCulture);
        Assert.Equal(ScenarioStatus.Succeeded, g.Run(g.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));

        Assert.Equal(g.Wand, g.Inventory.EquippedAt(HeldSlot)); // the Wand back in the hands
        var failed = Assert.Single(g.Home.Lines, l => l.Contains("gear: FAILED", StringComparison.Ordinal));
        Assert.Contains($"gear: FAILED {ResupplyRun.CasterWieldFailed}: the wield of 'Fire Sceptre' 0x{sceptre} did not land: the server's answer ", failed, StringComparison.Ordinal);
        Assert.Contains("the server's answer ServerError (code 0x468)", failed, StringComparison.Ordinal); // ACE's 0x00A0 with SkillTooLow
        Assert.True(heldBack.IsHeldBack(g.Sceptre, out var why));
        Assert.StartsWith(ResupplyRun.CasterWieldFailed + ": ", why, StringComparison.Ordinal);
        Assert.Equal(2, g.Home.Vendor.R.H.Net.Of(FakeSendKind.GetAndWieldItem).Count); // the sceptre, then the Wand back

        // The next visit of the run: the pick passes it over by name and sends nothing for it.
        Assert.Equal(ScenarioStatus.Succeeded, g.Run(g.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));
        Assert.Equal(g.Wand, g.Inventory.EquippedAt(HeldSlot));
        Assert.Equal(2, g.Home.Vendor.R.H.Net.Of(FakeSendKind.GetAndWieldItem).Count);
        Assert.True(g.Home.Logged($"1 held back for the run ('Fire Sceptre' 0x{sceptre}: {ResupplyRun.CasterWieldFailed}: "));
    }

    // ---------------------------------------------------------------------------------------------- pins and keeps (docs/instructions.md section 4, "Pins and keeps")

    /// <summary>
    /// Runs <paramref name="body"/> on an empty process pack memory (<see cref="PackMemory.Shared"/>) and puts back what it held after: the rigs reuse guids, so a guid another test's trip marked (a shed stone, a rotation piece) would
    /// change this test's sale, and this test's marks would change the next one's.
    /// </summary>
    private static void WithPackMemory(Action body)
    {
        var m = PackMemory.Shared;
        HashSet<uint>[] sets = [m.Rotation, m.Interesting, m.Shed, m.WearReview];
        var saved = sets.Select(s => s.ToList()).ToArray();
        foreach (var s in sets)
        {
            s.Clear();
        }

        try
        {
            body();
        }
        finally
        {
            for (var i = 0; i < sets.Length; i++)
            {
                sets[i].Clear();
                sets[i].UnionWith(saved[i]);
            }
        }
    }

    [Fact]
    public void A_pinned_held_caster_stays_in_the_hands_through_the_trips_caster_pick_with_a_better_caster_held() => WithPackMemory(() =>
    {
        var g = new GearHome(emptyStones: 0);
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(g.Home.Vendor.State).StatePins(new HashSet<uint> { g.Wand }, 1);

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(g.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));

        Assert.Equal(g.Wand, g.Inventory.EquippedAt(HeldSlot)); // without the pin the sceptre is wielded (M5_7_D139_d_k_m)
        Assert.Empty(g.Home.Vendor.R.H.Net.Of(FakeSendKind.GetAndWieldItem));
        Assert.True(g.Home.Logged($"gear: caster pick: the held caster 'Wand' 0x{g.Wand:X8} is pinned (policy): never swapped"));
    });

    [Fact]
    public void The_oil_is_never_used_on_a_pinned_Training_Wand_which_its_craft_would_destroy() => WithPackMemory(() =>
    {
        var g = new GearHome(emptyStones: 0);
        g.Home.Own("Oil of Rendering", ResupplyRun.OilOfRenderingWcid, 0x80, 0);
        var training = g.Home.Own("Training Wand", ResupplyRun.TrainingWandWcid, 0x8000, 25);
        var used = 0;
        g.Home.Shops.OnUseWithTarget = (_, _) => used++;
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(g.Home.Vendor.State).StatePins(new HashSet<uint> { training }, 1);

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(g.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));

        Assert.Equal(0, used); // never crafted
        Assert.True(g.Home.Logged($"gear: academy oil: no use: the Training Wand 0x{training:X8} is pinned (policy), and the oil's craft would destroy it"));
        Assert.DoesNotContain(training, g.Home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item)); // a pinned piece not worn is held from the sale as a kept weenie is
        Assert.True(g.Inventory.Contains(training));
        Assert.True(g.Home.Logged($"sale: 'Training Wand' 0x{training:X8} is kept by an order (pin 0x{training:X8}): not offered"));
    });

    [Fact]
    public void An_empty_mana_stone_an_order_keeps_is_not_shed() => WithPackMemory(() =>
    {
        var g = new GearHome(emptyStones: 6);
        Lifestone.Client.Session.Quartermaster.OrderKeeps.For(g.Home.Vendor.State).State(new Dictionary<uint, string> { [2436] = "keep 2436 (6) by o1" }, 1);

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(g.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));

        Assert.Equal(6, g.Stones.Count(s => g.Inventory.Contains(s))); // without the keep, the two beyond the keep of 4 are sold
        Assert.True(g.Home.Logged("is kept by an order (keep 2436 (6) by o1): not shed"));
    });

    [Fact]
    public void The_mana_swap_of_a_pinned_caster_out_of_mana_is_held_and_the_trip_goes_on() => WithPackMemory(() =>
    {
        static (FloorHome Home, uint Spare) OutOfMana()
        {
            var f = new FloorHome();
            var spare = f.OwnSpareWand();
            f.Ints[f.Training] = new() { [107] = 0, [108] = 500 }; // out of mana
            f.Ints[spare] = new() { [107] = 400, [108] = 500 }; // the charged spare (CasterManaRule: SwapToSpare)
            return (f, spare);
        }

        var (free, freeSpare) = OutOfMana();
        Assert.Equal(ScenarioStatus.Succeeded, free.Run(free.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));
        Assert.Equal(freeSpare, free.Inventory.EquippedAt(HeldSlot)); // the control: no pin, the spare is wielded

        var (f, spare) = OutOfMana();
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(f.Home.Vendor.State).StatePins(new HashSet<uint> { f.Training }, 1);
        Assert.Equal(ScenarioStatus.Succeeded, f.Run(f.Home.Start(new ResupplyOptions(true, () => [], Gear: true))));
        Assert.Equal(f.Training, f.Inventory.EquippedAt(HeldSlot));
        Assert.NotEqual(InventoryPlaceKind.Equipped, f.Inventory.Find(spare).Kind);
        Assert.Single(f.Home.Vendor.H.Log.Entries, e => e.Severity == Lifestone.Client.Diagnostics.LogSeverity.Warning && e.Message.Contains($"gear: the mana swap of the pinned caster 'Training Wand' 0x{f.Training:X8} is held: the pin stands", StringComparison.Ordinal));
    });
}
