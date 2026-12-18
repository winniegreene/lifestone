using DatReaderWriter.Enums;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The school order's step on a real trip against a scripted ACE (<see cref="SchoolLearnPlan"/>, docs/commands.md <c>/learn school war</c>). The level-6 climber of the learn tests (War Magic 106 standing) on Holtburg's outskirts with the
/// order in hand (<see cref="JourneyFacts.LearnSchool"/>): she buys and reads every level of the two War lines the shop of the test holds that her home scriveners sell and ACE lets her read (I to IV of Frost Bolt and Acid Stream, 6,300
/// pyreals a line at SellPrice 50: the stock's Values 1, 5, 20 and 100), names V and VI, which ACE would not let a War Magic of 106 read (power 200 needs 150, 250 needs 200), and leaves them; a purse short of the whole price buys none of it. A War
/// Magic of 250 reads V and VI, sold only off home: the trip plans them by the Town Network (V at Dryreach, VI waiting for its own trip), the town trip's check before names the purse, and the home walk is as before.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private static readonly SchoolAsk WarOrder = new(MagicSchool.WarMagic, "war");

    /// <summary>The spells of I to IV of the two War lines the shop of the test holds, as the stock sells them.</summary>
    private static List<ScrivenerStockSpell> WarLevelsAtHome() =>
        [.. new[] { "Frost Bolt", "Acid Stream" }.SelectMany(line => ScrivenerStock.Default.LineSpells(line)).Where(s => s.Level <= 4)];

    /// <summary>ACE's answers to a scroll's use (Scroll.ActOnUse, Scroll.cs 45-127 @95ef426d): every stock scroll is learned.</summary>
    private static Action SchoolServer(Home home, List<uint> learned)
    {
        uint sequence = 60;
        var seen = 0;
        return () =>
        {
            home.Shops.Pump();
            var sends = home.Vendor.H.Net.Sends;
            for (; seen < sends.Count; seen++)
            {
                var send = sends[seen];
                if (send.Kind != FakeSendKind.Use || !home.Vendor.State.Objects.TryGet(send.Guid, out var item) || ScrivenerStock.Default.ByScroll(item.Weenie.WeenieClassId) is not { } spell)
                {
                    continue;
                }

                learned.Add(spell.SpellId);
                home.Vendor.R.Raw(AceM3Writers.MagicUpdateSpell(VendorRig.Player, ++sequence, (ushort)spell.SpellId));
                home.Vendor.H.ServerMessage($"You learn the {spell.Name} spell.\n");
                home.Vendor.Remove(send.Guid);
                home.Vendor.H.ServerMessage("The scroll is destroyed.");
                home.Vendor.UseDone();
            }
        };
    }

    [Fact]
    public void The_school_order_buys_and_reads_every_level_her_home_scriveners_sell_and_names_the_ones_sold_off_home()
    {
        var home = OutskirtsHome(warRanks: 56); // War Magic 106 standing: IV (power 150) needs 100
        var levels = WarLevelsAtHome();
        var learned = new List<uint>();
        var run = home.Start(new ResupplyOptions(Memory: home.Memory), TwoWarLines(), facts: f => f.LearnSchool = WarOrder);

        Assert.Equal(ScenarioStatus.Succeeded, home.Stations.Run(run, 2400, pump: SchoolServer(home, learned)));

        var lines = string.Join(" | ", home.Lines.Where(l => l.Contains("school_learn", StringComparison.Ordinal)));
        Assert.True(home.Logged("school_learn: check before: War Magic: 12 spell(s) sold"), lines);
        Assert.True(home.Logged("school_learn: buy Frost Bolt IV (72, power 150): 5000 pyreals at "), lines);
        Assert.True(home.Logged("school_learn: unreadable Frost Bolt V (73, power 200): ACE would refuse the read (WarMagic skill 106, power 200 needs 150): left"), lines); // named, left, never priced (a V sold off home is named off-home when she can read it: SchoolLearnPlanTests)
        Assert.True(home.Logged("school_learn: batch 8 spell(s) of War Magic on this trip (8 at home, 0 in no town), 12600 pyreals; 0 wait for the order's next trip"), lines);
        foreach (var spell in levels)
        {
            Assert.True(home.Vendor.State.Self.Spellbook.Knows(spell.SpellId), $"{spell.Name} is not in her book after the trip"); // the check after: the server's update
            Assert.Contains(spell.SpellId, learned);
        }

        Assert.True(home.Logged("school_learn: check after: Frost Bolt IV (72) is in the spellbook (the server's update): learned"), lines);
        Assert.False(home.Vendor.State.Self.Spellbook.Knows(ScrivenerStock.Default.LineSpells("Frost Bolt").Single(s => s.Level == 5).SpellId)); // V is sold only off home: not bought
        Assert.Equal(8, run.SchoolPlanned);
        Assert.Equal(levels.Count, levels.Count(s => run.Visits.Any(v => v.Buys.Any(b => b.Line.Wcid == s.ScrollWcid)))); // each one scroll on a visit
    }

    [Fact]
    public void The_school_order_plans_the_scrolls_sold_off_home_by_the_Town_Network_one_town_a_trip_after_the_home_walk()
    {
        var home = OutskirtsHome(warRanks: 200, coins: 300_000); // War Magic 250 standing: V (power 200) needs 150 and VI (250) needs 200
        var learned = new List<uint>();
        var run = home.Start(new ResupplyOptions(Memory: home.Memory), TwoWarLines(), facts: f => f.LearnSchool = WarOrder);

        var status = home.Stations.Run(run, 3000, pump: SchoolServer(home, learned));

        var lines = string.Join(" | ", home.Lines.Where(l => l.Contains("school_learn", StringComparison.Ordinal) || l.Contains("town trip", StringComparison.Ordinal) || l.Contains("learn_trip", StringComparison.Ordinal)));
        Assert.True(status == ScenarioStatus.Succeeded, lines);
        Assert.True(home.Logged("school_learn: check before: War Magic: 12 spell(s) sold"), lines);
        Assert.True(home.Logged("school_learn: Frost Bolt V (73): off-home: by the Town Network to Dryreach (travel=town-network), 10000 pyreals at Master Scrivener of War Magic"), lines);
        Assert.True(home.Logged("school_learn: Acid Stream V ("), lines);
        Assert.DoesNotContain(home.Lines, l => l.Contains("school_learn: Frost Bolt VI (", StringComparison.Ordinal) && l.Contains("by the Town Network", StringComparison.Ordinal)); // VI is Stonehold's: the next trip
        Assert.True(home.Logged("school_learn: batch 10 spell(s) of War Magic on this trip (8 at home, 2 in Dryreach), 32600 pyreals; 2 wait for the order's next trip"), lines);
        Assert.True(home.Logged("learn: town trip: check before: to Dryreach for "), lines); // the purse and the pack are asked before the trip leaves (the spell plan's own Flame Bolt V rides on the same trip)
        Assert.True(home.Logged("learn_trip: town=Dryreach vendors=20223 spells=84+73+62 hops=holtburg-to-network,network-to-dryreach travel=town-network"), lines);
        Assert.Equal(10, run.SchoolPlanned);
        foreach (var spell in WarLevelsAtHome())
        {
            Assert.True(home.Vendor.State.Self.Spellbook.Knows(spell.SpellId), $"{spell.Name} is not in her book after the home walk");
        }

        // The rig holds no portal, so the hop out fails by name (the walk itself is proved live): the check after names the two V scrolls as not learned, and they are not bought again this session.
        Assert.True(home.Logged("school_learn: check after: Frost Bolt V (73) is not learned (town-trip: the trip to Dryreach: the hop holtburg-to-network failed"), lines);
        Assert.False(home.Vendor.State.Self.Spellbook.Knows(ScrivenerStock.Default.LineSpells("Frost Bolt").Single(s => s.Level == 5).SpellId));
    }

    [Fact]
    public void A_purse_short_of_the_whole_price_buys_none_of_the_school_not_even_the_scrolls_it_could_pay()
    {
        var home = OutskirtsHome(warRanks: 56, coins: 3_000, notes: false); // 3,000 pays Frost Bolt I to III (1,300) but not the whole 12,600
        var levels = WarLevelsAtHome();
        var run = home.Start(new ResupplyOptions(Memory: home.Memory), TwoWarLines(), facts: f => f.LearnSchool = WarOrder);

        Assert.Equal(ScenarioStatus.Succeeded, home.Stations.Run(run, 900, pump: SchoolServer(home, [])));

        var lines = string.Join(" | ", home.Lines.Where(l => l.Contains("school_learn", StringComparison.Ordinal)));
        Assert.True(home.Logged("school_learn: check before: refused purse-short: the purse 3000 (coin and note faces) does not pay the order's 12600 for 8 scroll(s); nothing is bought for the order (all or nothing)"), lines);
        Assert.Equal(0, run.SchoolPlanned);
        Assert.DoesNotContain(run.Visits.SelectMany(v => v.Buys), b => levels.Any(s => s.ScrollWcid == b.Line.Wcid && s.Level >= 3)); // the plan's own Flame Bolt II is bought as before; none of the order's
        Assert.False(home.Vendor.State.Self.Spellbook.Knows(ScrivenerStock.Default.LineSpells("Frost Bolt").Single(s => s.Level == 3).SpellId));
    }

    [Fact]
    public void With_no_school_order_in_hand_the_trip_has_no_school_step()
    {
        var home = OutskirtsHome(warRanks: 56);
        var run = home.Start(new ResupplyOptions(Memory: home.Memory), TwoWarLines());

        Assert.Equal(ScenarioStatus.Succeeded, home.Stations.Run(run, 600, pump: SchoolServer(home, [])));

        Assert.DoesNotContain(home.Lines, l => l.StartsWith("school_learn", StringComparison.Ordinal));
        Assert.Equal(0, run.SchoolPlanned);
    }
}
