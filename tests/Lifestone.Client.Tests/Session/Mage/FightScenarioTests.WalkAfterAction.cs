using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (m6-walk-after-action, m6-sight-one-read; docs/session.md section 127). Runs 6, 9, 10 and 11: a walk begun inside ACE's action (a scroll read's chain, a pick-up's chain) met an early stuck rung, because the
/// keys pressed inside the action did not move her; and a tour leg the sight check dropped was walked again in the next frame when the pick read the same line blocked. Now no fight walk starts until ACE's end of her
/// action (the Use's answer, the stance's answer, the pick-up's chain), and one read of the line decides both the drop and the pick. Over the same scripted ACE as the other fight tests; the fake walk's legs begun
/// under an action stick, as live.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint ScrollGuid = 0x80007001;

    /// <summary>A level I bolt of the rig's last war line: its power is under 50, so ACE lets anyone read it (<c>Player.CanReadScroll</c>, Player_Skills.cs 458-471 @95ef426d).</summary>
    private static uint ScrollSpell => ArenaProfile.Lines.Last(l => l.Role == ProfileRole.WarBolt).Spells[0].Id;

    /// <summary>Every war bolt of the rig's table but <see cref="ScrollSpell"/>: the spellbook the read adds to.</summary>
    private static uint[] KnownButTheScroll() => [.. ArenaProfile.Lines.Where(l => l.Role == ProfileRole.WarBolt).SelectMany(l => l.Spells).Select(s => s.Id).Where(id => id != ScrollSpell)];

    /// <summary>A looted scroll of <paramref name="spell"/> in her pack (its F745 with the spell id, then its put into the pack).</summary>
    private static void HoldScroll(Rig r, uint guid, uint spell)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Scroll of " + r.Table[spell].Name, itemType: ResupplyRun.WritableType);
        r.R.H.R.Reducer.OnCreateObject(r.R.H.R.Context, basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player, SpellId = (ushort)spell } }, isUpdate: false);
        r.R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, WorldActionRig.Player, 0, 0));
    }

    [Fact]
    public void A_walk_asked_inside_a_reads_chain_waits_for_the_Uses_answer_then_walks_without_a_rung_m6_walk_after_action()
    {
        // The read's chain as run 6 had it (21:54:17.039 the use, 19.337 the learn, 20.054 the UseDone): the learn comes inside the chain and the UseDone after it.
        var r = new Rig(fight: LootRetryFight(kills: 1), known: KnownButTheScroll());
        r.Scrolls[ScrollGuid] = (ScrollSpell, 2.25, 3.0);
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 80); // out of range: the tour walks after the read
        var walk = new FakeWalk { TicksPerLeg = 100_000, StuckUnderAction = true };
        var scenario = ToTheFight(r, r.Scenario(walk));
        HoldScroll(r, ScrollGuid, ScrollSpell);
        for (var i = 0; i < 80 && walk.Legs == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(walk.Legs == 1, string.Join(" | ", r.Log.Lines.TakeLast(20)));
        Assert.Equal(1, scenario.ScrollsRead);
        Assert.True(r.View.State.Self.Spellbook.Knows(ScrollSpell));
        Assert.Single(r.ReadsDone);
        Assert.True(walk.LegBegins[0] >= r.ReadsDone[0], $"the leg began at {walk.LegBegins[0]:0.00}, the read's UseDone went out at {r.ReadsDone[0]:0.00}");
        Assert.InRange(walk.LegBegins[0] - r.ReadsDone[0], 0, 0.5); // then at once: the frame of the answer, or the next one for the stance's answer
        Assert.Equal(0, walk.BegunUnderAction);
        Assert.Equal(1, LinesWith(r, "the fight waits for the Use's answer, ACE's end of the read (m6-walk-after-action)"));
        Assert.Equal(1, LinesWith(r, "read: check after: the server's end of the read came (Confirmed, the Use's answer)"));

        for (var i = 0; i < 20; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(1, walk.Legs); // the leg walks on: no stuck rung gave it up
        Assert.Equal(0, LinesWith(r, "walk: given up"));
        Assert.Equal(0, scenario.WalksUnderAction);
    }

    [Fact]
    public void A_held_scroll_of_a_spell_she_never_casts_is_not_read_between_fights_but_left_for_the_sale_the_owners_ruling_of_2026_12_17()
    {
        const uint lure = 60_001;
        var r = new Rig(fight: LootRetryFight(kills: 1), known: KnownButTheScroll());
        r.Table[lure] = WorldActionRig.Spell(lure, SpellType.Enchantment) with { Name = "Frost Lure I", School = MagicSchool.ItemEnchantment, Power = 25 }; // under 50: ACE lets anyone read it, so only the ruling stops the read
        r.Scrolls[ScrollGuid] = (lure, 2.25, 3.0);
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 80);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk { TicksPerLeg = 100_000, StuckUnderAction = true }));
        HoldScroll(r, ScrollGuid, lure);
        for (var i = 0; i < 80; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(0, scenario.ScrollsRead);
        Assert.False(r.View.State.Self.Spellbook.Knows(lure));
        Assert.Equal(0, LinesWith(r, "read now, between fights"));
        Assert.Equal(1, LinesWith(r, "left in the pack for the sale, not read"));
    }

    [Fact]
    public void A_walk_asked_inside_a_pick_ups_chain_waits_for_its_end_then_begins_m6_walk_after_action()
    {
        // ACE holds her busy after the pick-up's put into the pack for the return stance and one more motion length (EnqueuePickupDone, Player_Inventory.cs 765-788 @95ef426d); the Action API holds the Inventory lane for it.
        var r = new Rig(fight: LootRetryFight(kills: 2)) { Corpses = true };
        r.CorpseItems.Add((0x80004001, 49227, 0x80, 4000, 50, "Frost Skeleton Minion Essence (50)"));
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(TuskerGuid + 1, TuskerSlave, FloorCell, 80); // out of range: the tour walks to it after the loot
        var walk = new FakeWalk { TicksPerLeg = 100_000, StuckUnderAction = true };
        var scenario = r.Scenario(walk);
        for (var i = 0; i < 4000 && walk.Legs == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(walk.Legs == 1 && r.Picked.Count == 1, $"legs {walk.Legs}, picked {r.Picked.Count}: " + string.Join(" | ", r.Log.Lines.TakeLast(20)));
        Assert.Equal(0, walk.BegunUnderAction);
        Assert.True(LinesWith(r, "walk: check before: ACE still holds her in an action (the Inventory lane holds a move's chain") >= 1, string.Join(" | ", r.Log.Lines.Where(l => l.Contains("m6-walk-after-action", StringComparison.Ordinal))));
        Assert.True(LinesWith(r, "walk: the server's end came") >= 1);
        Assert.Equal(0, scenario.WalksUnderAction);
    }

    [Fact]
    public void The_loot_steps_own_walk_for_a_line_asked_inside_a_pick_ups_chain_begins_at_its_end_m6_walk_after_action()
    {
        // Run fresh-m6r7h, 11:40:55.119 UTC: the pick-up #5046 of one corpse held the Inventory lane, the next corpse had no line, and the loot step's walk for a line began at once (leg 23, check after: under an action).
        var r = new Rig(fight: LootRetryFight(kills: 2) with { LootAggroMetres = 0 }) { Corpses = true, PickUpBusySeconds = AcePickUpBusy };
        r.ItemsOfCreature[SlaveA] = [(0x80004001, 49227, 0x80, 4000, 50, "Frost Skeleton Minion Essence (50)")];
        r.Add(SlaveA, TuskerSlave, OtherFloorCell, 30);
        r.Splash[SlaveA] = r.Add(SlaveB, TuskerSlave, Den, 33, hitsToKill: 100); // dies with the first; its corpse has no line from where she stands
        var walk = new FakeWalk { TicksPerLeg = 100_000, StuckUnderAction = true, BlockedCell = Den, KeepBlockedCell = true };
        walk.Floor.Add(SpotAt(OtherFloorCell, 27));
        walk.ClearFromCells.Add(OtherFloorCell);
        var scenario = r.Scenario(walk);
        for (var i = 0; i < 4000 && walk.Legs == 0; i++)
        {
            r.Frame(scenario, FrameSeconds);
        }

        var all = string.Join(" | ", r.Log.Lines.Where(l => l.Contains("walk", StringComparison.Ordinal) || l.Contains("loot", StringComparison.Ordinal)).TakeLast(30));
        Assert.True(walk.Legs == 1 && r.Picked.Count == 1, $"legs {walk.Legs}, picked {r.Picked.Count}: " + all);
        Assert.Equal(0, walk.BegunUnderAction);
        Assert.Equal(0, scenario.WalksUnderAction);
        Assert.Equal(1, LinesWith(r, "walk: check before: ACE still holds her in an action (the Inventory lane holds a move's chain"));
        Assert.Equal(1, LinesWith(r, "walk: the server's end came"));
    }

    [Fact]
    public void A_walk_asked_with_no_action_under_way_starts_at_once_m6_walk_after_action()
    {
        var r = new Rig();
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 80); // out of range: a leg of the tour
        var walk = new FakeWalk { TicksPerLeg = 100_000, StuckUnderAction = true };
        var scenario = ToTheFight(r, r.Scenario(walk));
        Assert.Null(r.View.Actions.ActionBusyReason);
        var before = r.Now;
        r.Frame(scenario);

        Assert.Equal(1, walk.Legs); // the first decision walks, in its own frame
        Assert.Equal(r.Now, walk.LegBegins[0]);
        Assert.True(walk.LegBegins[0] > before);
        Assert.Equal(0, walk.BegunUnderAction);
        Assert.Equal(0, LinesWith(r, "m6-walk-after-action"));
        Assert.Equal(0, scenario.WalksAfterAction);
    }

    [Fact]
    public void The_sight_and_the_pick_share_one_read_so_the_leg_is_not_stopped_and_begun_again_m6_sight_one_read()
    {
        // Run 6, 22:26:28.454 UTC: the sight saw 0x800022DA in line, and 16 ms later the pick read it blocked and walked a new leg, three times in 1.4 s. The fake walk's line reads clear mid-leg and blocked once the leg is
        // dropped: the two frames' inputs differ, as live.
        var r = new Rig();
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 80); // out of range: a leg of the tour
        var walk = new FakeWalk { TicksPerLeg = 100_000, ClearWhileWalkingCell = FloorCell };
        var scenario = ToTheFight(r, r.Scenario(walk));
        for (var i = 0; i < 20 && walk.Legs == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(1, walk.Legs);
        var casts = scenario.Tally.Casts;
        const uint Near = 0x80001234;
        r.Add(Near, TuskerSlave, FloorCell, 40); // a tusker walks into range, in line from the leg
        for (var i = 0; i < 60 && scenario.Tally.Casts == casts; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(scenario.Tally.Casts > casts, "the mage stops and casts at the creature the sight saw: " + string.Join(" | ", r.Log.Lines.TakeLast(12)));
        Assert.Equal(Near, r.CastTargets[^1]);
        Assert.Equal(1, walk.Legs); // no second leg: the drop was not followed by a restart
        Assert.Equal(1, walk.Abandons);
        Assert.Equal(1, LinesWith(r, $"sight: the walk is dropped; 0x{Near:X8} is in range with a clear line"));
        Assert.Equal(1, LinesWith(r, $"sight: the pick takes 0x{Near:X8} on the sight's own read of its line"));
        Assert.Equal(0, LinesWith(r, $"blocked: no clear line to 0x{Near:X8}"));
        Assert.Equal(1, scenario.SightPicks);
    }
}
