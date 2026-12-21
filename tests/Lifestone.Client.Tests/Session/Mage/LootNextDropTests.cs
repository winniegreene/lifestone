using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-loot-next-drop</c>; session.md section 145): no find is taken that the swap's own order would drop next. Run 11 (<c>cache/m6/sprint/run11/step3-levelup.log</c>, 2026-11-21 UTC) dropped 201 items within 300 s of their own
/// pick-up (795 s of pick-up and drop actions); 74 of them (260 s) were the first sell loot dropped after their take. The rule reads the room the corpse shows (a find that met the load line or found no slot, the room or the slots left after
/// the plan) and the swap's drop order (<see cref="MageLootRules.Plan"/>'s <c>DropOrder</c>, the same one the swap drops by).
/// The numbers are run 11's lines; the sell loot she carried beside the named pieces is a stand-in (the log names only the pieces a swap dropped).
/// </summary>
public sealed class LootNextDropTests
{
    private const uint Armor = 0x2, Gem = 0x800, Misc = 0x80, Money = 0x40, Food = 0x20, Clothing = 0x4;

    private static MageLootRules Rules(bool check = true) => new(new MageLootThresholds { NextDropCheck = check });

    // the pieces she carried at 18:22:14 that the next corpse's swaps named (Tankard, Bowl), and a stand-in above them
    private static readonly CarriedLoot Tankard = new(0x800077FA, "Tankard", 3026, 50), Bowl = new(0x8000780A, "Bowl", 3027, 40), Girth = new(0x8000354C, "Chainmail Girth", 13_272, 362);

    /// <summary>
    /// 18:22:03.428: the plan for 0x8000099E at burden 31,536 of 24,000, 3 free slots, the hour's line 141% (33,840) kept all three finds; 4 s later the next corpse's swaps dropped the Frost Cestus (the lowest value, the slots bound) and,
    /// at 18:22:20, the Yoroi Cuirass (the lowest value per burden) taken at 18:22:10.
    /// </summary>
    [Fact]
    public void A_heavy_find_that_fills_the_room_it_alone_could_not_fit_again_and_ranks_last_is_left_as_the_swaps_next_drop()
    {
        var essence = new MageLootItem(0x80007601, "Fire Moar Essence (50)", Misc, 4000, 50); // v/b 80
        var cestus = new MageLootItem(0x800075C3, "Frost Cestus", Armor, 1989, 109); // v/b 18.25
        var yoroi = new MageLootItem(0x800075A1, "Yoroi Cuirass", Armor, 10_473, 1515); // v/b 6.91
        MageLootPlan Plan(bool check) => Rules(check).Plan("Corpse of Tusker Guard", "Qwinnie", [essence, cestus, yoroi], burden: 31_536, 24_000, freeSlots: 3, sellLoot: [Tankard, Bowl, Girth], loadLinePercent: 141);

        var before = Plan(check: false); // master's rule: all three, the room left 630 under the cuirass's own 1,515
        Assert.Equal([essence.Guid, cestus.Guid, yoroi.Guid], before.Kept);

        var plan = Plan(check: true);
        Assert.Equal([essence.Guid, cestus.Guid], plan.Kept);
        Assert.Equal(MageLootVerdict.NextDrop, plan.VerdictOf(yoroi.Guid));
        Assert.Empty(plan.Drops);
        var why = plan.NextDropWhy(yoroi.Guid);
        Assert.Contains("the room left is under its own burden 1515", why, StringComparison.Ordinal);
        Assert.Contains("630 burden left under the line after the plan", why, StringComparison.Ordinal);
        Assert.Contains("its value per burden 6.91 would be the lowest of the 6 pieces of sell loot she would carry (the lowest other: 'Frost Cestus' 0x800075C3 at 18.25)", why, StringComparison.Ordinal); // the corpse's own finds count as carried
        Assert.Contains("loot: left Yoroi Cuirass value 10473 burden 1515 v/b 6.91 (floor 1, the swap's next drop: the room is short", plan.DecisionLines().ElementAt(2), StringComparison.Ordinal);
        Assert.Contains(" next_drop=1)", plan.Summary(), StringComparison.Ordinal);
    }

