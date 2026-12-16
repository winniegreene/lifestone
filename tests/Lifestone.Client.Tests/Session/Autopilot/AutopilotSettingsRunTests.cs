using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The settings file's <c>[Settings]</c> in a run over the scripted ACE of <see cref="AutopilotRig"/> (no creature is drawn; a hit is a scripted DefenderNotification, as <see cref="AutopilotRetreatTests"/>): <c>gates = ignore</c>
/// keeps the fight's retreat, which sets the ground aside at its first and ends an order's lease on it failed, by name; <c>restock = stop</c> ends the run by name in place of the trip.
/// </summary>
public sealed class AutopilotSettingsRunTests(ITestOutputHelper output)
{
    private const string File = "Autopilot-Test.ini";

    private static AutopilotGroundRules Rules(Action<AutopilotSettings> set, bool cheatFree = true)
    {
        var settings = AutopilotSettingsFile.First();
        set(settings);
        return AutopilotGroundRules.Of(File, settings, policy: cheatFree ? Policies.Climber() : Policies.TestClimber());
    }

    /// <summary>A world on the ground whose vitals are read (each maximum 100), as <see cref="AutopilotRetreatTests"/> makes it.</summary>
    private ApWorld World(string key, out Action<uint> health, out Action hit)
    {
        var w = new ApWorld(key, output, atHome: false);
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
        byte sequence = 0;
        health = points => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++sequence, 2, points));
        hit = () => w.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, "Tusker Guard", 4, 0.1, 6, 4, false, 0));
        return w;
    }

    /// <summary>Runs until the first retreat's way home has begun, hurting her under the line after the first kill.</summary>
    private static List<AutopilotTransition> RetreatOnce(ApWorld w, AutopilotScenario autopilot, Action<uint> health, Action hit)
    {
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(
            autopilot,
            a => a.Retreats >= 1,
            perFrame: a =>
            {
                if (a.State == AutopilotState.Fight && a.Retreats < 1 && a.CurrentRun is IStoppableFight { Kills: >= 1 })
                {
                    health(40); // under the derived 50% line: only the retreat rule stops the fight
                    hit();
                }
            });
        return arrows;
    }

    [Theory]
    [InlineData(AutopilotGates.Check)]
    [InlineData(AutopilotGates.Ignore)]
    public void Gates_ignore_keeps_the_retreat_and_the_first_retreat_sets_the_ground_aside_either_way(AutopilotGates gates)
    {
        var w = World(Temple, out var health, out var hit);
        var options = new AutopilotOptions { GroundRules = Rules(s => s.Gates = gates) };
        var autopilot = w.Autopilot(options);
        var arrows = RetreatOnce(w, autopilot, health, hit);

        Assert.Contains(arrows, a => a.To == AutopilotState.Travel && a.Why.StartsWith("retreat: ", StringComparison.Ordinal)); // the fight's retreat stays whatever the gates
        Assert.Contains(w.Lines, l => l.StartsWith($"retreat: taken from {Temple} ", StringComparison.Ordinal));
        Assert.StartsWith($"fight-retreat:{Temple}: ", options.ApproachHolds.GivenUpOf(Temple), StringComparison.Ordinal); // the first retreat sets it aside for one buff cycle: no count, no key
        Assert.Equal(GroundFailure.FightRetreat, options.ApproachHolds.KindOf(Temple));
        Assert.Null(options.ApproachHolds.LaunchHeldOf(Temple)); // a give-up lapses; only a launch hold stays for the process
        Assert.True(options.ApproachHolds.IsHeld(Temple));
    }

    [Fact]
    public void A_retreat_ends_an_orders_hunt_on_that_ground_failed_by_name_at_the_first()
    {
        var w = World(Temple, out var health, out var hit);
        var options = new AutopilotOptions { GroundRules = Rules(_ => { }) };
        var lease = new HuntLease("o1", Temple, new HuntUntil(HuntUntilKind.Kills, 500), DateTimeOffset.UnixEpoch);
        options.Leases.Arm(lease);
        var autopilot = w.Autopilot(options);
        RetreatOnce(w, autopilot, health, hit);

        Assert.Equal($"failed:hunt:{Temple}:fight-retreat", lease.EndAsked);
        Assert.Contains("incoming-beats-heal", lease.EndAskedWhy, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.Contains($"autopilot order: o1 hunt {Temple}: failed:hunt:{Temple}:fight-retreat is asked", StringComparison.Ordinal) && l.Contains("there is no second try", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("ladder: calibration miss:", StringComparison.Ordinal)); // an order's ground is the owner's choice, not the ladder's
        Assert.NotNull(options.ApproachHolds.GivenUpOf(Temple)); // and the ground is set aside as any ground is
    }

    /// <summary>The run's options carry the character's own file's policy, and the autopilot lays it on the session's state at its steps; options with none leave what the host laid.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_autopilot_lays_its_options_policy_on_the_state_at_a_step_and_leaves_the_hosts_when_it_has_none(bool given)
    {
        var w = new ApWorld(Temple, output);
        var state = w.Trip.Vendor.State;
        state.Policy = Policies.Climber(); // what the host laid before the run
        var carried = Policies.TestClimber();
        var autopilot = w.Autopilot(given ? new AutopilotOptions { CharacterPolicy = carried } : new AutopilotOptions());

        w.Run(autopilot, until: _ => false, frames: 3);

        Assert.Equal(given, ReferenceEquals(state.Policy, carried));
        Assert.Equal(!given, state.Policy.CheatFree); // the carried one has the guards off, the host's climber has them on
    }

    [Fact]
    public void Restock_stop_ends_the_run_by_name_in_place_of_the_supply_trip()
    {
        var w = new ApWorld(Temple, output, held: l => l.Name == "Prismatic Taper" ? l.TripUnder / 2 : l.Keep);
        var autopilot = w.Autopilot(new AutopilotOptions { GroundRules = Rules(s => s.Restock = AutopilotRestock.Stop) });
        var status = w.Run(autopilot);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.DoesNotContain("trip", Kinds(w)); // no trip was made
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot done ", StringComparison.Ordinal) && Field(l, "stop") == "restock-stop:Prismatic_Taper");
        Assert.Contains(w.Lines, l => l.StartsWith("restock: Prismatic Taper: ", StringComparison.Ordinal) && l.Contains("restock = stop in her settings file", StringComparison.Ordinal));
    }

    /// <summary>Every line at its keep but the Copper Scarab, one under its keep and over its trip line: the session's first audit reads it short of its start target (live 2026-12-02 17:25:28 UTC, "Copper Scarab 19&lt;20").</summary>
    private static int CopperOneShort(Lifestone.Client.Session.Grounds.StockLine line) => line.Name == "Copper Scarab" ? line.Keep - 1 : line.Keep;

    private const string TopUpTrip = "autopilot audit supplies: short of the session's start target: Copper Scarab 19<20";

    [Fact]
    public void Grant_in_the_file_of_a_cheat_free_character_leaves_the_start_audit_as_it_was()
    {
        var plain = new ApWorld(Temple, output, held: CopperOneShort);
        plain.Run(plain.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Climber() }), until: _ => Kinds(plain).Contains("trip")); // the same character, with no file read
        var refused = new ApWorld(Temple, output, held: CopperOneShort);
        refused.Run(refused.Autopilot(new AutopilotOptions { GroundRules = Rules(s => s.Restock = AutopilotRestock.Grant, cheatFree: true) }), until: _ => Kinds(refused).Contains("trip"));

        Assert.Contains(plain.Lines, l => l.StartsWith(TopUpTrip, StringComparison.Ordinal)); // the session's top-up makes its trip
        Assert.Equal(plain.Lines.ToList(), refused.Lines.ToList()); // the same run, line for line
        Assert.Equal(Kinds(plain), Kinds(refused));
        Assert.DoesNotContain(refused.Lines, l => l.StartsWith("restock: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Restock_grant_tops_the_start_up_in_place_with_no_trip()
    {
        var w = new ApWorld(Temple, output, held: CopperOneShort);
        var autopilot = w.Autopilot(new AutopilotOptions { GroundRules = Rules(s => s.Restock = AutopilotRestock.Grant, cheatFree: false) });
        w.Run(autopilot, until: _ => w.Lines.Any(l => l.StartsWith("restock: grant: check before: Copper Scarab", StringComparison.Ordinal)), frames: 4000);

        Assert.DoesNotContain("trip", Kinds(w));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(TopUpTrip, StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("restock: at the start: Copper Scarab 19 is under the session's start target 20", StringComparison.Ordinal) && l.EndsWith("in place; no trip", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot audit kit: short at the start: Copper Scarab 19->", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("restock: grant: check before: Copper Scarab reads 19 of its", StringComparison.Ordinal) && l.Contains("asks ", StringComparison.Ordinal));
    }
}
