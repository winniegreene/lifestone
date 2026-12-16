using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// Her settings file's <c>tries_before_moving_on</c> read by the fight's own places that give a thing a few tries and go on: the misses in a row before a walk, the same refusal of one spell, the picks of a creature with no clear
/// line, the life casts that did not land, the legs to the pull's stand. Each runs at 2 and at 5, off the default of 3, over the scripted caster; the 3 itself is every older test of these places. Nothing here needs a server.
/// </summary>
public sealed partial class FightScenarioTests
{
    private static OwnerFigures TriesOf(int tries) => OwnerFigures.Of(AutopilotSettingsFile.Parse($"[Settings]\ntries_before_moving_on = {tries}\n").Settings);

    /// <summary>
    /// The misses in a row that send the player to the next waypoint. The shot ledger drops a target after two wasted casts on it (<see cref="ShotLedger.WastedBeforeDrop"/>) before the walk's count is asked, so the figure 1 is one
    /// target and the figure 5 is two dropped targets and the first cast at a third; 2 would read as the ledger's drop, which is another rule.
    /// </summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 3)]
    public void The_misses_in_a_row_that_send_her_walking_are_her_settings_files_tries_before_moving_on(int tries, int targets)
    {
        var r = new Rig();
        r.R.H.State.OwnerFigures = TriesOf(tries);
        for (var i = 0; i < targets; i++)
        {
            r.Add(0x80001001 + (uint)i, TuskerSlave, 0x01050303, 40 + (2 * i));
        }

        r.Script([.. Enumerable.Repeat(Shot.NoProjectile, tries)]); // the casts the server ends with no projectile: each is a miss
        var walk = new FakeWalk();
        var scenario = r.Scenario(walk);

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Equal(tries, scenario.Tally.Misses);
        Assert.Equal(1, walk.Legs);
        var lines = r.Log.Lines.Where(l => l.Contains("[fight]", StringComparison.Ordinal)).ToArray();
        Assert.Equal(tries, lines.Count(l => l.Contains("miss: the cast was not confirmed", StringComparison.Ordinal)));
        Assert.Contains(lines, l => l.Contains($"walking: {tries} misses in a row; fake leg 1", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void The_same_refusal_in_a_row_that_drops_a_bolt_is_her_settings_files_tries_before_moving_on(int tries)
    {
        var top = TopBolt();
        var r = FormulaRig();
        r.R.H.State.OwnerFigures = TriesOf(tries);
        r.RefusedBy[top] = 0x03FC; // ACE's MagicInvalidSpellType
        r.Add(SlaveA, TuskerSlave, Den, 30);
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Equal(tries, r.Answered.Count(id => id == top));
        Assert.Equal(1, LinesWith(r, $"is dropped for the fight: ACE refused it {tries} times in a row (0x03FC"));
        Assert.Equal(1, scenario.Tally.Kills);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void A_creature_with_no_line_whose_walk_only_holds_is_set_aside_after_her_settings_files_tries_before_moving_on(int tries)
    {
        var r = new Rig();
        r.R.H.State.OwnerFigures = TriesOf(tries);
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 40);
        var walk = new FakeWalk { BlockedCell = FloorCell, KeepBlockedCell = true, TicksPerLeg = 1, Tour = new RecordingTour { Purpose = TourPurpose.Hold } };
        var scenario = ToTheFight(r, r.Scenario(walk));
        for (var i = 0; i < 200 && !scenario.LinelessSetAside.ContainsKey(TuskerGuid); i++)
        {
            r.Frame(scenario);
        }

        Assert.True(scenario.LinelessSetAside.ContainsKey(TuskerGuid), "the creature with no line is set aside");
        Assert.Equal(1, LinesWith(r, $"set aside: 0x{TuskerGuid:X8} (Tusker Slave) had no clear line in {tries} picks in a row and the walk held each time"));
        Assert.Equal(tries, scenario.Tally.BlockedPicks);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void Life_casts_that_do_not_land_leave_the_attacker_after_her_settings_files_tries_before_moving_on(int tries)
    {
        var r = CaveRig(HarmOneToFour, Unending());
        r.R.H.State.OwnerFigures = TriesOf(tries);
        AddCrimsonback(r);
        r.Script([.. Enumerable.Repeat(Shot.NoProjectile, 60)]);
        var walk = TorchWalk();
        var scenario = ToTheFight(r, r.Scenario(walk));

        for (var i = 0; i < 320; i++) // 80 s: under the 120 s it is set aside for
        {
            if (i % 8 == 0)
            {
                SpellHit(r); // it goes on attacking
            }

            r.Frame(scenario);
        }

        Assert.Equal(tries, r.CastSpells.Count);
        Assert.Equal(1, LinesWith(r, $"miss 1 of {tries} in a row"));
        Assert.Equal(1, LinesWith(r, $"miss {tries} of {tries} in a row"));
        Assert.Equal(1, LinesWith(r, $"is left to the walk and the sidestep for 120 s: {tries} life casts in a row at it did not land"));
        Assert.Equal((tries, tries, 1), (scenario.LifeThroughCasts, scenario.LifeThroughMisses, scenario.LifeThroughAsides));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void The_legs_to_the_pull_stand_before_it_fails_are_her_settings_files_tries_before_moving_on(int tries)
    {
        var r = PullRig(offStand: 5, kills: 1);
        r.R.H.State.OwnerFigures = TriesOf(tries);
        var walk = new FakeWalk { TicksPerLeg = 1 }; // the rig's walk moves nobody
        var scenario = ToTheFight(r, r.Scenario(walk));

        r.Run(scenario, 120);

        Assert.Equal(tries, walk.Spots.Count);
        Assert.Equal(1, Pulled(r, "pull: failed:stand-unreachable"));
        Assert.Contains(r.Log.Lines, l => l.Contains($"{tries} legs ended at", StringComparison.Ordinal));
    }
}
