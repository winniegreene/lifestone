using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>A swordsman's hands after a death: his weapon and shield by <see cref="HandsRun"/>, at the respawn and again after the corpse's things came back.</summary>
public sealed partial class DeathHandlerTests
{
    /// <summary>The swordsman on foot beside Holtburg at <paramref name="level"/>, with his own sheet, no kit and nothing held; <paramref name="hold"/> gives him his things.</summary>
    private static (HandlerRig Rig, HandsServer Hands) Swordsman(int level, Action<HandsServer> hold)
    {
        var rig = new HandlerRig("holtburg-outskirts", spare: false, kitless: true, level: level);
        rig.R.H.State.Policy = Policies.Swordsman();
        rig.R.H.Describe(SwordsmanSheet.Description(level));
        var hands = new HandsServer(rig.R);
        rig.Hands = hands;
        rig.Drops.Clear();
        hold(hands);
        rig.R.CombatModeIs(CombatModes.NonCombat);
        rig.Worn.Snapshot(rig.R.H.State);
        return (rig, hands);
    }

    /// <summary>He casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>): no rebuff of his own before the trip or after it, and the magic mode is never asked.</summary>
    private static void CastNothing(HandlerRig rig, DeathHandler handler, HandsServer hands)
    {
        Assert.Equal((DeathLegVerdict.RebuffedSkipped, DeathLegVerdict.RebuffedSkipped, 0), (handler.Rebuffed, handler.RebuffedPretrip, handler.Relines));
        Assert.Single(rig.Log.Entries, e => e.Message.StartsWith("handler: TODO(fighter-own-buffs): the swordsman casts nothing in the field: ", StringComparison.Ordinal));
        Assert.DoesNotContain($"mode:{CombatModes.Magic}", hands.Ops);
    }

    private (DeathHandler Handler, ScenarioStatus Status) Handled(HandlerRig rig)
    {
        rig.Die();
        rig.Settle();
        var handler = Begun(rig);
        var status = rig.Run(handler);
        Dump(rig, handler);
        return (handler, status);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    public void A_swordsman_who_died_with_the_wand_in_his_hand_holds_his_weapon_and_shield_again_before_anything_else(int level)
    {
        var (rig, hands) = Swordsman(level, h =>
        {
            h.Give(HandItem.AcademyDirk);
            h.Give(HandItem.RoundShield);
            h.Wear(HandItem.TrainingWand);
        });

        var (handler, status) = Handled(rig);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(DeathRearm.Pack, handler.Rearm);
        Assert.Equal("Academy Dirk + Round Shield", hands.Hands);
        Assert.Equal(["pack:Training Wand", "wield:Academy Dirk", "wield:Round Shield"], hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal) && !o.StartsWith("mode:", StringComparison.Ordinal)));
        Assert.True(handler.GearBack);
        Assert.Contains("gear=wielded", handler.WornFields, StringComparison.Ordinal);
        Assert.Equal(DeathCorpse.NoneNeeded, handler.Corpse); // ACE drops no item at level 10 or less (Player_Death.cs 652 @95ef426d): no walk to an empty corpse
        Assert.Equal(0, rig.Shops.Buys);
        CastNothing(rig, handler, hands);
    }

    [Fact]
    public void A_swordsman_keeps_what_is_in_his_hands_through_a_death_under_level_35()
    {
        var (rig, hands) = Swordsman(5, h =>
        {
            h.Wear(HandItem.AcademyDirk);
            h.Wear(HandItem.RoundShield);
            h.Give(HandItem.TrainingWand);
        });

        var (handler, status) = Handled(rig);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(DeathRearm.None, handler.Rearm);
        Assert.Equal("Academy Dirk + Round Shield", hands.Hands);
        Assert.DoesNotContain(hands.Ops, o => o.StartsWith("wield:", StringComparison.Ordinal) || o.StartsWith("pack:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_weapon_and_a_shield_lost_with_the_corpse_go_back_into_the_hands_when_it_gives_them_back()
    {
        uint weapon = 0, shield = 0;
        var (rig, hands) = Swordsman(40, h =>
        {
            weapon = h.Wear(HandItem.TrainingDirk);
            shield = h.Wear(HandItem.RoundShield);
            h.Give(HandItem.TrainingWand);
        });
        rig.Drops.AddRange([weapon, shield]);

        var (handler, status) = Handled(rig);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(DeathRearm.Corpse, handler.Rearm);
        Assert.Contains(rig.Log.Entries, e => e.Message.StartsWith("handler: rearm=corpse: the hands hold nothing: weapon: no one-handed weapon of skill 44 is held", StringComparison.Ordinal));
        Assert.Equal(DeathCorpse.Yes, handler.Corpse);
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
        Assert.True(handler.GearBack);
        CastNothing(rig, handler, hands); // neither the rebuff nor the item lines after the take-back
    }

    [Fact]
    public void A_weapon_the_corpse_did_not_give_back_fails_the_handler_by_the_piece_and_the_reason()
    {
        uint weapon = 0;
        var (rig, hands) = Swordsman(40, h =>
        {
            weapon = h.Wear(HandItem.TrainingDirk);
            h.Wear(HandItem.RoundShield);
        });
        rig.Drops.Add(weapon);
        rig.CorpseGone = true;

        var (handler, status) = Handled(rig);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal(DeathRearm.Failed, handler.Rearm);
        Assert.StartsWith("rearm: rearm=failed: after the corpse trip the hands hold 'Round Shield': weapon: no one-handed weapon of skill 44 is held", handler.Failure, StringComparison.Ordinal);
        Assert.Equal("Round Shield", hands.Hands);
    }

    [Fact]
    public void A_weapon_he_holds_and_the_server_refuses_fails_the_handler_by_name_and_a_refused_shield_does_not()
    {
        var (rig, hands) = Swordsman(5, h =>
        {
            h.Give(HandItem.AcademyDirk);
            h.Give(HandItem.RoundShield);
        });
        hands.Refuses.Add("Academy Dirk");
        var (handler, status) = Handled(rig);
        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal(DeathRearm.Failed, handler.Rearm);
        Assert.Contains("'Academy Dirk'", handler.Failure, StringComparison.Ordinal);
        Assert.Contains("was not put on", handler.Failure, StringComparison.Ordinal);

        (rig, hands) = Swordsman(5, h =>
        {
            h.Give(HandItem.AcademyDirk);
            h.Give(HandItem.RoundShield);
        });
        hands.Refuses.Add("Round Shield");
        (handler, status) = Handled(rig);
        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal("Academy Dirk", hands.Hands);
        Assert.Contains(rig.Log.Entries, e => e.Severity == LogSeverity.Warning && e.Message.StartsWith("handler: rearm: a piece is missing from the hands: shield: ", StringComparison.Ordinal) && e.Message.Contains("'Round Shield'", StringComparison.Ordinal));
    }
}