    /// <summary>
    /// 15:54:43 and 15:54:51: at burden 24,798 of 22,200 under the hour's line 112% (24,864), the swap dropped the Puffy Tunic (v/b 16.4) for a Goblet (20.38) and took it at 15:54:49; the next corpse's swap for the Studded Leather
    /// Pauldrons (33.74) dropped the Goblet at 15:54:52 and the Yoroi Girth. Replay both the unprofitable swap and a profitable one to isolate the next-drop check.
    /// </summary>
    [Fact]
    public void The_next_drop_check_saves_actions_whether_or_not_the_second_corpse_pays_for_the_swap()
    {
        var tunic = new CarriedLoot(0x8000606F, "Puffy Tunic", 935, 57);
        var girth = new CarriedLoot(0x80005B93, "Yoroi Girth", 14_441, 453);
        var scroll = new CarriedLoot(0x800053C4, "Scroll of Fire Vulnerability Other VI", 1000, 30, "scrolls"); // v/b 33.33: she carried it then (dropped for the Leather Cap at 15:55:09)
        var turban = new MageLootItem(0x80005D48, "Turban", Clothing, 14_872, 23);
        var goblet = new MageLootItem(0x800057FD, "Goblet", Misc, 1019, 50);
        var brew = new MageLootItem(0x80005C1E, "Stamina Brew", Food, 300, 100);
        var pauldrons = new MageLootItem(0x8000570C, "Studded Leather Pauldrons", Armor, 9919, 294);
        var leggings = new MageLootItem(0x80005FBF, "Leather Leggings", Armor, 13_678, 796);
        var coins = new MageLootItem(0x80006001, "Pyreal", Money, 52, 0);

        (int Takes, int Drops, List<uint> Pack) Run(bool check, MageLootItem replacement)
        {
            var rules = Rules(check);
            var pack = new List<CarriedLoot> { tunic, girth, scroll };
            var burden = 24_798L;
            var takes = 0;
            var drops = 0;
            foreach (var corpse in new[] { new[] { turban, goblet, brew }, new[] { coins, leggings, replacement } })
            {
                var plan = rules.Plan("Corpse of Tusker Guard", "Qwinnie", corpse, (int)burden, 22_200, freeSlots: 46, sellLoot: pack, loadLinePercent: 112);
                foreach (var d in plan.Drops)
                {
                    pack.Remove(d.Loot);
                    burden -= d.Loot.Burden;
                    drops++;
                }

                foreach (var g in plan.Kept)
                {
                    var item = corpse.Single(i => i.Guid == g);
                    takes++;
                    burden += item.Burden;
                    if (!item.IsMoney)
                    {
                        pack.Add(new CarriedLoot(item.Guid, item.Name, item.Value ?? 0, item.Burden));
                    }
                }
            }

            return (takes, drops, pack.Select(p => p.Guid).Order().ToList());
        }

        var uncheckedReplay = Run(check: false, pauldrons);
        Assert.Equal((3, 1), (uncheckedReplay.Takes, uncheckedReplay.Drops));
        var replay = Run(check: true, pauldrons);
        Assert.Equal((2, 0), (replay.Takes, replay.Drops)); // only the turban and coins
        Assert.Equal(new[] { tunic.Guid, girth.Guid, scroll.Guid, turban.Guid }.Order(), replay.Pack);

        // The recorded 9,919 would lose money on the girth alone. Raise only the payout
        // so the second trade clears both drops, and check the original action savings.
        var profitable = pauldrons with { Value = 16_000 };
        var before = Run(check: false, profitable);
        var after = Run(check: true, profitable);
        Assert.Equal((4, 3), (before.Takes, before.Drops));
        Assert.Equal((3, 2), (after.Takes, after.Drops)); // no Goblet taken, no Goblet dropped
        Assert.Equal(before.Pack, after.Pack);
        Assert.Equal(new[] { scroll.Guid, turban.Guid, pauldrons.Guid }.Order(), after.Pack);

        var first = Rules().Plan("Corpse of Tusker Guard", "Qwinnie", [turban, goblet, brew], 24_798, 22_200, freeSlots: 46, sellLoot: [tunic, girth, scroll], loadLinePercent: 112);
        Assert.Equal(MageLootVerdict.NextDrop, first.VerdictOf(goblet.Guid));
        Assert.Empty(first.Drops); // the Tunic is not dropped for a find that would go next
        Assert.Contains("a find of this corpse met the load line", first.NextDropWhy(goblet.Guid), StringComparison.Ordinal); // the Stamina Brew met it
        Assert.Equal([turban.Guid], first.Kept);
    }

