using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Contracts;
using Lifestone.Client.Tests.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>A swordsman's hands after a death: his weapon and shield by <see cref="HandsRun"/>, at the respawn and again after the corpse's things came back.</summary>
public sealed partial class DeathHandlerTests
{
    /// <summary>The swordsman on foot beside Holtburg at <paramref name="level"/>, with his own sheet, no kit and nothing held; <paramref name="hold"/> gives him his things.</summary>
    private static (HandlerRig Rig, HandsServer Hands) Swordsman(int level, Action<HandsServer> hold, bool ownBuffs = true, Func<HuntingGround, HuntingGround>? alter = null)
    {
        var rig = new HandlerRig("holtburg-outskirts", spare: false, alter: alter, kitless: true, level: level);
        rig.R.H.State.Policy = Policies.Swordsman(ownBuffs);
        rig.R.H.Describe(SwordsmanSheet.Description(level));
        var hands = new HandsServer(rig.R);
        rig.Hands = hands;
        rig.Drops.Clear();
        hold(hands);
        rig.R.CombatModeIs(CombatModes.NonCombat);
        rig.Worn.Snapshot(rig.R.H.State);
        return (rig, hands);
    }

    /// <summary>With his own buffs turned off in his settings: no rebuff of his own before the trip or after it, and the magic mode is never asked.</summary>
    private static void CastNothing(HandlerRig rig, DeathHandler handler, HandsServer hands)
    {
        Assert.Equal((DeathLegVerdict.RebuffedSkipped, DeathLegVerdict.RebuffedSkipped, 0), (handler.Rebuffed, handler.RebuffedPretrip, handler.Relines));
        Assert.Single(rig.Log.Entries, e => e.Message.StartsWith("handler: no buff pass of its own: the settings file says own_buffs = off: ", StringComparison.Ordinal));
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
        }, ownBuffs: false);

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
        }, ownBuffs: false);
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

    /// <summary>
    /// His own pass after a death knows what the creatures of his ground deal: where they only bludgeon, a bane against anything else is not cast, and the log says so. His mana does not pay for the lines that are due on the shield: he
    /// goes on without them, and the log names them.
    /// </summary>
    [Fact]
    public void After_a_death_his_pass_leaves_the_banes_his_ground_has_no_use_for_and_names_what_waits()
    {
        var shield = 0u;
        var (rig, hands) = Swordsman(5, h =>
        {
            shield = h.Give(SwordsmanSheet.Shield);
            foreach (var item in new[] { HandItem.AcademyDirk, HandItem.TrainingWand, SwordsmanSheet.FociOfArtifice, SwordsmanSheet.PrismaticTapers, SwordsmanSheet.LeadScarabs })
            {
                h.Give(item);
            }
        }, alter: g => g with { Targets = GroundCatalog.Get("tusker-cave").Targets });
        rig.View.Actions.Identify(shield);
        rig.Settle();
        ArmourBuffLedger.For(rig.R.H.State).MarkSeeded();
        foreach (var (id, spell) in ScriptedCaster.BuildTable([.. CharacterRole.Fighter.Buffs.Lines]))
        {
            rig.Caster.Table[id] = spell;
            rig.R.H.State.Self.Spellbook.Learn(id);
        }

        var (_, status) = Handled(rig);

        Assert.Equal((ScenarioStatus.Succeeded, "Academy Dirk + Round Shield"), (status, hands.Hands));
        Assert.Contains(rig.Log.Entries, e => e.Message.EndsWith(" takes nothing off a blow of the ground's damage types 0x4: not due", StringComparison.Ordinal));
        Assert.Contains(rig.Log.Entries, e => e.Message.Contains("(buffs=not-now; missed: Impenetrability on the shield:not-now, Bludgeon Bane on the shield:not-now)", StringComparison.Ordinal));
    }

    /// <summary>With the bot's stop on he is at the bot before the heal, the trip and any fight of the order; with it off the order goes on without.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_a_death_he_goes_to_the_buff_bot_before_anything_else_when_the_stop_is_on(bool bot)
    {
        uint kit = 0;
        var (rig, _) = Swordsman(14, h =>
        {
            h.Wear(HandItem.AcademyDirk);
            h.Wear(HandItem.RoundShield);
            kit = h.Give(SwordsmanSheet.HealingKit);
        });
        rig.Drops.Add(kit);
        rig.Die();
        rig.Settle();
        rig.Facts.ObservedDeath = rig.Tally;
        rig.Facts.BuffBotOn = () => bot;
        var journey = new JourneyContext { Character = "Hazzard", Account = "test", Log = rig.Log, Travel = rig.Travel, Spells = rig.Caster.Table, Facts = rig.Facts, Dungeon = rig.Ground };
        var options = new DeathOptions { StartAt = DeathStages.Death, LeaveOnFailure = false, Fight = true, Travel = rig.Travel, Facts = rig.Facts, Journey = journey };
        using var scenario = new DeathScenario(rig.Kit, rig.Caster.Table, options, rig.Walk, rig.Log, endSession: false, stages: DeathStages.Death | DeathStages.Rebuff | DeathStages.Corpse | DeathStages.Fight, fightFactory: rig.LegFactory, fight: new FightOptions { Kills = 4, Ground = rig.Ground.Key });

        var status = ScenarioStatus.Running;
        for (var i = 0; i < 8000 && status == ScenarioStatus.Running; i++)
        {
            rig.Frame(null, ref status);
            status = scenario.Step(rig.View, rig.Now);
        }

        int At(string start) => rig.Log.Entries.ToList().FindIndex(e => e.Message.StartsWith(start, StringComparison.Ordinal));
        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(DeathCorpse.Yes, scenario.Handler!.Corpse);
        var visit = At("death: the buff bot before the rebuff: ");
        Assert.Equal(bot, visit >= 0);
        Assert.Equal(bot, At("death: the buff bot's stop ") >= 0); // no bot stands in this world: the stop fails by name, and the order goes on
        Assert.InRange(At("handler: top-up: done"), Math.Max(visit, At("death: the buff bot's stop ")) + 1, At("handler: opened the corpse ") - 1);
        Assert.DoesNotContain(FightStages.Buffs, rig.InnerStages);
    }

    [Fact]
    public void Before_the_trip_to_his_corpse_he_heals_himself_with_the_kit_he_kept()
    {
        var (rig, _) = Swordsman(14, h =>
        {
            h.Wear(HandItem.AcademyDirk);
            h.Wear(HandItem.RoundShield);
        });
        rig.CoinDrop = 2_000; // enough for the trip
        rig.Die();
        rig.Settle();
        Assert.True(rig.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var max));
        Assert.True(health < max);
        var pack = new FieldHealRig(health, max, world: rig.R).Holds(FieldHealRig.Kit, "Plentiful Healing Kit", true, 100, 9, 1.6);
        pack.Pack();
        var handler = Begun(rig);
        var status = ScenarioStatus.Running;
        for (var i = 0; i < 4000 && status == ScenarioStatus.Running; i++)
        {
            rig.Frame(handler, ref status);
            pack.Pump();
        }

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.NotEmpty(pack.Used);
        Assert.Equal(max, pack.Health);
        Assert.Contains(rig.Log.Entries, e => e.Message.StartsWith("handler: top-up: done", StringComparison.Ordinal) && e.Message.Contains("health 100%", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.R.H.Net.Sends, x => x.Kind is FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell);
    }

    /// <summary>
    /// A wait for a turn at the bot (<see cref="BuffBotTurn.MostSeconds"/>, 4,500 s) can outlast a corpse, which ACE lets rot after max(3600, level x 300) seconds (Corpse.cs RecalculateDecayTime @95ef426d). So the wait after a death ends in
    /// time for the trip (<see cref="VitaeBurn.RotMarginSeconds"/> before that). An item drops from level 11 on and half the coin from level 6 on (Player_Death.cs 652 and 682). With no item gone and less coin than a trip is made for,
    /// nothing presses.
    /// </summary>
    [Theory]
    [InlineData(6, 0, false, null)]
    [InlineData(6, 1_999, false, null)]
    [InlineData(6, 2_000, false, 1800.0)]
    [InlineData(12, 0, true, 1800.0)]
    [InlineData(14, 0, true, 2400.0)]
    public void A_wait_for_his_turn_at_the_bot_after_a_death_ends_in_time_to_fetch_the_corpse(int level, int coin, bool item, double? seconds)
    {
        uint kit = 0;
        var (rig, hands) = Swordsman(level, h =>
        {
            h.Wear(HandItem.AcademyDirk);
            h.Wear(HandItem.RoundShield);
            kit = h.Give(SwordsmanSheet.HealingKit);
        });
        rig.CoinDrop = coin;
        if (item)
        {
            rig.Drops.Add(kit);
        }

        rig.Die();
        rig.Settle();
        rig.Facts.ObservedDeath = rig.Tally;
        rig.Facts.BuffBotOn = () => true;
        rig.Facts.BuffBotTurn = new BuffBotTurn("cache/x/turn", () => null, () => DateTime.UnixEpoch);
        var journey = new JourneyContext { Character = "Hazzard", Account = "test", Log = rig.Log, Travel = rig.Travel, Spells = rig.Caster.Table, Facts = rig.Facts, Dungeon = rig.Ground };
        var options = new DeathOptions { StartAt = DeathStages.Death, LeaveOnFailure = false, Fight = false, Travel = rig.Travel, Facts = rig.Facts, Journey = journey };
        using var scenario = new DeathScenario(rig.Kit, rig.Caster.Table, options, rig.Walk, rig.Log, endSession: false, stages: DeathStages.Death | DeathStages.Rebuff | DeathStages.Corpse, fightFactory: rig.LegFactory, fight: new FightOptions { Kills = 4, Ground = rig.Ground.Key });

        var status = ScenarioStatus.Running;
        for (var i = 0; i < 8000 && status == ScenarioStatus.Running; i++)
        {
            rig.Frame(null, ref status);
            status = scenario.Step(rig.View, rig.Now);
        }

        Assert.Equal(seconds is null ? double.PositiveInfinity : VitaeBurn.FetchBy(scenario.Handler!.Facts.DiedAt, level), scenario.BotVisit(rig.View, rig.Facts).TurnBy);
        rig.Facts.BuffBotTurn = null;
        Assert.Equal(double.PositiveInfinity, scenario.BotVisit(rig.View, rig.Facts).TurnBy); // a run with no turn file has nothing to bound

        var told = rig.Log.Entries.Select(e => e.Message).Where(m => m.StartsWith("death: a wait for the turn at the buff bot ends in ", StringComparison.Ordinal)).ToList();
        if (seconds is not { } most)
        {
            Assert.Empty(told);
            Assert.Contains(rig.Log.Entries, e => e.Message.StartsWith("death: the buff bot before the rebuff: ", StringComparison.Ordinal));
            return;
        }

        Assert.NotEmpty(told); // no bot stands in view here, so the visit is tried again: each try reads the time anew
        Assert.InRange(int.Parse(told[0].Split("ends in ")[1].Split(' ')[0], CultureInfo.InvariantCulture), most - 120, most);
    }
}
