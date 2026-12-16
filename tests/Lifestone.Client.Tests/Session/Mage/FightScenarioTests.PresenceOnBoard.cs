using System.Reflection;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The fight's presence reads ask the session's threat board (docs/automation-engine.md E2, <c>TODO(engine-threat-flip)</c>): <see cref="FightScenario.AttackerNow"/> (loot-first, the loot's aggro rule, the gear swap's safe moment,
/// the airborne landing line; the forgetting bound's window) and <see cref="FightScenario.AttackerOn"/> (the rest's posture, mana under fire, the loot cut's cast wait, the idle watch, the survival layer's attacked read; the hit window).
/// Each answers as the fight's own list did, the fight's killed and dropped creatures set aside, with three differences: an attack heard before the list began counts, a creature that may not be attacked (or a player) is not
/// counted, and a drain cast on her counts where the list never took a line that starts with "You". An enchantment line is no attack for either. Over the scripted ACE and walk of the other fight tests, no creature spawned.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint VirindiTwo = VirindiGuid + 1;
    private const uint VirindiThree = VirindiGuid + 2;
    private const double HitWindow = RebuffDriver.FightQuietSeconds;

    /// <summary>The creatures a fight's list holds, whatever the presence reads say (the list still answers the counts and the pick).</summary>
    private static uint[] ListOf(FightScenario scenario) => [.. scenario.AttackerGuids];

    [Fact]
    public void M6_16_E2_the_presence_reads_take_a_swing_order_for_an_attack_at_once_and_name_its_creature_not_one_of_its_name()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100); // a target of the profile, out of the bolts' range
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 9, "Virindi", hitsToKill: 100, flags: Attackable); // the swinger, the farther of two of its name
        r.Add(VirindiTwo, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable); // the nearer one does nothing
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        Assert.False(scenario.AttackerOn(r.View, r.Now));
        Assert.Null(scenario.AttackerNow(r.View, r.Now));

        Swing(r, VirindiGuid, 2); // the order comes first: no notice yet

        var swung = Assert.NotNull(scenario.AttackerNow(r.View, r.Now));
        Assert.True(scenario.AttackerOn(r.View, r.Now));
        Assert.Equal((VirindiGuid, "Virindi", r.Now), (swung.Guid, swung.Name, swung.At));
        Assert.Equal([VirindiGuid], ListOf(scenario)); // the fight's own list took it at the swing too: the counts and the pick answer as before

        r.R.Tick(0.13); // the strike follows the swing by one attack animation
        MeleeHit(r);

        var struck = Assert.NotNull(scenario.AttackerNow(r.View, r.Now));
        Assert.Equal((VirindiGuid, r.Now), (struck.Guid, struck.At)); // the notice is the swinger's blow, not the nearer one's
        Assert.Equal([VirindiGuid], ListOf(scenario));
    }

    [Fact]
    public void M6_16_E2_after_a_kill_none_of_its_name_is_attacking_her_and_the_presence_reads_say_none_at_once()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 20 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        var hitter = r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 3, flags: Attackable);
        var second = r.Add(VirindiTwo, Virindi, Den, PlayerY + 9, "Virindi", hitsToKill: 100, flags: Attackable);
        var third = r.Add(VirindiThree, Virindi, Den, PlayerY + 14, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        Swing(r, VirindiGuid, 2);
        r.R.Tick(0.13);
        MeleeHit(r);
        Assert.Equal(VirindiGuid, Assert.NotNull(scenario.AttackerNow(r.View, r.Now)).Guid);

        for (var i = 0; i < 400 && !hitter.Dead; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(hitter.Dead);
        Assert.False(second.Dead || third.Dead); // two of its name still stand round, and no further hit came
        Assert.False(scenario.AttackerOn(r.View, r.Now)); // the very frame of the kill: the board forgets a creature at its Dead motion or deletion
        Assert.Null(scenario.AttackerNow(r.View, r.Now));
        for (var i = 0; i < 12; i++)
        {
            r.Frame(scenario);
            Assert.False(scenario.AttackerOn(r.View, r.Now));
            Assert.Null(scenario.AttackerNow(r.View, r.Now));
        }
    }

    [Fact]
    public void M6_16_E2_the_presence_reads_keep_their_windows_the_hit_window_open_and_the_forgetting_bound_closed()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 20 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        MeleeHit(r);
        var heardAt = r.Now;

        // the hit window, FightQuietSeconds: an attack exactly that old is out (the fight's list read "less than")
        Assert.True(scenario.AttackerOn(r.View, heardAt + 9.9));
        Assert.False(scenario.AttackerOn(r.View, heardAt + HitWindow));
        Assert.False(scenario.AttackerOn(r.View, heardAt + 10.1));

        // the forgetting bound, DefendForgetSeconds: an attack exactly that old is in (the list read "at most")
        Assert.NotNull(scenario.AttackerNow(r.View, heardAt + 19.9));
        Assert.NotNull(scenario.AttackerNow(r.View, heardAt + 20));
        Assert.Null(scenario.AttackerNow(r.View, heardAt + 20.1));
    }

    [Fact]
    public void M6_16_E2_a_shorter_forgetting_bound_ends_the_hit_window_sooner_and_self_defence_off_reads_none()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 4 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        MeleeHit(r);
        var heardAt = r.Now;

        Assert.True(scenario.AttackerOn(r.View, heardAt + 3.9)); // the list forgot an attacker quiet for the bound, which here is under the hit window
        Assert.False(scenario.AttackerOn(r.View, heardAt + 4.1));
        Assert.NotNull(scenario.AttackerNow(r.View, heardAt + 4));
        Assert.Null(scenario.AttackerNow(r.View, heardAt + 4.1));

        var off = new Rig(fight: new FightOptions { DefendForgetSeconds = 0 });
        off.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        off.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        var silent = ToTheFight(off, off.Scenario(new FakeWalk()));
        MeleeHit(off);
        Assert.False(silent.AttackerOn(off.View, off.Now)); // --fight-defend-forget-s 0: self-defence is off and so are its reads
        Assert.Null(silent.AttackerNow(off.View, off.Now));
    }

    [Fact]
    public void M6_16_E2_an_attacker_the_fight_dropped_after_its_hold_bound_does_not_answer_though_it_goes_on_hitting_and_the_board_holds_it()
    {
        var r = new Rig(fight: new FightOptions { DefendHoldSeconds = 5 });
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 40);
        r.Add(VirindiGuid, Virindi, NoGoCell, 30, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk { BlockedCell = NoGoCell }));

        for (var i = 0; i < 80 && LinesWith(r, "could not be cast at for 5 s") == 0; i++)
        {
            if (i % 4 == 0)
            {
                MeleeHit(r);
            }

            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "self-defence: Virindi 0x80002001 could not be cast at for 5 s")); // dropped: the fight does not fight it back while it stays in the table
        MeleeHit(r); // it goes on hitting her

        Assert.False(scenario.AttackerOn(r.View, r.Now));
        Assert.Null(scenario.AttackerNow(r.View, r.Now));
        Assert.Empty(ListOf(scenario));
        var open = new ThreatQuery(double.PositiveInfinity, 10, ThreatHeard.Attacks, ThreatStanding.Attackers);
        Assert.Equal(VirindiGuid, ThreatBoard.For(r.View).Ask(r.View, in open, r.Now).Guid); // the board holds it; the fight's skip is what sets it aside
    }

    [Fact]
    public void M6_16_E2_a_creature_the_fight_killed_is_set_aside_though_the_table_still_shows_it_alive()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 20 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        MeleeHit(r);
        Assert.True(scenario.AttackerOn(r.View, r.Now));

        var killed = (List<uint>)typeof(FightScenario).GetField("_killed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scenario)!;
        killed.Add(VirindiGuid); // the kill the fight settled where the table still showed the body standing (the target that died during the wind-up)

        Assert.False(scenario.AttackerOn(r.View, r.Now));
        Assert.Null(scenario.AttackerNow(r.View, r.Now));
    }

    [Fact]
    public void M6_16_E2_an_attack_heard_before_the_fight_stage_counts_for_the_board_where_the_list_had_not_begun_and_the_latest_attacker_is_named()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        r.Add(VirindiTwo, 237, Den, PlayerY + 9, "Virindi Master", hitsToKill: 100, flags: Attackable);
        var scenario = r.Scenario(new FakeWalk());
        r.Frame(scenario); // the first step makes the board: it hears from here, as the session's
        Assert.NotEqual("fight", scenario.Stage);
        MeleeHit(r); // the Virindi hit her before the fight stage began: the fight's list was not hearing yet
        var heardAt = r.Now;

        ToTheFight(r, scenario);

        Assert.Empty(ListOf(scenario)); // the list began at the fight stage
        var before = Assert.NotNull(scenario.AttackerNow(r.View, heardAt + 1)); // the board is the session's: an attack heard before the list began counts
        Assert.Equal((VirindiGuid, heardAt), (before.Guid, before.At));
        Assert.True(scenario.AttackerOn(r.View, heardAt + 1));

        r.R.Tick(1);
        Swing(r, VirindiTwo, 2); // a second attacker, heard later and farther off: the one named is the latest
        var latest = Assert.NotNull(scenario.AttackerNow(r.View, r.Now));
        Assert.Equal((VirindiTwo, "Virindi Master"), (latest.Guid, latest.Name));
    }

    [Fact]
    public void M6_16_E2_a_spell_cast_on_her_reads_the_same_for_the_list_and_the_board_the_dispel_line_counts_and_the_enchantment_line_does_not()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));

        // ACE writes an enchantment another casts on her, a friend's buff or a creature's debuff, in the past tense (WorldObject_Magic.cs:466): no attack for the list or the board
        r.R.Raw(AceWireWriters.ServerMessage("Virindi cast Heal Self on you", 7));
        Assert.Empty(ListOf(scenario));
        Assert.False(scenario.AttackerOn(r.View, r.Now));
        Assert.Null(scenario.AttackerNow(r.View, r.Now));

        // the present tense is ACE's dispel line (WorldObject_Magic.cs:1429), a hostile spell cast on her: an attack for both
        r.R.Raw(AceWireWriters.ServerMessage("Virindi casts Heal Self on you", 7));
        Assert.Equal([VirindiGuid], ListOf(scenario));
        Assert.True(scenario.AttackerOn(r.View, r.Now));
        Assert.Equal(VirindiGuid, Assert.NotNull(scenario.AttackerNow(r.View, r.Now)).Guid);
    }

    [Fact]
    public void M6_16_E2_a_drain_cast_on_her_by_a_creature_is_an_attack_for_the_board_where_the_list_never_took_a_line_that_starts_with_you()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));

        r.R.Raw(AceWireWriters.ServerMessage("You lose 9 points of health due to Virindi casting Drain Health Other II on you", 7)); // ACE's target message of a transfer spell (WorldObject_Magic.cs:844)

        Assert.Empty(ListOf(scenario));
        Assert.True(scenario.AttackerOn(r.View, r.Now));
        Assert.Equal(VirindiGuid, Assert.NotNull(scenario.AttackerNow(r.View, r.Now)).Guid);
    }

    [Fact]
    public void M6_16_E2_a_creature_that_may_not_be_attacked_and_a_player_are_not_counted_where_the_list_counted_them()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100); // no attackable bit
        r.Add(VirindiTwo, Virindi, Den, PlayerY + 6, "Player Killer", hitsToKill: 100, flags: Attackable | WorldObjectTable.PlayerFlag); // a player
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));

        Swing(r, VirindiGuid, 2);
        Swing(r, VirindiTwo, 2);

        Assert.Equal([VirindiGuid, VirindiTwo], ListOf(scenario).Order()); // the list took both: any creature a swing order named
        Assert.False(scenario.AttackerOn(r.View, r.Now));
        Assert.Null(scenario.AttackerNow(r.View, r.Now));
    }

    /// <summary>
    /// Two callers of <see cref="FightScenario.AttackerNow"/> on one sequence: loot-first answers a swing order alone, at the swing (class d of the shadow report: before its notice), and the loot's aggro rule holds the put-off
    /// corpse while the board says the creature attacked inside the bound, then lets it go.
    /// </summary>
    [Fact]
    public void M6_16_E2_a_swing_order_alone_puts_the_corpse_off_at_the_swing_and_the_aggro_rule_holds_it_until_the_bound_has_passed()
    {
        var r = new Rig(fight: LootRetryFight(kills: 3, defendForget: 5)) { Corpses = true };
        var a = r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(VirindiGuid, Virindi, Den, 60, "Virindi", hitsToKill: 100_000, flags: Attackable); // 40 m from her, 30 m from the corpse: not beside it, avoided by the profile
        var scenario = r.Scenario(new FakeWalk());
        var swung = false;
        var swungAt = double.NaN;

        for (var i = 0; i < 160 && (r.Opened.Count == 0 || scenario.LootBusy); i++)
        {
            FrameWith(r, scenario, () =>
            {
                if (a.Dead && !swung)
                {
                    swung = true;
                    swungAt = r.Now;
                    Swing(r, VirindiGuid, 2); // the server's swing order names her; no damage notice follows
                }
            });
            if (swung && r.Now < swungAt + 4.5)
            {
                Assert.Empty(r.Opened); // put off while the attack is fresh
            }
        }

        Assert.True(swung);
        Assert.Contains(r.Log.Lines, l => l.Contains("is put off: Virindi 0x80002001 attacked the mage", StringComparison.Ordinal)); // loot-first, at the swing: the notice never came
        Assert.Equal([CorpseA], r.Opened);
        Assert.True(r.Now >= swungAt + 5, "the corpse waited for the attacker to be forgotten"); // the aggro rule, the bound 5 s
        Assert.EndsWith(" corpses_opened=1 loot_left_aggro=1 loot_left_decayed=0 worth_a_look=0 stack_merges=0 loot_busy_waits=0 loot_left_busy=0", scenario.LootFields(), StringComparison.Ordinal);
    }

    /// <summary>The same two callers on the sequence of a kill (class e): the creature that hit her is dead and two of its name stand round, so neither loot-first nor the aggro rule has an attacker to answer, and the put-off corpse is looted at once.</summary>
    [Fact]
    public void M6_16_E2_after_the_kill_of_the_one_that_hit_her_the_aggro_rule_lets_the_corpse_go_at_once_though_two_of_its_name_stand_round()
    {
        var r = new Rig(fight: LootRetryFight(kills: 3, defendForget: 20)) { Corpses = true };
        var a = r.Add(SlaveA, TuskerSlave, Den, 30);
        var hitter = r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 3, flags: Attackable); // at her, avoided by the profile
        r.Add(VirindiTwo, Virindi, Den, PlayerY + 60, "Virindi", hitsToKill: 100_000, flags: Attackable); // two of its name stand round, far from her and the corpse
        r.Add(VirindiThree, Virindi, Den, PlayerY + 70, "Virindi", hitsToKill: 100_000, flags: Attackable);
        var scenario = r.Scenario(new FakeWalk());
        var hit = false;
        var diedAt = double.NaN;

        for (var i = 0; i < 600 && r.Opened.Count == 0; i++)
        {
            FrameWith(r, scenario, () =>
            {
                if (a.Dead && !hit)
                {
                    hit = true;
                    Swing(r, VirindiGuid, 2); // the Virindi swings at her and strikes in the tick the tusker dies: the corpse is put off
                    r.R.Tick(0.13);
                    MeleeHit(r);
                }
            });
            if (hitter.Dead && double.IsNaN(diedAt))
            {
                diedAt = r.Now;
            }
        }

        Assert.True(hit && hitter.Dead, "the fight killed the one that hit her");
        Assert.Contains(r.Log.Lines, l => l.Contains("is put off: Virindi 0x80002001 attacked the mage", StringComparison.Ordinal)); // loot-first answered the swing
        Assert.Equal([VirindiGuid + Rig.CorpseOffset], r.Opened); // the hitter's own corpse, the first looted: the tusker's is still put off
        Assert.True(r.Now - diedAt < 10, $"the corpse was opened {r.Now - diedAt:0.0} s after the kill: the bound of 20 s is for an attacker that is alive"); // class e: two of its name still stand round and none hit her
        Assert.Null(scenario.AttackerNow(r.View, r.Now));
        Assert.False(scenario.AttackerOn(r.View, r.Now));
    }

    /// <summary>The loot step's check before of a replace (its <c>BeginSwap</c>), asked as the Wearing stage asks it: whether it goes ahead, and why not.</summary>
    private static (bool Begun, string Why) AskSwap(Rig r, object loot, uint find, uint old)
    {
        var choice = new SelfEquipChoice(SelfEquipKind.Replace, find, "Shoes", RelightChest, old, "a test's replace");
        var olds = SelfEquipJudge.Worn(r.R.H.State).Where(w => w.Guid == old).ToList();
        var args = new object?[] { r.View, r.Now, choice, (IReadOnlyList<WornPiece>)olds, false, null };
        var begun = (bool)loot.GetType().GetMethod("BeginSwap", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(loot, args)!;
        return (begun, (string?)args[5] ?? string.Empty);
    }

    /// <summary>The gear swap's safe moment (<c>BeginSwap</c>), a third caller of <see cref="FightScenario.AttackerNow"/>: refused while the board says one attacked her inside the bound, and begun when none did.</summary>
    [Fact]
    public void M6_16_E2_the_gear_swaps_check_before_waits_for_the_board_to_say_none_attacked_her_inside_the_bound()
    {
        const uint Old = 0x80007C01, Find = 0x80007C02;
        var r = GearLoreRig();
        var closet = new RelightCloset(r);
        var scenario = r.Scenario(new FakeWalk());
        var loot = ToTheLoot(r, scenario, closet);
        closet.Lore(200);
        closet.WornPiece("Shoes", Old, RelightChest, RelightChestCoverage, 100, RelightMinorFocus);
        closet.PackPiece("Shoes", Find, RelightChest, RelightChestCoverage, 100, RelightMinorFocus);
        r.Add(VirindiGuid, Virindi, Den, 60, "Virindi", hitsToKill: 100_000, flags: Attackable); // far from her, avoided by the profile
        MeleeHit(r);
        var heardAt = r.Now;

        var (begun, why) = AskSwap(r, loot, Find, Old);
        Assert.False(begun);
        Assert.Contains("Virindi 0x80002001 attacked her 0 s ago: not a safe moment", why, StringComparison.Ordinal);

        r.R.Tick(FightOptions.DefaultDefendForgetSeconds + 1); // quiet for longer than the bound
        Assert.True(r.Now - heardAt > FightOptions.DefaultDefendForgetSeconds);
        (begun, why) = AskSwap(r, loot, Find, Old);
        Assert.True(begun, why);
    }
}