    [Fact]
    public void Where_the_slots_bind_the_lowest_value_is_the_next_drop_and_a_find_over_it_is_taken()
    {
        // 0 free slots and room under the line (the slots bind, the burden does not): the slot swap drops the lowest value; a find whose value would be the lowest after its own swap is the next one it drops
        var scroll = new CarriedLoot(0x81, "Scroll of Dual Wield Mastery Self VI", 1000, 30, "scrolls");
        var lockpick = new MageLootItem(0x71, "Superb Lockpick", Misc, 1200, 50); // over the scroll's 1,000: the slot swap takes it, and it would be the lowest value she carries
        var essence = new MageLootItem(0x72, "Frost Elemental Essence (50)", Misc, 4000, 50);
        var rules = Rules();
        var cheap = rules.Plan("Corpse of Tusker Slave", "Qwinnie", [lockpick], burden: 20_789, 19_200, freeSlots: 0, sellLoot: [scroll, Tankard, Bowl], loadLinePercent: 136);
        Assert.Equal(MageLootVerdict.NextDrop, cheap.VerdictOf(lockpick.Guid));
        Assert.Empty(cheap.Drops);
        Assert.Contains("the slots are short (a find of this corpse found no free slot) and, taken, its value 1200 would be the lowest of the 3 pieces", cheap.NextDropWhy(lockpick.Guid), StringComparison.Ordinal);

        var good = rules.Plan("Corpse of Tusker Slave", "Qwinnie", [essence], burden: 20_789, 19_200, freeSlots: 0, sellLoot: [scroll, Tankard, Bowl], loadLinePercent: 136);
        Assert.Equal([essence.Guid], good.Kept); // 4,000 over the Tankard's 3,026: not the next drop
        Assert.Equal([scroll.Guid], good.Drops.Select(d => d.Loot.Guid));
    }

    [Fact]
    public void With_room_to_spare_the_empty_pack_and_the_great_cantrip_the_rule_takes_what_it_took_before()
    {
        var rules = Rules();
        var cheap = new MageLootItem(0x91, "Bunch of Nanners", Food, 50, 30); // v/b 1.67, the lowest of anything
        var roomy = rules.Plan("Corpse of Tusker Slave", "Qwinnie", [cheap], burden: 10_000, 22_200, freeSlots: 40, sellLoot: [Tankard, Bowl], loadLinePercent: 112);
        Assert.Equal([cheap.Guid], roomy.Kept); // the room is not short: nothing the corpse shows, 14,864 left, 39 slots

        var first = rules.Plan("Corpse of Tusker Slave", "Qwinnie", [cheap, new MageLootItem(0x92, "Stamina Brew", Food, 300, 100)], burden: 24_800, 22_200, freeSlots: 40, sellLoot: [], loadLinePercent: 112);
        Assert.Equal([0x91u], first.Kept); // the pack's first sell loot of the cycle: nothing to rank it against (the brew met the line)

        var great = new MageLootItem(0x93, "Covenant Bracers", Armor, 500, 313, KeepAside: "Major Focus", Look: true, GreatCantrip: true);
        var cantrip = rules.Plan("Corpse of Tusker Slave", "Qwinnie", [great], burden: 24_864, 22_200, freeSlots: 0, sellLoot: [Tankard, Bowl, Girth], loadLinePercent: 112);
        Assert.Equal([great.Guid], cantrip.Kept); // great cantrips first: room is made from the sell loot, never left as a next drop
        Assert.NotEmpty(cantrip.Drops);
    }
}
