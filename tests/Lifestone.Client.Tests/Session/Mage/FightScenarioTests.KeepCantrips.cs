using System.Numerics;
using DatReaderWriter.Enums;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 14 keep every great cantrip (the owner, 2026-11-15): the loot step makes room for a great-cantrip piece on the same corpse visit, before the take. Live 10:08:39 (ladder29): Studded Leather Leggings with Major Life Magic Aptitude,
/// burden 726, left at 17,664 of 17,850 over the load line. Here the scripted ACE takes her drops (019A, the burden lowered by the item's), answers one "You're too busy!" or refuses one outright; each drop is checked after, and the
/// piece is taken only when it fits; else it is left loudly and the full-pack trip is due.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint MajorLifeSpell = 2520; // ACE's id: the useful-cantrip judge reads what it raises (Life Magic) from the spell table
    private const uint Leggings = 0x8C0D0001, SilverEwer = 0x8C0D0011, GoldPlatter = 0x8C0D0012, Diamond = 0x8C0D0013;

    /// <summary>
    /// A rig whose corpse holds the leggings (a Major Life Magic Aptitude its appraisal names) and whose pack holds <paramref name="carried"/>, with the burden <paramref name="underTheLine"/> under the den's load line (the 10:08 case: 186).
    /// </summary>
    private static (Rig Rig, long Line) CantripRig(int underTheLine, params (uint Guid, uint Wcid, uint Type, uint Value, ushort Burden, string Name)[] carried) => CantripRig(underTheLine, LootRetryFight(kills: 1), carried);

    /// <summary>The same rig with the fight's own options (M6 sprint, <c>m6-cantrip-fetch</c>: a ground with jumps, more kills).</summary>
    private static (Rig Rig, long Line) CantripRig(int underTheLine, FightOptions fight, params (uint Guid, uint Wcid, uint Type, uint Value, ushort Burden, string Name)[] carried)
    {
        var r = new Rig(fight: fight) { Corpses = true };
        r.Table[MajorLifeSpell] = WorldActionRig.Spell(MajorLifeSpell, SpellType.Enchantment) with { Name = "Major Life Magic Aptitude" };
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.CorpseItems.Add((Leggings, 9301, 0x2, 8753, 726, "Studded Leather Leggings"));
        r.AppraisedSpells[Leggings] = [MajorLifeSpell];
        foreach (var c in carried)
        {
            var item = LootRulesTests.Item(c.Type, c.Value, c.Burden, c.Guid, c.Name, c.Wcid);
            r.R.H.R.Reducer.OnCreateObject(r.R.H.R.Context, item.Created with { Weenie = item.Created.Weenie with { Header = item.Created.Weenie.Header | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player } }, isUpdate: false);
            r.R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, c.Guid, WorldActionRig.Player, 0, 0));
        }

        var percent = r.Fight.EffectiveLootThresholds.LoadLinePercent;
        Assert.True(percent > 0, "the den's loot has a load line");
        var line = (long)LootContext.Of(r.View.State).Capacity * percent / 100;
        r.R.PrivateInt(PlayerInventory.EncumbranceProperty, (int)(line - underTheLine));
        return (r, line);
    }

    private static readonly (uint, uint, uint, uint, ushort, string)[] SellLoot =
    [
        (GoldPlatter, 9312, 0x80, 900, 300, "Gold Platter"), // v/b 3
        (Diamond, 9313, 0x800, 5000, 10, "Diamond"), // v/b 500
        (SilverEwer, 9311, 0x80, 400, 400, "Silver Ewer"), // v/b 1
    ];

    [Fact]
    public void A_great_cantrip_piece_over_the_load_line_is_taken_after_the_lowest_value_per_burden_sell_loot_is_dropped_and_checked()
    {
        var (r, line) = CantripRig(186, SellLoot);
        Assert.Equal(3, CantripRoom.SellLoot(r.View.State, CantripRoomTests.Book(r.View.State, r.Fight.GroundProfile, r.Fight.EffectiveLootThresholds.KeepAside, new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>())).Count); // the den's home buyers take all three
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Equal([SilverEwer, GoldPlatter], r.Dropped); // 186 under the line, 726 to fit: the 400 (v/b 1), then the 300 (v/b 3); the diamond stays
        Assert.Contains(Leggings, r.Picked);
        var inventory = r.View.State.Self.Inventory;
        Assert.True(inventory.Find(Leggings).Held);
        Assert.True(inventory.Find(Diamond).Held);
        Assert.False(inventory.Contains(SilverEwer) || inventory.Contains(GoldPlatter));
        Assert.Equal((int)(line - 186 - 700), inventory.Burden); // the rig lowers the burden by each drop's (its pick-ups add none)
        Assert.Equal(1, LinesWith(r, "loot: make room for the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; value 8753, burden 726)"));
        Assert.Equal(1, LinesWith(r, "loot: room: dropping 'Silver Ewer' 0x8C0D0011 value 400 burden 400 v/b 1 (pack rule trade-goods"));
        Assert.Equal(1, LinesWith(r, $"loot: room: dropped 'Silver Ewer' 0x8C0D0011 value 400 burden 400 v/b 1 (pack rule trade-goods: sell loot, the lowest value per burden she carries) to make room for the great cantrip 'Studded Leather Leggings' 0x8C0D0001: Confirmed: dropped; check after: gone from her pack, burden {line - 186} -> {line - 586} of "));
        Assert.Equal(1, LinesWith(r, "loot: room: dropped 'Gold Platter' 0x8C0D0012"));
        Assert.Equal(1, LinesWith(r, $"loot: room made for the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; value 8753, burden 726): burden {line - 186} -> {line - 886} of "));
        Assert.Equal(1, LinesWith(r, "loot: the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude) is in her pack (check after the take)"));
        var lines = r.Log.Lines.ToList();
        Assert.True(lines.FindIndex(l => l.Contains("loot: room made for", StringComparison.Ordinal)) < lines.FindIndex(l => l.Contains("loot: taking 'Studded Leather Leggings'", StringComparison.Ordinal)), "the room is made before the take");
        Assert.Contains(" great_cantrips_taken=1 great_cantrips_left=0 loot_room_drops=2 loot_room_dropped_value=1300", scenario.LootFields(), StringComparison.Ordinal);
        Assert.Equal(0, PackRoomMemory.For(r.View.State).LoadLeftKeepers); // kept: no trip is called for it
    }

    /// <summary>
    /// run-fresh-m6r16 13:50:49Z: the breastplate carried a wear-review note, yet the verdict sold it (a piece that needs a defence skill is sell loot whatever noted it), and the room's drop was refused as "kept aside since the
    /// plan" with the reserve short. Here the ewer is noted before the plan reads the pack and its appraisal asks Melee Defense: the drop goes ahead.
    /// </summary>
    [Fact]
    public void A_piece_the_verdict_sells_is_dropped_though_a_review_note_older_than_the_plan_names_it()
    {
        var (r, _) = CantripRig(186, SellLoot);
        var answer = KeepAsideRuleTests.Answer(SilverEwer);
        r.View.State.Appraisals.Add(answer with { IntProperties = answer.IntProperties.Add(SelfEquipJudge.UseRequiresSkillInt, 6) }, 0); // ACE's skill 6: Melee Defense
        Lifestone.Client.Session.Quartermaster.SaleDesk.For(r.View.State).Memory.KeptAside.Add(SilverEwer);
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Equal([SilverEwer, GoldPlatter], r.Dropped);
        Assert.Contains(Leggings, r.Picked);
        Assert.Equal(0, LinesWith(r, "is kept aside since the plan"));
    }

    [Fact]
    public void A_drop_answered_busy_is_sent_again_after_the_wait_and_the_piece_is_still_taken()
    {
        var (r, _) = CantripRig(186, SellLoot);
        r.BusyDrops = 1;
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Equal([SilverEwer, SilverEwer, GoldPlatter], r.Dropped);
        Assert.Equal(1, LinesWith(r, "loot: room: the drop of 'Silver Ewer' 0x8C0D0011 was answered busy (0x001D \"You're too busy!\""));
        Assert.True(r.View.State.Self.Inventory.Find(Leggings).Held);
        Assert.Contains(" loot_busy_waits=1 ", scenario.LootFields(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A drop ACE refuses outright ends the drops for the corpse, and the piece that then does not fit is left loudly with the trip due (the check after the drops). M6 sprint (<c>m6-cantrip-fetch</c>, <c>m6-cantrip-over-line</c>): the
    /// corpse is remembered; read again, the sell loot still droppable (the platter's 300 and the diamond's 10, the refused ewer left out) cannot meet the line, so the plan's own rule takes the piece over it, and the corpse is fetched.
    /// </summary>
    [Fact]
    public void A_drop_refused_outright_ends_the_drops_the_piece_is_left_loudly_with_the_trip_due_and_the_remembered_corpse_is_fetched_over_the_line()
    {
        var (r, _) = CantripRig(186, SellLoot);
        HourLoadAtBase(r);
        r.RefuseDrops.Add(SilverEwer);
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Equal([SilverEwer], r.Dropped); // no more drops for the corpse once one is refused, and none for the fetch
        Assert.Equal(1, LinesWith(r, "loot: room: the drop of 'Silver Ewer' 0x8C0D0011 ended ServerError"));
        Assert.Equal(1, LinesWith(r, "loot: room NOT made for the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; burden 726): over the load line when read again"));
        Assert.Equal(1, PackRoomMemory.For(r.View.State).LoadLeftKeepers); // the full-pack trip is due at once
        Assert.Equal(1, LinesWith(r, "loot: room: the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; burden 726) is left on the corpse 0x80001101 (over the load line when read again"));
        Assert.Equal(1, LinesWith(r, "loot: room: check before (m6-cantrip-fetch): the remembered great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; burden 726) fits now ("));
        Assert.Equal(1, LinesWith(r, "over the load line (m6-cantrip-over-line): the corpse 0x80001101 is fetched"));
        Assert.Equal([CorpseA, CorpseA], r.Opened);
        Assert.True(r.View.State.Self.Inventory.Find(Leggings).Held);
        Assert.Equal(1, LinesWith(r, "loot: room: check after (m6-cantrip-fetch): the remembered great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude) is in her pack: fetched "));
        Assert.Contains(" great_cantrips_taken=1 great_cantrips_left=1 loot_room_drops=0 ", scenario.LootFields(), StringComparison.Ordinal);
    }

    /// <summary>
    /// M6 sprint (<c>m6-cantrip-over-line</c>; run 10, 2026-11-21 07:36:00 UTC: the 'Shoes' with Major Focus left at 22,477 of the line 21,750 while she carried 15 burden of sell loot). Here the burden is 5 under the line, the leggings
    /// weigh 726 and the one piece of sell loot 10: no drop can meet the line. Before the fix nothing was dropped and the piece was left, loudly, with the trip due; now it is taken over the line with no drop, on a ground with no jumps
    /// (the default den), under ACE's own limit.
    /// </summary>
    [Fact]
    public void When_what_she_may_not_drop_passes_the_line_the_piece_is_taken_over_it_with_no_drop_and_no_trip_M6_sprint()
    {
        var (r, line) = CantripRig(5, (Diamond, 9313, 0x800, 5000, 10, "Diamond"));
        Assert.Empty(r.Fight.GroundProfile.Jumps);
        HourLoadAtBase(r);
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Empty(r.Dropped); // a drop of the diamond's 10 would not meet the line: none is made
        Assert.Contains(Leggings, r.Picked);
        Assert.True(r.View.State.Self.Inventory.Find(Leggings).Held);
        Assert.True(r.View.State.Self.Inventory.Find(Diamond).Held);
        Assert.Equal(1, LinesWith(r, $"loot: over the load line for the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; value 8753, burden 726): dropping all 1 sell loot item(s) she carries (burden 10, value 5000) cannot make room: burden {line - 5} + 726 against the load line"));
        Assert.Equal(1, LinesWith(r, "it is taken over the line, under 150% = "));
        Assert.Equal(1, LinesWith(r, "(c) 199%: strictly under 200% of ")); // the rig's Strength has no line on it: its unbuffed capacity is its capacity
        Assert.Equal(1, LinesWith(r, "): (a) sets it); great cantrips first (m6-cantrip-over-line)"));
        Assert.Equal(0, LinesWith(r, "loot: NO ROOM"));
        Assert.Equal(1, LinesWith(r, "loot: the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude) is in her pack (check after the take)"));
        Assert.Equal(0, PackRoomMemory.For(r.View.State).LoadLeftKeepers);
        Assert.Contains(" great_cantrips_taken=1 great_cantrips_left=0 loot_room_drops=0 ", scenario.LootFields(), StringComparison.Ordinal);
    }

    /// <summary>
    /// M6 sprint (<c>m6-cantrip-over-line</c>): the hour load on, its line held at the base (no comfortable read: the trial's shape at run 10 07:36, <c>line 100% (base 100%, ..., top 150%, ...)</c>), and its top at the owner's 150%
    /// (the level-up job in a known dungeon, m6/safe-load): the over-the-line take's limit (a).
    /// </summary>
    private static void HourLoadAtBase(Rig r, int top = 150)
    {
        var load = LootContext.Of(r.View.State);
        CycleLoad.For(r.View.State).Begin(r.Fight.GroundProfile.Key, r.Now, load.Burden, load.Capacity, new CycleLoadSettings(), topPercent: top);
    }

    /// <summary>
    /// M6 sprint (<c>m6-cantrip-over-line</c>, <c>m6-cantrip-fetch</c>): a take that would cross the limit is no take. She stands 100 under the hour load's top 150% (the line at its base, 100%), so the leggings' 726 would cross it: the
    /// piece is left, loudly, and the corpse remembered. Once the burden falls to 120% (a drop or a trip lowers it), the piece fits under the top, over the line, and the corpse is fetched.
    /// </summary>
    [Fact]
    public void A_great_cantrip_whose_take_would_cross_the_over_line_limit_is_left_and_remembered_then_fetched_under_it_M6_sprint()
    {
        var fight = LootRetryFight(kills: 3);
        var probe = new Rig(fight: fight);
        var capacity = LootContext.Of(probe.View.State).Capacity;
        var basePercent = fight.EffectiveLootThresholds.LoadLinePercent;
        var line = (long)capacity * basePercent / 100;
        var top = (long)capacity * 150 / 100;
        var (r, _) = CantripRig((int)(line - (top - 100)), fight, (Diamond, 9313, 0x800, 5000, 10, "Diamond")); // the burden is the top less 100
        HourLoadAtBase(r);
        r.Add(VirindiGuid, Virindi, Den, 60, "Virindi", hitsToKill: 100_000); // 40 m off, avoided: no target in reach once the tusker is dead
        var scenario = r.Scenario(new FakeWalk());

        for (var i = 0; i < 400 && LinesWith(r, "the corpse is remembered and fetched once") == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.DoesNotContain(Leggings, r.Picked);
        Assert.Equal(0, LinesWith(r, "loot: over the load line for the great cantrip"));
        Assert.Equal(1, LinesWith(r, "loot: NO ROOM for the great cantrip 'Studded Leather Leggings' 0x8C0D0001"));
        Assert.Equal(1, LinesWith(r, "loot: room: the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; burden 726) is left on the corpse 0x80001101 ("));
        for (var i = 0; i < 40; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal([CorpseA], r.Opened); // nothing changed: the take would still cross it

        r.R.PrivateInt(PlayerInventory.EncumbranceProperty, (int)((long)capacity * 120 / 100)); // 120% now: 726 more stays under 150%
        for (var i = 0; i < 400 && !r.View.State.Self.Inventory.Find(Leggings).Held; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(r.View.State.Self.Inventory.Find(Leggings).Held, string.Join(" | ", r.Log.Lines.Where(l => l.Contains("room:", StringComparison.Ordinal) || l.Contains("loot:", StringComparison.Ordinal)).TakeLast(20)));
        Assert.Equal([CorpseA, CorpseA], r.Opened);
        Assert.Equal(1, LinesWith(r, "over the load line (m6-cantrip-over-line): the corpse 0x80001101 is fetched"));
        Assert.Equal(1, LinesWith(r, "loot: over the load line for the great cantrip 'Studded Leather Leggings' 0x8C0D0001")); // at the fetch, under the top
        Assert.Empty(r.Dropped);
    }

    /// <summary>A ground with one running jump (the den with a pit added): past its line her flight would fall short, so without the jump's cap read a great cantrip is never taken over the line there.</summary>
    private static FightOptions JumpGround(int kills) => LootRetryFight(kills: kills) with
    {
        GroundForTest = GroundCatalog.Get(FightOptions.DefaultGround) with
        {
            Jumps = [new PitJump("the rig's pit", Den, 6f, 10.75f, new PitJumpSide(Den, Vector3.Zero, Vector3.Zero, Vector3.Zero), new PitJumpSide(Den, Vector3.Zero, Vector3.Zero, Vector3.Zero))],
        },
    };

    /// <summary>
    /// M6 sprint (<c>m6-cantrip-fetch</c>): where the piece truly cannot be taken (a ground with jumps whose cap is not read, one diamond to drop), it is left, loudly, as before; the corpse is now remembered. While nothing she carries changes
    /// it is not fetched; once the burden falls (by 800 here, as a drop or a trip lowers it) and the plan's own rule finds room, the fight, with no target in reach, goes back to the corpse, takes the piece and checks it is in her pack.
    /// </summary>
    [Fact]
    public void A_great_cantrip_left_for_room_is_remembered_and_fetched_once_a_drop_makes_room_M6_sprint()
    {
        var (r, line) = CantripRig(5, JumpGround(kills: 3), (Diamond, 9313, 0x800, 5000, 10, "Diamond"));
        r.Add(VirindiGuid, Virindi, Den, 60, "Virindi", hitsToKill: 100_000); // 40 m from the player, avoided: the fight has no target in reach once the tusker is dead
        var scenario = r.Scenario(new FakeWalk());

        for (var i = 0; i < 400 && LinesWith(r, "the corpse is remembered and fetched once") == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "loot: NO ROOM for the great cantrip 'Studded Leather Leggings' 0x8C0D0001")); // left as before: the pit-hold is the body's limit
        Assert.Equal(1, LinesWith(r, "loot: room: the great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; burden 726) is left on the corpse 0x80001101 (dropping all 1 sell loot item(s)"));
        Assert.DoesNotContain(Leggings, r.Picked);
        for (var i = 0; i < 40; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal([CorpseA], r.Opened); // nothing she carries changed: no fetch
        Assert.Equal(1, LinesWith(r, "loot: room: check before (m6-cantrip-fetch): the remembered great cantrip 'Studded Leather Leggings' 0x8C0D0001 on the corpse 0x80001101 still finds no room"));

        r.R.PrivateInt(PlayerInventory.EncumbranceProperty, (int)(line - 800)); // a drop or a trip: 800 under the line now
        for (var i = 0; i < 400 && !r.View.State.Self.Inventory.Find(Leggings).Held; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(r.View.State.Self.Inventory.Find(Leggings).Held, string.Join(" | ", r.Log.Lines.TakeLast(30)));
        Assert.Equal([CorpseA, CorpseA], r.Opened); // fetched: the same corpse opened again
        Assert.Equal(1, LinesWith(r, "loot: room: check before (m6-cantrip-fetch): the remembered great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude; burden 726) fits now ("));
        for (var i = 0; i < 20; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "loot: room: check after (m6-cantrip-fetch): the remembered great cantrip 'Studded Leather Leggings' 0x8C0D0001 (Major Life Magic Aptitude) is in her pack: fetched "));
        Assert.True(r.View.State.Self.Inventory.Find(Diamond).Held); // nothing was dropped for it
        Assert.Empty(r.Dropped);
    }

    /// <summary>
    /// M6 sprint (<c>m6-cantrip-fetch</c>): a corpse still remembered when its fight ends is handed to the next fight on the session, which takes it over while it is in view and inside its window, and fetches the piece once room is found.
    /// </summary>
    [Fact]
    public void A_corpse_remembered_at_a_fights_end_is_taken_over_by_the_next_fight_and_fetched_there_M6_sprint()
    {
        var (r, line) = CantripRig(5, JumpGround(kills: 1), (Diamond, 9313, 0x800, 5000, 10, "Diamond"));
        r.Add(VirindiGuid, Virindi, Den, 60, "Virindi", hitsToKill: 100_000);
        var first = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(first)); // the one kill: the fight is won with the corpse remembered
        Assert.Equal(1, LinesWith(r, "loot: room: the corpse 0x80001101 remembered for its great cantrip 'Studded Leather Leggings' 0x8C0D0001 is handed to the next fight "));
        Assert.DoesNotContain(Leggings, r.Picked);

        r.R.PrivateInt(PlayerInventory.EncumbranceProperty, (int)(line - 800)); // the room comes between the fights
        Assert.Contains(r.Places, p => p.Contains("poi", StringComparison.Ordinal)); // the rig's fight left the den at its end
        r.ArriveIn(Den); // she is back where the corpse still lies when the next fight begins
        var next = r.Scenario(new FakeWalk());
        for (var i = 0; i < 400 && !r.View.State.Self.Inventory.Find(Leggings).Held; i++)
        {
            r.Frame(next);
        }

        Assert.True(LinesWith(r, "loot: room: the corpse 0x80001101 remembered for its great cantrip 'Studded Leather Leggings' 0x8C0D0001 is taken over from the last fight (") == 1, string.Join(" | ", r.Log.Lines.Where(l => l.Contains("room:", StringComparison.Ordinal) || l.Contains("retried", StringComparison.Ordinal) || l.Contains("loot:", StringComparison.Ordinal)).TakeLast(30)));
        Assert.True(r.View.State.Self.Inventory.Find(Leggings).Held, string.Join(" | ", r.Log.Lines.Where(l => l.Contains("room:", StringComparison.Ordinal) || l.Contains("loot:", StringComparison.Ordinal) || l.Contains("target", StringComparison.Ordinal)).TakeLast(30)));
        Assert.Equal([CorpseA, CorpseA], r.Opened);
    }
}
