using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Vitals;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 7 AB: the rest before the next pull, scripted on the real Burrow profile (the data's floors: mana 60%, health 70%, until 90%, 24 m): she waits on her feet in peace where she stands before the pick and before any walk, an attacker's first hit
/// or a creature in sight ends the wait and the fight goes on (M5 D88), the rest is bounded, logged with its before and after, and reaches <c>rest_s=</c>; a ground without the fields never rests. M6 7 AD: a character who knows the dance rests by it:
/// she waits for stamina, presses once, waits again, and with no Mana Conversion the fight presses before the bolt that would leave none. She never sits or lies down to recharge (the owner, 2026-11-23): no test here sees a posture key
/// (<see cref="NoPosture"/>) but the one of a mage who may lie down (<see cref="RestPolicy.MayLieDown"/>); the wait's own signal is <see cref="FightScenario.PullRestWaiting"/> and its line.
/// </summary>
public sealed class FightPullRestTests
{
    private const uint Burrow = 0x57480210;
    private const uint FemaleTusker = 236;
    private const float PlayerX = 100;

    /// <summary>M6 7 AR gave the Burrow the owner's full bar; these tests read its floors under the bar's absence, the bar has its own (RechargeRulesTests).</summary>
    private static HuntingGround NoFullBar(string key)
    {
        var ground = GroundCatalog.Get(key);
        return key == "tusker-burrow" ? ground with { PullRest = ground.PullRest! with { FullPercent = 0 } } : ground;
    }

    private static (FightManaTests.Rig Rig, C2VitalsRig.PostureSpy Spy) Rig(uint mana = 50, bool knowsDance = false, string ground = "tusker-burrow", uint manaPotions = 0, bool potionRule = true, int potionStamina = 0, bool knowsHeal = false, int staminaFull = 0, bool knowsRevitalize = true, IReadOnlyList<uint>? alsoKnown = null, GroundPullRest? pullRule = null)
    {
        var rested = NoFullBar(ground);
        rested = rested.PullRest is null ? rested
            : pullRule is not null ? rested with { PullRest = pullRule } // M6 rest dance: a test's own rule (the policy's of run 15)
            : rested;
        var r = new FightManaTests.Rig(mana: mana, stamina: 100, manaPotions: manaPotions, knowsDance: knowsDance, knowsDrain: knowsHeal, knowsRevitalize: knowsRevitalize, alsoKnown: alsoKnown, fight: new FightOptions { Ground = ground, GroundForTest = rested, Kills = 1, TargetMargin = 5, StaminaFullPercent = staminaFull, Seconds = 3600 })
        {
            TuskerWcid = ground == "tusker-burrow" ? FemaleTusker : 1628,
        };
        if (ground == "tusker-burrow")
        {
            (r.TuskerCell, r.PlayerCell) = (Burrow, Burrow);
            r.R.H.R.Reducer.OnUpdatePosition(r.R.H.R.Context, ReducerHarness.Move(ActionHarness.Amy, 1, 3, 2, 1, cell: Burrow, x: PlayerX));
            r.R.H.Unhide(stateStamp: 5);
        }

        r.Caster.ManaRegenPerSecond = 5;
        if (!potionRule)
        {
            r.R.H.State.Self.Qualities.Ints[Lifestone.Client.Session.Contracts.PlayerQualities.LevelProperty] = Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultPotionsMaxLevel + 1; // over the max level: none carried
        }

        var spy = new C2VitalsRig.PostureSpy();
        r.R.Api.Move.Bind(spy, false);
        return (r, spy);
    }

    private static uint MaxMana(FightManaTests.Rig r)
    {
        r.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max);
        return max;
    }

    private static int Lines(FightManaTests.Rig r, string text) => r.Log.Lines.Count(l => l.Contains(text, StringComparison.Ordinal));

    /// <summary>The wait's line, one for each stretch of it.</summary>
    private const string Waiting = "rest: waiting on her feet in peace";

    /// <summary>The postures ACE gives a stance factor (<c>GetStanceMod</c>, <c>Creature_Vitals.cs:229-234</c> @95ef426d): Crouch 0x41000012, Sitting 0x41000013, Sleeping 0x41000014 (ACE <c>MotionCommand.cs</c>).</summary>
    private static readonly uint[] PostureCommands = [0x41000012, 0x41000013, VitalsKeeper.LieCommand];

    /// <summary>No crouch, sit or lie command was ever sent, pressed or released, and none is held.</summary>
    internal static void NoPosture(C2VitalsRig.PostureSpy spy)
    {
        Assert.Equal(0u, spy.Posture);
        foreach (var command in PostureCommands)
        {
            var key = FormattableString.Invariant($"0x{command:X8} ");
            Assert.DoesNotContain(spy.Calls, c => c.StartsWith(key, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Under_the_floor_she_waits_standing_before_the_pick_and_takes_the_magic_mode_at_the_target_then_the_bolt()
    {
        var (r, spy) = Rig(mana: 50);
        r.AddTusker(y: 48); // 28 m off: in the bolt's 30 m, over the 24 m of sight
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        Assert.True(scenario.PullRestWaiting);
        Assert.Equal(1, Lines(r, Waiting));
        Assert.Equal((int)CombatMode.NonCombat, r.Caster.ModesSent[^1]);
        Assert.Empty(r.BoltAnswers); // the rest comes before the pick
        Assert.Equal(1, Lines(r, "rest: begins before the next pull: mana "));

        var target = (uint)Math.Ceiling(MaxMana(r) * 0.9);
        r.Run(scenario, 300, 0.1, () => r.BoltAnswers.Any());

        Assert.Contains(r.BoltAnswers, _ => true);
        NoPosture(spy);
        Assert.DoesNotContain("0x41000003 down", spy.Calls); // no stop key: she never went down
        Assert.Equal(1, Lines(r, "rest: stretch: standing in peace"));
        Assert.Equal((int)CombatMode.Magic, r.Caster.ModesSent[^1]);
        var line = Assert.Single(r.Log.Lines, l => l.Contains("rest: mana ", StringComparison.Ordinal));
        Assert.Contains("ended: the vitals are back", line, StringComparison.Ordinal);
        Assert.True(r.Mana + 60 >= target, $"the bolt came after the rest: {r.Mana} of {target}");
        Assert.Equal(1, scenario.PullRests);
        Assert.Equal(0, scenario.PullRestsCut);
        Assert.InRange(scenario.PullRestSeconds, (target - 60) / 5.5, (target - 50) / 4.5 + 5);
        Assert.Contains(" rest_s=", scenario.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void M6_14_under_the_health_floor_with_ample_mana_she_heals_herself_before_the_pull_and_does_not_wait()
    {
        // Live 2026-11-12, the Cave: 37 of her 46 rests before a pull were for health under 70%, about 39 s each lain down, with the mana near full.
        var (r, spy) = Rig(mana: 100_000, knowsHeal: true);
        var max = MaxMana(r);
        r.Caster.SetHealth(110); // of 170: under the floor (70%, 119) and over the emergency.s line (60%, 102), which is a drain.s
        r.AddTusker(y: 48); // 28 m off: in the bolt's 30 m, over the 24 m of sight
        var scenario = r.Scenario();

        r.Run(scenario, 120, 0.1, () => r.BoltAnswers.Any());

        var said = string.Join(" | ", r.Log.Lines.Where(l => l.Contains("rest", StringComparison.Ordinal) || l.Contains("health", StringComparison.Ordinal)).Select(l => l.Length > 220 ? l[..220] : l));
        Assert.True(Lines(r, "in place of a rest: health 110 of 170 is under 70%") == 1, $"max mana {max}, mana {r.Mana}: {said}");
        Assert.True(scenario.PullHeals >= 1 && scenario.PullHeals <= FightScenario.MaxPullHeals, said);
        Assert.Equal(0, Lines(r, "rest: begins before the next pull: health"));
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
        Assert.Contains(r.BoltAnswers, _ => true); // then the pull
    }

    [Fact]
    public void With_too_little_mana_for_the_heal_itself_she_rests_and_says_why_once()
    {
        var (r, spy) = Rig(mana: 1, knowsHeal: true);
        r.Caster.SetHealth(110);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();

        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        Assert.True(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(0, scenario.PullHeals);
        Assert.Equal(1, Lines(r, "rest: no "));
        Assert.Equal(1, Lines(r, " does not pay it ("));
        Assert.Equal(1, Lines(r, "the rest as before (m6-pull-heal)"));
    }

    [Fact]
    public void With_low_mana_she_rests_before_she_walks()
    {
        var (r, spy) = Rig(mana: 50);
        var walk = new FightManaTests.Walk();
        var scenario = r.Scenario(walk);
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        Assert.True(scenario.PullRestWaiting);
        Assert.Equal(0, walk.Legs); // no target in range: the leg waits for the rest
        Assert.Equal(1, scenario.PullRests);
        r.Run(scenario, 300, 0.1, () => walk.Legs > 0);
        Assert.True(walk.Legs > 0, "the walk follows the rest");
        NoPosture(spy);
    }

    [Fact]
    public void With_the_potion_rule_on_and_no_Mana_Potion_held_she_rests_and_logs_no_warning_and_no_potion_line()
    {
        // The owner, 2026-12-14: no ground from level 15 on stocks the Mana Potion, so a pull rest with none held is the ordinary case.
        var (r, spy) = Rig(mana: 50, manaPotions: 0, potionRule: true);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        Assert.True(scenario.PullRestWaiting);
        Assert.Equal(1, scenario.PullRests);
        Assert.Equal(0, scenario.PullRestPotions);
        Assert.Equal(0, Lines(r, "rest: potion:"));
        Assert.DoesNotContain(r.Log.Entries, e => e.Severity >= Lifestone.Client.Diagnostics.LogSeverity.Warning);
        NoPosture(spy);
    }

    [Fact]
    public void The_first_hit_ends_the_wait_and_she_fights_back_no_new_rest_until_the_kill()
    {
        var (r, spy) = Rig(mana: 50);
        r.Caster.ManaRegenPerSecond = 1;
        var attacker = r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);
        Assert.Empty(r.BoltAnswers);

        r.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker Slave", 4, 0.1, 8, 4, false, 0));
        r.Run(scenario, 10, 0.1, () => r.BoltAnswers.Any());

        Assert.False(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(1, scenario.PullRestsCut);
        Assert.Equal(1, Lines(r, "rest: cut after"));
        Assert.Contains(r.Log.Lines, l => l.Contains("ended: an attack came", StringComparison.Ordinal));
        Assert.Contains(r.BoltAnswers, _ => true);
        Assert.Equal(1, scenario.PullRests); // the attacker first: the fight goes on, no loop
        Assert.True(attacker != 0);
    }

    [Fact]
    public void An_evaded_swing_ends_the_wait_too()
    {
        var (r, spy) = Rig(mana: 50);
        r.Caster.ManaRegenPerSecond = 1;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);

        r.R.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, "Tusker Slave"));
        r.Run(scenario, 2, 0.1, () => !scenario.PullRestWaiting);

        Assert.False(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(1, scenario.PullRestsCut);
    }

    [Fact]
    public void A_creature_coming_into_sight_ends_the_wait()
    {
        var (r, spy) = Rig(mana: 50);
        r.Caster.ManaRegenPerSecond = 1;
        var tusker = r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);

        r.MoveTusker(tusker, y: 30); // 10 m away
        r.Run(scenario, 2, 0.1, () => !scenario.PullRestWaiting);

        Assert.False(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(1, scenario.PullRestsCut);
        Assert.Equal(1, Lines(r, "is in sight 1"));
    }

    /// <summary>One who rests lying down gets up in more steps than one, and what is in sight is looked for less often: between two looks she lies down again. The log says so once.</summary>
    [Fact]
    public void A_cut_that_lapses_before_she_is_on_her_feet_is_said_once()
    {
        var (r, _) = Rig(mana: 50);
        r.R.H.State.Policy = Policies.Climber();
        r.R.H.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = RestPolicy.LieDownUnderLevel - 1;
        r.R.H.State.Self.Qualities.Skills.Remove(MageTemplate.ManaConversion);
        r.Caster.ManaRegenPerSecond = 0;
        SwordsmanPullRestTests.HasABody(r);
        var tusker = r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        r.Run(scenario, 3, 0.1);
        Assert.Equal((1, 0), (Lines(r, "rest: lying down (0x"), Lines(r, "TODO(rest-cut-held)")));

        r.MoveTusker(tusker, y: 40); // 20 m off
        r.Run(scenario, 5, 0.1);

        Assert.True(Lines(r, "rest: lying down (0x") > 2, string.Join('\n', r.Log.Lines));
        Assert.Equal(1, Lines(r, "rest: TODO(rest-cut-held): "));
    }

    [Fact]
    public void A_creature_in_sight_refuses_the_rest_and_the_fight_goes_on()
    {
        var (r, spy) = Rig(mana: 50);
        r.AddTusker(y: 30); // 10 m away, a clear line
        var scenario = r.Scenario();
        r.Run(scenario, 10, 0.1, () => r.BoltAnswers.Any());

        Assert.Contains(r.BoltAnswers, _ => true);
        Assert.Equal(0, scenario.PullRests);
        Assert.Equal(1, scenario.PullRestsRefused);
        Assert.Equal(1, Lines(r, "rest: refused: mana "));
        Assert.Equal(0, Lines(r, Waiting));
        NoPosture(spy);
    }

    [Fact]
    public void A_rest_that_gains_nothing_ends_at_its_bound_and_stays_aside()
    {
        var (r, spy) = Rig(mana: 50);
        r.Caster.ManaRegenPerSecond = 0;
        var walk = new FightManaTests.Walk();
        var scenario = r.Scenario(walk);
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);
        r.Run(scenario, PullRestRule.CapSeconds + 10, 1, () => !scenario.PullRestWaiting);

        Assert.False(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(1, Lines(r, "rest: the bound of"));
        r.Run(scenario, 20, 0.25, () => walk.Legs > 0);

        Assert.True(walk.Legs > 0, "the fight goes on");
        Assert.Equal(1, scenario.PullRests); // aside: no second rest at once, no loop
    }

    [Fact]
    public void The_fights_stop_during_a_rest_ends_the_wait_and_keeps_the_seconds()
    {
        var (r, spy) = Rig(mana: 50);
        r.Caster.ManaRegenPerSecond = 1;
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);
        r.Run(scenario, 10, 0.1);

        scenario.RequestStop(FightStopReason.StopRule);
        r.Run(scenario, 2, 0.1, () => r.Log.Lines.Any(l => l.Contains("ended: the fight was asked to stop", StringComparison.Ordinal)));

        NoPosture(spy);
        Assert.Contains(r.Log.Lines, l => l.Contains("ended: the fight was asked to stop", StringComparison.Ordinal));
        Assert.Equal(1, Lines(r, "rest: stretch: standing in peace"));
        Assert.True(scenario.PullRestSeconds >= 9);
    }

    [Fact]
    public void The_wait_needs_no_movement_controller_it_sends_no_key()
    {
        var (r, _) = Rig(mana: 50);
        r.R.Api.Move.Unbind();
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 300, 0.1, () => r.BoltAnswers.Any());

        Assert.Equal(1, Lines(r, Waiting));
        Assert.Equal(0, Lines(r, "was not taken"));
        Assert.Equal(1, scenario.PullRests);
        Assert.Contains(r.BoltAnswers, _ => true);
    }

    [Fact]
    public void A_ground_without_the_fields_never_rests_the_den()
    {
        var (r, spy) = Rig(mana: 50, ground: FightOptions.DefaultGround);
        r.AddTusker();
        var scenario = r.Scenario();
        r.Run(scenario, 20, 0.1, () => r.BoltAnswers.Any());

        Assert.Contains(r.BoltAnswers, _ => true);
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
        Assert.Equal(0, Lines(r, "rest: "));
    }

    /// <summary>A rig of a mage with no Mana Conversion, who knows the dance, at level 10 of the Burrow's plan (M6 7 AD).</summary>
    private static (FightManaTests.Rig Rig, C2VitalsRig.PostureSpy Spy) Dancer(uint mana, uint stamina)
    {
        var (r, spy) = Rig(mana: mana, knowsDance: true);
        r.R.H.State.Self.Qualities.Skills.Remove(MageTemplate.ManaConversion);
        r.R.H.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 10;
        r.Caster.SetVitals(mana, Math.Min(stamina, MaxStamina(r)));
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0.25;
        r.Caster.StaminaRegenPerSecond = 1.5;
        return (r, spy);
    }

    private static uint MaxStamina(FightManaTests.Rig r)
    {
        r.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var max);
        return max;
    }

    [Fact]
    public void A_character_who_knows_the_dance_waits_for_stamina_presses_and_waits_again_to_the_top_M6_7_AD()
    {
        var (r, spy) = Dancer(mana: 50, stamina: 1);
        r.AddTusker(y: 48); // 28 m off: over the 24 m of sight
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);
        Assert.Empty(r.DanceAnswers); // the stamina is the input: she waits first

        r.Run(scenario, PullRestRule.CapSeconds, 0.1, () => r.DanceAnswers.Any());
        Assert.True(r.Caster.Stamina >= 0.3 * MaxStamina(r), $"the press came near a full bar: {r.Caster.Stamina} left of {MaxStamina(r)}");
        Assert.Contains((int)CombatMode.Magic, r.Caster.ModesSent);
        r.Run(scenario, 60, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting); // and she waits again
        Assert.True(Lines(r, Waiting) >= 2);
        NoPosture(spy);

        r.Run(scenario, PullRestRule.CapSeconds, 0.1, () => r.BoltAnswers.Any());
        var line = Assert.Single(r.Log.Lines, l => l.Contains("rest: mana ", StringComparison.Ordinal));
        Assert.Contains("dance presses=", line, StringComparison.Ordinal);
        Assert.DoesNotContain("dance presses=0", line, StringComparison.Ordinal);
        Assert.True(scenario.PullRestPressesSent >= 1);
        Assert.True(scenario.PullRestPressNet > 0, $"net {scenario.PullRestPressNet}");
        Assert.Equal(scenario.PullRestPressesSent, Lines(r, "rest: press "));
        Assert.Equal(1, scenario.PullRests);
        Assert.Contains($" rest_presses={scenario.PullRestPressesSent} ", " " + scenario.PullRestFields() + " ", StringComparison.Ordinal);
    }

    [Fact]
    public void With_a_near_full_bar_the_first_press_comes_before_the_first_sit_M6_7_AD()
    {
        var (r, spy) = Dancer(mana: 50, stamina: uint.MaxValue);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 10, 0.1, () => r.DanceAnswers.Any());

        Assert.True(r.DanceAnswers.Count() == 1, string.Join("\n", r.Log.Lines.TakeLast(12)));
        NoPosture(spy);
        Assert.DoesNotContain((int)CombatMode.NonCombat, r.Caster.ModesSent);
    }

    [Fact]
    public void A_press_that_fizzles_is_logged_and_the_rest_goes_on_M6_7_AD()
    {
        var (r, spy) = Dancer(mana: 50, stamina: uint.MaxValue);
        r.Caster.FizzleNext(s => VitalsMeans.StaminaToManaSelf.Contains(s.Id), 2);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 30, 0.1, () => scenario.PullRestWaiting);

        Assert.True(Lines(r, "it did not land, and the rest goes on by the regeneration") == 1, string.Join("\n", r.Log.Lines.TakeLast(12)));
        Assert.True(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(0, scenario.PullRestsCut);
        Assert.True(scenario.PullRestPressNet <= 0);
    }

    [Fact]
    public void A_creature_in_sight_ends_the_wait_before_the_press_M6_7_AD()
    {
        var (r, spy) = Dancer(mana: 50, stamina: 1);
        var tusker = r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);

        r.MoveTusker(tusker, 30); // 10 m off
        r.Run(scenario, 5, 0.1, () => scenario.PullRestsCut > 0);

        Assert.Equal(1, scenario.PullRestsCut);
        Assert.Empty(r.DanceAnswers);
        Assert.Equal(1, Lines(r, "she takes the magic mode and fights back"));
        NoPosture(spy);
    }

    [Fact]
    public void With_no_Mana_Conversion_she_presses_before_the_bolt_that_would_leave_no_press_M6_7_AD()
    {
        var (r, _) = Dancer(mana: 25, stamina: uint.MaxValue); // the rig's Flame Bolt II costs 20
        r.AddTusker(y: 30); // 10 m off: in sight, so no rest; the fight's own press
        var scenario = r.Scenario();
        r.Run(scenario, 20, 0.1, () => r.DanceAnswers.Any() || r.BoltAnswers.Any());

        Assert.True(Lines(r, "mana loop: press") == 1, string.Join("\n", r.Log.Lines.TakeLast(12))); // M6 7 AN: at 25 mana the loop's press comes first (mana under 30, the stamina full): it covers AD's case
        Assert.Single(r.DanceAnswers);
        Assert.Empty(r.BoltAnswers);
    }

    [Fact]
    public void With_Mana_Potions_held_she_drinks_before_the_pull_and_does_not_wait_M6_8()
    {
        var (r, spy) = Rig(mana: 50, manaPotions: 40);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 300, 0.1, () => r.BoltAnswers.Any());

        Assert.Contains(r.BoltAnswers, _ => true);
        NoPosture(spy); // the potion is no rest
        Assert.Equal(0, Lines(r, Waiting));
        Assert.Equal(0, scenario.PullRests);
        Assert.True(scenario.PullRestPotions >= 1, "a potion stood in for the rest");
        Assert.Equal(scenario.PullRestPotions, r.Caster.PotionsDrunk);
        Assert.Equal(scenario.PullRestPotions, Lines(r, "rest: potion: check before: mana "));
        Assert.Equal(scenario.PullRestPotions, Lines(r, "rest: potion: check after: the Mana Potion brought the mana from "));
        Assert.Equal(0, Lines(r, "rest: begins before the next pull"));
        var target = (uint)Math.Ceiling(MaxMana(r) * NoFullBar("tusker-burrow").PullRest!.UntilPercent / 100.0); // the ground's own rest target: the potion adds no number
        Assert.True(r.Mana + 60 >= target, $"the bolt came at the ground's target: {r.Mana} of {target}");
        Assert.InRange(scenario.PullRestPotions, 1, (int)Math.Ceiling((target - 50) / 25.0)); // to the line and not one more (the rig's own regeneration may save one)
    }

    [Fact]
    public void The_last_potion_drunk_the_rest_takes_over_for_what_is_still_short_M6_8()
    {
        var (r, spy) = Rig(mana: 50, manaPotions: 1);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 30, 0.1, () => scenario.PullRestWaiting);

        Assert.Equal(1, scenario.PullRestPotions);
        Assert.True(scenario.PullRestWaiting); // none left: she waits on her feet
        NoPosture(spy);
        Assert.Equal(1, scenario.PullRests);
    }

    [Fact]
    public void Over_the_max_level_she_rests_with_potions_in_the_pack_M6_8()
    {
        var (r, spy) = Rig(mana: 50, manaPotions: 40, potionRule: false);
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        Assert.True(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(0, scenario.PullRestPotions);
        Assert.Equal(0, Lines(r, "rest: potion:"));
    }

    [Fact]
    public void A_potion_that_would_overflow_her_mana_is_not_drunk_at_level_10_and_she_rests_instead()
    {
        var (r, spy) = Rig(mana: 416, manaPotions: 40, pullRule: NoFullBar("tusker-burrow").PullRest! with { ManaPercent = 100, UntilPercent = 100 });
        r.R.H.State.Self.Qualities.Ints[Lifestone.Client.Session.Contracts.PlayerQualities.LevelProperty] = 10;
        Assert.Equal(426u, MaxMana(r)); // 10 missing: a Mana Potion (25) would overflow, ManaDrinks.Fits says so
        Assert.False(Lifestone.Client.Session.Vitals.ManaDrinks.Fits(r.R.H.State, []));
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        Assert.True(scenario.PullRestWaiting);
        NoPosture(spy);
        Assert.Equal(0, r.Caster.PotionsDrunk);
        Assert.Equal(0, scenario.PullRestPotions);
        Assert.Equal(0, Lines(r, "rest: potion:"));
    }

    [Fact]
    public void A_drink_the_server_is_too_busy_for_is_tried_again_and_the_potions_stay_in_use_M6_8()
    {
        var (r, spy) = Rig(mana: 50, manaPotions: 40);
        r.Caster.BusyDrinks = 2;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 300, 0.1, () => r.BoltAnswers.Any());

        Assert.Equal(2, Lines(r, "rest: potion: check after: the server was too busy for the Mana Potion"));
        Assert.Equal(0, Lines(r, "Mana Potions are set aside"));
        Assert.True(scenario.PullRestPotions >= 1);
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
    }

    [Fact]
    public void A_maximum_that_falls_while_she_drinks_ends_the_drinking_at_the_new_maximum_M6_8()
    {
        // Live 2026-11-11 14:59 UTC: the maximum fell from 242 to 217 between two potions (a buff lapsed); the plan's target 242 stood, a potion was drunk at 217 of 217, restored nothing, and the potions were set aside.
        var (r, spy) = Rig(mana: 50, manaPotions: 40);
        r.Caster.ManaRegenPerSecond = 0;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        var before = MaxMana(r);
        var target = (uint)Math.Ceiling(before * NoFullBar("tusker-burrow").PullRest!.UntilPercent / 100.0); // the ground's own target, planned on the maximum before the fall
        r.Run(scenario, 60, 0.1, () => r.Caster.PotionsDrunk >= 1);
        Assert.True(r.Mana + 30 < target, $"the first potion left her well under the target: {r.Mana} of {target}");

        r.R.Raw(AceWireWriters.PrivateUpdateVital(1, MageTemplate.MaxMana, 0, 0, 0, r.Mana)); // as a lapsed buff: the maximum falls (the vital's ranks go), the mana stays
        var after = MaxMana(r);
        Assert.True(after > r.Mana && after < target, $"the rig's maximum fell under the plan's target: {before} -> {after}, mana {r.Mana}, target {target}");
        r.Run(scenario, 300, 0.1, () => r.BoltAnswers.Any());

        Assert.Contains(r.BoltAnswers, _ => true);
        Assert.Equal(0, Lines(r, "Mana Potions are set aside"));
        Assert.Equal(0, Lines(r, "restores 0 points"));
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
        var line = Math.Ceiling(after * NoFullBar("tusker-burrow").PullRest!.UntilPercent / 100.0);
        Assert.Equal(1 + (int)Math.Ceiling((line - 75) / 25), r.Caster.PotionsDrunk); // on to the line of the maximum she has now, not of the one the plan was made on
    }

    [Theory]
    [InlineData(242u, 217u, 217u)] // the live case: the maximum fell under the plan's target
    [InlineData(200u, 242u, 200u)] // the usual case: the target stands
    [InlineData(200u, 0u, 200u)] // the maximum not read: the target stands
    public void The_mana_target_never_stands_above_the_maximum_she_has_now_M6_8(uint planned, uint max, uint expected) =>
        Assert.Equal(expected, new PullRestPlan(true, planned, 0, 60, "test").ManaTargetNow(max));

    [Fact]
    public void At_the_potion_line_or_over_no_potion_is_drunk_and_nothing_waits_for_mana_M6_8()
    {
        // The owner, 2026-11-11: she does not need full mana; at three quarters or over no potion is drunk.
        var (r, spy) = Rig(mana: 50, manaPotions: 40);
        var line = (uint)Math.Ceiling(MaxMana(r) * NoFullBar("tusker-burrow").PullRest!.UntilPercent / 100.0);
        r.Caster.SetVitals(line, 100);
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 60, 0.1, () => r.BoltAnswers.Any());

        Assert.Contains(r.BoltAnswers, _ => true);
        Assert.Equal(0, r.Caster.PotionsDrunk);
        Assert.Equal(0, scenario.PullRests);
        Assert.Equal(0, Lines(r, "rest: potion:"));
        NoPosture(spy);
    }

    [Fact]
    public void With_the_stamina_full_she_presses_Stamina_to_Mana_before_any_potion_M6_8()
    {
        // The owner, 2026-11-11: she still uses Stamina to Mana, and stamina does not sit full, where it regenerates nothing.
        var (r, spy) = Rig(mana: 50, knowsDance: true, manaPotions: 40);
        r.Caster.SetVitals(50, MaxStamina(r));
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 30, 0.1, () => r.DanceAnswers.Any());

        Assert.Single(r.DanceAnswers);
        Assert.Equal(0, r.Caster.PotionsDrunk); // the press came first
        Assert.Equal(1, Lines(r, "rest: press: check before: stamina "));

        r.Run(scenario, 300, 0.1, () => r.BoltAnswers.Any());
        Assert.Contains(r.BoltAnswers, _ => true);
        Assert.Single(r.DanceAnswers); // the stamina is under its share after the press: the potions take over
        Assert.True(r.Caster.PotionsDrunk >= 1);
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
    }

    // ---- M6 rest dance (docs/session.md section 211; run 15, cache/m6/sprint/run15/step3-levelup.log 12:59:24 to 13:00:24 UTC): at level 73 she lay down to recharge though her spells refill her far faster.

    /// <summary>The policy's pull rule of run 15 for Qwinnie (mana 33%, health 66%, no stamina line, no bar, to the lines) on the Burrow's posture and reach.</summary>
    private static GroundPullRest PolicyRule() => NoFullBar("tusker-burrow").PullRest! with { ManaPercent = 33, HealthPercent = 66, UntilPercent = 66, StaminaPercent = 0, FullPercent = 0, ToFloors = true };

    /// <summary>
    /// Run 15's case on the rig: a level 73 book (every level of Stamina to Mana Self and Revitalize Self, Meditative Trance and Robustification in it; Heal Self to Adja's Intervention with <paramref name="knowsHeal"/>), the fight's refill
    /// on (<see cref="FightOptions.DefaultStaminaFullPercent"/>), no potions; the stamina's maximum raised to her 400 (the vital's ranks), the rig's regeneration at the live rest's (4.25 stamina and 0.5 mana a second lying).
    /// </summary>
    private static (FightManaTests.Rig Rig, C2VitalsRig.PostureSpy Spy) HighBook(uint mana, uint stamina, bool knowsHeal = false, int staminaFull = FightOptions.DefaultStaminaFullPercent, int manaPercent = 33)
    {
        var (r, spy) = Rig(mana: mana, knowsDance: true, knowsHeal: knowsHeal, staminaFull: staminaFull, pullRule: PolicyRule() with { ManaPercent = manaPercent });
        var q = r.R.H.State.Self.Qualities;
        q.Ints[PlayerQualities.LevelProperty] = 73;
        Assert.True(GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _));
        var skill = q.Skills[MageTemplate.LifeMagic];
        q.Skills[MageTemplate.LifeMagic] = skill with { Ranks = (ushort)(skill.Ranks + (385 - (int)life)) }; // her Life Magic 385 (tools\fight-sim.ps1 matchup 11540 --her Qwinnie): the level VII self spells cast at the chance
        var ranks = (uint)MageTemplate.TargetOf(MageStatKind.Vital, MageTemplate.MaxStamina)!.Ranks;
        var max = MaxStamina(r);
        r.R.Raw(AceWireWriters.PrivateUpdateVital(1, MageTemplate.MaxStamina, ranks + (400 - max), 0, 0, stamina));
        r.Caster.SetVitals(mana, stamina);
        r.R.Tick();
        Assert.Equal(400u, MaxStamina(r));
        r.Caster.ManaRegenPerSecond = 0.5;
        r.Caster.StaminaRegenPerSecond = 4.25;
        return (r, spy);
    }

    [Fact]
    public void M6_rest_dance_a_high_book_under_the_mana_line_presses_now_and_refills_by_Revitalize_Self_and_does_not_wait()
    {
        var (r, spy) = HighBook(mana: 111, stamina: 324); // run 15 at 12:59:40: mana 111 under the 33% line, stamina 324 of 400, under the press share 360
        r.AddTusker(y: 48); // 28 m off: in the bolt's 30 m, over the 24 m of sight
        var scenario = r.Scenario();
        r.Run(scenario, 120, 0.1, () => r.BoltAnswers.Any());

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest", StringComparison.Ordinal) || l.Contains("mana: ", StringComparison.Ordinal)).Select(l => l.Length > 400 ? l[..400] : l));
        Assert.True(r.BoltAnswers.Any(), said);
        NoPosture(spy);
        Assert.Equal(0, scenario.PullRests);
        Assert.True(Lines(r, "rest: by spells: check before: the press: " + PullRestSpells.PressCovers) == 1, said);
        var press = r.DanceAnswers.First();
        Assert.Equal(VitalsMeans.StaminaToManaSelf[^1], press.Spell); // Meditative Trance, the level that nets the most
        var dance = Assert.Single(r.Log.Lines, l => l.Contains("mana: the dance: Meditative Trance", StringComparison.Ordinal));
        var at = uint.Parse(System.Text.RegularExpressions.Regex.Match(dance, @"stamina (\d+) of 400").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(at < 360, dance); // pressed from about 324 (the rig's regeneration ticks on): no wait for the share of 400
        Assert.Equal(1, Lines(r, "rest: by spells: check after: the press landed"));
        Assert.Equal(1, scenario.PullSpellPresses);
        var refill = r.RevitalizeAnswers.First();
        Assert.True(refill.At > press.At && refill.At < r.BoltAnswers.First().At, said); // the fight's own refill, before the bolt
        Assert.Contains(r.Log.Lines, l => l.Contains("mana: revitalize: ", StringComparison.Ordinal) && l.Contains("whole roll fits", StringComparison.Ordinal)); // its no-overheal check stands
        Assert.Equal(0, Lines(r, "rest: begins before the next pull"));
    }

    [Fact]
    public void One_conversion_below_the_share_reaches_the_pull_floor_without_a_refill()
    {
        var (r, spy) = HighBook(mana: 111, stamina: 324, staminaFull: 0);
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 30, 0.1, () => r.BoltAnswers.Any());

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest:", StringComparison.Ordinal)));
        Assert.True(r.BoltAnswers.Any() && r.DanceAnswers.Any(), said);
        Assert.True(r.DanceAnswers.First().At < r.BoltAnswers.First().At, said);
        Assert.Equal(1, Lines(r, "rest: by spells: check before: the press: " + PullRestSpells.SinglePress));
        Assert.Empty(r.RevitalizeAnswers);
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
    }

    [Fact]
    public void M6_rest_dance_the_rests_own_press_does_not_hold_her_waiting_for_the_stamina_she_began_with()
    {
        // Meditative Trance's transfer row can cover the 227 mana gap from the share of 360, with 180 left.
        // At 210 stamina its gross yield is below the gap, so the press has to wait for the share.
        const uint startingStamina = 210;
        var (r, spy) = HighBook(mana: 111, stamina: startingStamina, staminaFull: 0, manaPercent: 81);
        var manaRanks = r.R.H.State.Self.Qualities.Vitals[MageTemplate.MaxMana].Ranks;
        r.R.Raw(AceWireWriters.PrivateUpdateVital(2, MageTemplate.MaxMana, manaRanks + 417 - MaxMana(r), 0, 0, 111));
        r.R.Tick();
        Assert.Equal(417u, MaxMana(r));
        r.Caster.ManaRegenPerSecond = 0;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 120, 0.1, () => r.BoltAnswers.Any());

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest", StringComparison.Ordinal)).Select(l => l.Length > 400 ? l[..400] : l));
        Assert.True(r.BoltAnswers.Any(), said);
        Assert.Equal(1, scenario.PullRests);
        Assert.True(Lines(r, Waiting) == 1, said); // once: no second stretch after the press
        NoPosture(spy);
        Assert.Equal(1, scenario.PullRestPressesSent);
        var line = Assert.Single(r.Log.Lines, l => l.Contains("rest: mana ", StringComparison.Ordinal));
        Assert.Contains("ended: the vitals are back", line, StringComparison.Ordinal);
        Assert.True(r.Caster.Stamina < startingStamina, $"the rest ended under the stamina it began with: {r.Caster.Stamina}");
        Assert.InRange(scenario.PullRestSeconds, 0, ((360 - startingStamina) / 4.25) + 10); // the stretch to the share and the press, no second stretch
        Assert.Equal(1, Lines(r, "rest: by spells: none: " + PullRestSpells.NoRefill));
    }

    [Fact]
    public void Between_pulls_a_stamina_refill_only_needs_to_leave_enough_for_the_conversion()
    {
        var (r, spy) = HighBook(mana: 50, stamina: 1, knowsHeal: true);
        r.Caster.SetHealth(108);
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 1;
        r.R.Tick();
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 60, 0.1, () => r.BoltAnswers.Any() || scenario.PullRestWaiting);

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest:", StringComparison.Ordinal)));
        Assert.True(r.RevitalizeAnswers.Any() && r.DanceAnswers.Any() && r.BoltAnswers.Any(), said);
        // Revitalize IV costs 40. Even at full cost the remaining 10 pays Stamina to Mana I.
        Assert.True(r.RevitalizeAnswers.First().Spell == VitalsMeans.RevitalizeSelf[3], said);
        Assert.True(r.RevitalizeAnswers.First().At < r.DanceAnswers.First().At, said);
        Assert.True(scenario.PullHeals > 0, said);
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
    }

    [Fact]
    public void Armory_level_78_heals_first_then_restores_the_pull_floor_if_the_heal_costs_full_mana()
    {
        // 09:43:51 UTC. Adja's Intervention costs 70. The next pull requires 94 of 407.
        var (r, spy) = HighBook(155, 400, knowsHeal: true, staminaFull: 0, manaPercent: 23);
        r.R.H.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 78;
        r.Caster.CeilingCost = true;
        r.Caster.ManaRegenPerSecond = 0;
        var ranks = (uint)MageTemplate.TargetOf(MageStatKind.Vital, MageTemplate.MaxMana)!.Ranks;
        r.R.Raw(AceWireWriters.PrivateUpdateVital(2, MageTemplate.MaxMana, ranks + 407 - MaxMana(r), 0, 0, 155));
        r.R.Raw(AceWireWriters.PrivateUpdateVital(2, MageTemplate.MaxHealth, 197, 0, 0, 167));
        r.R.Raw(AceWireWriters.PrivateUpdateVital(2, MageTemplate.MaxStamina, r.R.H.State.Self.Qualities.Vitals[MageTemplate.MaxStamina].Ranks + 2, 0, 0, 402));
        r.Caster.SetVitals(155, 402);
        r.Caster.SetHealth(167);
        r.R.Tick();
        Assert.Equal(407u, MaxMana(r));
        Assert.Equal(402u, MaxStamina(r));
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 90, 0.1, () => r.BoltAnswers.Any());

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest:", StringComparison.Ordinal)));
        Assert.True(Lines(r, "Adja's Intervention in place of a rest: health 167 of 267") == 1, said);
        Assert.True(r.BoltAnswers.Any() && r.DanceAnswers.Any(), said);
        Assert.Contains(r.Caster.Answered.First().Spell, VitalsMeans.HealSelf);
        Assert.True(r.DanceAnswers.First().At < r.BoltAnswers.First().At, said);
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
    }

    [Theory]
    [InlineData(318u, FightOptions.DefaultStaminaFullPercent)]
    [InlineData(400u, 0)]
    [InlineData(318u, 0)]
    public void M6_rest_dance_a_health_rest_whose_mana_does_not_pay_the_heal_presses_then_heals(uint stamina, int refill)
    {
        var (r, spy) = HighBook(mana: 61, stamina: stamina, knowsHeal: true, staminaFull: refill);
        r.Caster.SetHealth(108); // of 170: under the 66% line (112), over the emergency's 60% (102)
        r.R.Tick();
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 120, 0.1, () => r.BoltAnswers.Any());

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest", StringComparison.Ordinal) || l.Contains("heal", StringComparison.OrdinalIgnoreCase)).Select(l => l.Length > 400 ? l[..400] : l));
        Assert.True(r.BoltAnswers.Any(), said);
        Assert.True(Lines(r, " does not pay it (") == 1 && Lines(r, "the mana first by spells, then the heal") == 1, said);
        Assert.Contains(r.Caster.Answered.First().Spell, VitalsMeans.StaminaToManaSelf);
        Assert.True(scenario.PullHeals >= 1, said);
        var pressAt = r.DanceAnswers.First().At;
        Assert.True(r.Caster.Answered.Any(a => VitalsMeans.HealSelf.Contains(a.Spell) && a.At > pressAt), said); // the press, then the heal
        Assert.Equal(0, scenario.PullRests);
        NoPosture(spy);
    }

    [Fact]
    public void M6_rest_dance_a_low_book_of_Stamina_to_Mana_I_and_no_Revitalize_Self_waits_standing_for_the_stamina()
    {
        // The low rungs' recharge: no spell gives the stamina back, so she waits on her feet for it; the refill is on, but there is no Revitalize Self to cast.
        var (r, spy) = Rig(mana: 50, knowsRevitalize: false, alsoKnown: [VitalsMeans.StaminaToManaSelf[0]], staminaFull: FightOptions.DefaultStaminaFullPercent);
        r.R.H.State.Self.Qualities.Skills.Remove(MageTemplate.ManaConversion);
        r.R.H.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 10;
        r.Caster.SetVitals(50, 1);
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0.25;
        r.Caster.StaminaRegenPerSecond = 1.5;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

        var said = string.Join("\n", r.Log.Lines.Where(l => l.Contains("rest", StringComparison.Ordinal)).Select(l => l.Length > 400 ? l[..400] : l));
        Assert.True(scenario.PullRestWaiting, said);
        NoPosture(spy);
        Assert.Equal(1, scenario.PullRests);
        Assert.Equal(1, Lines(r, "rest: by spells: none: " + PullRestSpells.NoRefill));
        Assert.Equal(0, Lines(r, "rest: by spells: check before"));
        Assert.Empty(r.RevitalizeAnswers);
    }

    /// <summary>The ways a rest before a pull runs, each to its end; a row is (mana, 0 for full; stamina; knows the dance; mana regeneration a second; an attack in the wait; the rule's stamina floor in percent).</summary>
    public static TheoryData<string, uint, uint, bool, double, bool, int> RestWays => new()
    {
        { "mana to the target", 50, 100, false, 5, false, 0 },
        { "the dance's press cycle", 50, 1, true, 0.25, false, 0 },
        { "a wait that gains nothing, to its bound", 50, 100, false, 0, false, 0 },
        { "a wait cut by a hit", 50, 100, false, 1, true, 0 },
        { "a wait for a stamina floor", 0, 1, false, 5, false, 50 },
    };

    [Theory]
    [MemberData(nameof(RestWays))]
    public void No_rest_before_a_pull_ever_sends_a_crouch_sit_or_lie_command(string way, uint mana, uint stamina, bool dance, double regen, bool hit, int staminaFloor)
    {
        var floor = staminaFloor > 0 ? NoFullBar("tusker-burrow").PullRest! with { StaminaPercent = staminaFloor } : null;
        var (r, spy) = dance ? Dancer(mana, stamina) : Rig(mana: 50, pullRule: floor);
        if (!dance)
        {
            r.Caster.SetVitals(mana == 0 ? MaxMana(r) : mana, Math.Min(stamina, MaxStamina(r)));
            r.R.Tick();
            r.Caster.StaminaRegenPerSecond = 1.5;
        }

        r.Caster.ManaRegenPerSecond = regen;
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        r.Run(scenario, 30, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting, way);
        if (hit)
        {
            r.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker Slave", 4, 0.1, 8, 4, false, 0));
        }

        r.Run(scenario, PullRestRule.CapSeconds + 60, 0.5, () => r.BoltAnswers.Any() || Lines(r, "rest: the bound of") > 0);

        Assert.True(Lines(r, Waiting) >= 1, way);
        Assert.Equal(Lines(r, Waiting), Lines(r, "rest: stretch: standing in peace"));
        NoPosture(spy);
    }
}
