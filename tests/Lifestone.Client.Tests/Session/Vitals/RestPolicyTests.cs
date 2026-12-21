using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// Her rest to recharge (<see cref="RestPolicy"/>, docs/session.md section 108): the keeper fills stamina only to the next leg's need, one full jump at her load; under level 36 with Mana Conversion untrained
/// she lies down for a need nothing of hers fills, and from level 36, or with Mana Conversion trained, she goes on. The rig's load is 0, so the need is ceil(0.5 x 8 + 2) = 6
/// (<c>MovementSystem.JumpStaminaCost</c>; at the jump's load limit of 2 it is 22).
/// </summary>
public sealed class RestPolicyTests
{
    private const string LieKey = "0x41000014 down";

    /// <summary>The live state of run-fresh/one-window.log 20:49:18 UTC after the press: stamina 34 of 161, mana 125 of 166, no Revitalize Self, no Stamina Potion.</summary>
    private static C2VitalsRig Live(uint stamina, int level, ushort manaConversionRanks = 0, uint staminaPotions = 0, uint[]? spells = null)
    {
        var rig = new C2VitalsRig(new C2Character
        {
            Level = level,
            ManaConversionRanks = manaConversionRanks,
            StaminaPotions = staminaPotions,
            Spells = spells ?? [],
            Stamina = stamina,
            MaxStamina = 161,
            Mana = 125,
            MaxMana = 166,
        });
        rig.R.H.State.Self.Name = MageTemplate.ClimberName;
        rig.R.H.State.Policy = Policies.Climber();
        return rig;
    }

    /// <summary>The survival layer's travel wait asks the keeper for its back lines: health 80%, stamina 40%, mana 60% (<c>ladder/war-mage.json</c> survival).</summary>
    private static VitalsNeeds TravelWait => new(80, 40, 60);

    [Fact]
    public void The_live_travel_wait_takes_no_rest_for_stamina_the_leg_does_not_need()
    {
        var rig = Live(34, 10);

        rig.Keeper.NeedsFor(TravelWait);
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd(60));

        Assert.Equal(0, rig.Keeper.Rests);
        Assert.DoesNotContain(LieKey, rig.Spy.Calls);
        Assert.Equal(6u, RestPolicy.StaminaNeed(rig.R.H.State));
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("stamina 6 (the next leg's need)", StringComparison.Ordinal));
    }

    [Fact]
    public void Under_level_36_without_Mana_Conversion_she_lies_down_and_rests_only_to_the_need()
    {
        var rig = Live(3, 10);

        rig.Keeper.NeedsFor(TravelWait);
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd(120));

        Assert.Equal(1, rig.Keeper.Rests);
        Assert.Contains(LieKey, rig.Spy.Calls);
        Assert.False(rig.Keeper.PostureDown); // she stood up before the pass ended
        Assert.InRange(rig.Stamina, 6u, 15u); // to the need of 6, not a bar of 80%
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("vitals: rest for stamina at stamina 2% (the next leg's need 6", StringComparison.Ordinal) && l.Contains("posture lie", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(36, 0)] // the owner's level
    [InlineData(10, 10)] // Mana Conversion trained
    public void From_level_36_or_with_Mana_Conversion_and_no_means_she_goes_on(int level, ushort manaConversionRanks)
    {
        var rig = Live(3, level, manaConversionRanks);

        rig.Keeper.NeedsFor(TravelWait);
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd(60));

        Assert.Equal(0, rig.Keeper.Rests);
        Assert.DoesNotContain(LieKey, rig.Spy.Calls);
        Assert.Equal("stamina 3 of 161, under 6", rig.Keeper.WentOn);
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("vitals: no Stamina Potion or Revitalize Self at stamina 2%", StringComparison.Ordinal) && l.Contains("she goes on", StringComparison.Ordinal));
    }

    [Fact]
    public void A_stamina_means_she_holds_fills_a_real_need_without_a_rest()
    {
        var drink = Live(3, 36, staminaPotions: 2);
        drink.Keeper.NeedsFor(TravelWait);
        Assert.Equal(VitalsKeeperState.Ready, drink.RunToEnd(60));
        Assert.Equal(1, drink.Keeper.StaminaPotions);
        Assert.Equal(0, drink.Keeper.Rests);

        var spell = Live(3, 10, spells: [1177, 1178]);
        spell.Keeper.NeedsFor(TravelWait);
        Assert.Equal(VitalsKeeperState.Ready, spell.RunToEnd(60));
        Assert.Equal(1, spell.Keeper.Revitalizes);
        Assert.Equal(0, spell.Keeper.Rests);
    }

    [Fact]
    public void A_transfer_that_needs_a_forbidden_stamina_rest_reports_the_decline()
    {
        var rig = new C2VitalsRig(new C2Character
        {
            Level = 45, Stamina = 12, MaxStamina = 326, Mana = 78, MaxMana = 339, Spells = [1676, 1677],
        });
        rig.R.H.State.Self.Name = MageTemplate.ClimberName;
        rig.R.H.State.Policy = Policies.Climber();
        rig.Keeper.NeedsFor(new VitalsNeeds(MinManaPercent: 60));
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd(60));
        Assert.True(rig.Keeper.TransferRestDeclined);
        Assert.Equal(0, rig.Keeper.Rests);
        rig.Keeper.NeedsFor(new VitalsNeeds());
        Assert.False(rig.Keeper.TransferRestDeclined);
    }

    [Fact]
    public void Every_other_character_keeps_its_percent_lines_and_named_posture()
    {
        var rig = new C2VitalsRig(new C2Character { Level = 10, Stamina = 40 });
        rig.R.H.State.Self.Name = "BSD Mage";

        rig.Keeper.NeedsFor(new VitalsNeeds());
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd());

        Assert.DoesNotContain(LieKey, rig.Spy.Calls);
        Assert.True(rig.Stamina >= 160, "on to 80% of 200: " + rig.Stamina);
    }

    [Theory]
    [InlineData(10, (ushort)0, true)] // under 36, no Mana Conversion: she lies down
    [InlineData(36, (ushort)0, false)]
    [InlineData(10, (ushort)10, false)]
    public void A_rest_outside_the_keeper_lies_down_only_where_the_policy_says_and_stands_before_the_next_action(int level, ushort manaConversionRanks, bool lies)
    {
        var rig = Live(100, level, manaConversionRanks);
        var pose = new RestPose(rig.R.H.Log, "test", "rest:");
        pose.Begin();

        for (var i = 0; i < 40; i++)
        {
            pose.Step(rig.R.H.State, rig.Session.Actions, rig.Now, quiet: true);
            rig.Frame();
        }

        Assert.Equal(lies, pose.Down);
        Assert.Equal(lies, rig.Spy.Calls.Contains(LieKey));
        for (var i = 0; i < 20 && pose.StandFirst(rig.Session.Actions, rig.Now); i++)
        {
            rig.Frame();
        }

        Assert.False(pose.Down);
        Assert.Equal(lies, rig.Spy.Calls.Contains("0x41000003 down")); // the stop key, only after a lie-down
    }

    [Fact]
    public void A_rest_with_something_in_sight_stays_on_her_feet()
    {
        var rig = Live(100, 10);
        var pose = new RestPose(rig.R.H.Log, "test", "rest:");
        pose.Begin();
        for (var i = 0; i < 20; i++)
        {
            pose.Step(rig.R.H.State, rig.Session.Actions, rig.Now, quiet: false);
            rig.Frame();
        }

        Assert.False(pose.Down);
        Assert.Empty(rig.Spy.Calls);
    }

    [Theory]
    [InlineData(true, RechargeMove.Rest)]
    [InlineData(false, RechargeMove.GoOn)]
    public void The_door_recharge_rests_for_what_nothing_fills_only_where_she_may_lie_down(bool mayRest, RechargeMove move)
    {
        var stamina = new RechargeFacts { Mana = 100, ManaMax = 100, ManaTarget = 100, Stamina = 3, StaminaMax = 161, StaminaTarget = 6, RevitalizeIndex = -1, MayRest = mayRest };
        var mana = stamina with { Mana = 10, Stamina = 161, StaminaTarget = 0 };

        Assert.Equal(move, RechargeRule.Decide(in stamina).Move);
        Assert.Equal(move, RechargeRule.Decide(in mana).Move);
    }

    [Theory]
    [InlineData(34, (ushort)0, false)]
    [InlineData(35, (ushort)0, true)] // a level early, so a town visit buys it before 36
    [InlineData(10, (ushort)10, true)] // Mana Conversion trained
    public void Revitalize_Self_is_owed_to_the_learn_plan_before_she_may_no_longer_lie_down(int level, ushort manaConversionRanks, bool owed)
    {
        var rig = Live(100, level, manaConversionRanks);

        Assert.Equal(owed, ScrivenerLearnPlan.RevitalizeOwed(rig.R.H.State.Self.Qualities, out var why));
        Assert.Equal(owed, why.Length > 0);
    }

    [Fact]
    public void Going_on_without_Revitalize_Self_at_36_marks_it_missing_for_the_learn_pick_and_never_stops()
    {
        var rig = Live(3, 36);
        Assert.False(rig.Keeper.RevitalizeMissing);

        rig.Keeper.NeedsFor(TravelWait);
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd(60));
        Assert.True(rig.Keeper.RevitalizeMissing);
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("asked for that scroll alone", StringComparison.Ordinal));
    }

    [Fact]
    public void A_leg_of_three_jumps_needs_three_times_one_jumps_stamina_and_the_keeper_rests_to_it()
    {
        var rig = Live(10, 10);
        Assert.Equal(6u, RestPolicy.StaminaNeed(rig.R.H.State, 1)); // ACE MovementSystem.JumpStaminaCost at no load: ceil(0.5 x 8 + 2)
        Assert.Equal(18u, RestPolicy.StaminaNeed(rig.R.H.State, 3)); // HandleActionJump takes the cost once per jump
        Assert.Equal(6u, RestPolicy.StaminaNeed(rig.R.H.State, 0));

        rig.Keeper.NeedsFor(TravelWait with { LegJumps = 3 });
        Assert.Equal(VitalsKeeperState.Ready, rig.RunToEnd(120));

        Assert.Equal(1, rig.Keeper.Rests);
        Assert.InRange(rig.Stamina, 18u, 30u);
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("3 full jumps", StringComparison.Ordinal));
    }

    [Fact]
    public void The_rest_and_the_go_on_read_as_a_players_words()
    {
        string[] lines = [AutopilotPlain.RestsFor("stamina", lying: true), AutopilotPlain.RestsFor("mana", lying: false), AutopilotPlain.GoesOnTired(34, 161)];

        Assert.All(lines, l => Assert.Null(AutopilotPlain.Jargon(l)));
        Assert.Equal("Low on stamina with nothing to restore it: lying down to rest, only until she has enough to go on.", lines[0]);
        Assert.Equal("Low on stamina (34 of 161) with nothing to restore it: going on without a rest.", lines[2]);
    }
}
