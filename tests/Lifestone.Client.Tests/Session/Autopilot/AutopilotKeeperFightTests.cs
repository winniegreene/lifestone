using Lifestone.Client.Session.Autopilot;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 7 BD (live, 2026-11-07 03:34:49 to 03:37:53 UTC: a logistics trip asked in the Lodge with tuskers on her; the Trip state's keeper rested and danced through 56 hits, no bolt, to her death): the one rule. In any state's keeper phase and any station's
/// wait, on a ground, when a hit breaks the lull, the keeper stops at once, she fights back until the lull, then the state resumes; a creature that only stands near holds nothing (docs/autopilot-rules.md, "A lull means no hits").
/// One test a state; the stand-downs; the trip's wait for the lull and the urgent recall, which ask the same lull.
/// </summary>
public sealed class AutopilotKeeperFightTests(ITestOutputHelper output)
{
    private const uint Guard = StandingCreature;

    private const string Stops = "autopilot keeper: check before:";

    private static void Hostile(ApWorld w, float metres = 6) => CreatureStands(w, w.Ground, metres);

    private static void Gone(ApWorld w) => CreatureGone(w);

    private static void Hit(ApWorld w, string who = "Male Tusker") =>
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, who, 4, 5, 0.1, false, 4, false, 0, who + " grazes your lower arm for 5 points of bludgeoning damage!"));

    private static ScriptedRun Trip(StationSpec spec) => new(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=3 bought=2");

    /// <summary>Asserts the rule's arc: the state went to the fight by the rule, and came back at the lull.</summary>
    private static void FoughtBackAndResumed(ApWorld w, List<AutopilotTransition> arrows, AutopilotState state)
    {
        Assert.Contains(w.Lines, l => l.StartsWith(Stops, StringComparison.Ordinal) && l.Contains("a hostile is on her", StringComparison.Ordinal));
        Assert.Contains(arrows, a => a.From == state && a.To == AutopilotState.Fight && a.Why.Contains("she fights back (D88), then the state resumes", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("stop asked (keeper-fight-back)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot keeper: the fight-back is over after ", StringComparison.Ordinal) && l.Contains(": the lull: no hit for 10 s (", StringComparison.Ordinal) && l.Contains(" hit her ", StringComparison.Ordinal));
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == state && a.Why.StartsWith("the keeper's fight-back is over: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The owner's rule (docs/autopilot-rules.md, "A lull means no hits"): a creature she left that hits her again is fought. The trip went in a lull with it standing 7 m away; it hits her in the trip's keeper phase, so
    /// she fights back with no station started, and the fight-back holds while its hits go on. When they stop, the fight-back ends at the lull though the creature still stands there, and the trip resumes.
    /// </summary>
    [Fact]
    public void Trip_a_creature_she_left_that_hits_her_again_in_the_keepers_phase_is_fought_and_the_trip_resumes_at_the_lull_with_it_still_near()
    {
        var w = new ApWorld(Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2 });
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w, 7);
        w.Run(autopilot, a => a.State == AutopilotState.Trip); // it stands and does not hit: the trip goes
        Hit(w, "Tusker Guard");
        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.DoesNotContain(w.Lines, l => l.Contains("autopilot trip: station logistics starts", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith(Stops, StringComparison.Ordinal) && l.Contains("a hostile is on her (Tusker Guard hit her ", StringComparison.Ordinal));
        var lastHit = w.Now;
        var until = w.Now + 30;
        var next = w.Now + 3;
        w.Run(autopilot, a => w.Now >= until, 8000, _ =>
        {
            if (w.Now >= next && w.Now < until - 3)
            {
                (next, lastHit) = (w.Now + 3, w.Now);
                Hit(w, "Tusker Guard"); // it hits her every 3 s, then stops
            }
        });
        Assert.Equal(AutopilotState.Fight, autopilot.State); // its hits hold the fight-back
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot keeper: the fight-back is over after ", StringComparison.Ordinal));

        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("autopilot trip: station logistics starts", StringComparison.Ordinal)));
        Assert.True(w.Now - lastHit < HostileWatch.AttackQuietSeconds + 3, $"the trip resumed {w.Now - lastHit:0.#} s after the last hit, with the creature still near"); // the lull, not its leaving
        Assert.True(w.Trip.View.State.Objects.TryGet(Guard, out _));
        FoughtBackAndResumed(w, arrows, AutopilotState.Trip);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot keeper: the fight-back is over after ", StringComparison.Ordinal) && l.Contains("(Tusker Guard hit her 10", StringComparison.Ordinal));
    }

    [Fact]
    public void Trip_an_attack_alone_with_no_creature_in_reach_stops_the_keeper_and_the_fight_ends_when_the_attacks_stop()
    {
        var w = new ApWorld(Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2 });
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("autopilot trip: station logistics starts", StringComparison.Ordinal)));

        FoughtBackAndResumed(w, arrows, AutopilotState.Trip);
    }

    /// <summary>A world on the ground whose vitals are read (each maximum 100), as the health-floor test makes it.</summary>
    private static void ReadVitals(ApWorld w)
    {
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
    }

    private static void Vital(ApWorld w, ref byte sequence, uint id, uint points) => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++sequence, id, points));

    [Fact]
    public void Buff_the_real_keepers_pass_on_the_ground_is_halted_by_name_and_the_state_resumes()
    {
        ApWorld? world = null;
        var w = new ApWorld(Den, output, atHome: false) { KeeperMaker = c => new VitalsKeeper(world!.Trip.View, c.Spells, new VitalsOptions(), c.Log) };
        world = w;
        ReadVitals(w);
        byte sequence = 0;
        Vital(w, ref sequence, 6, 1); // no mana: the buff's need puts the keeper to work
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Buff);
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("vitals: needs ", StringComparison.Ordinal)), 40);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Contains(w.Lines, l => l.Contains("vitals: pass halted: a hostile is on her (Male Tusker hit her ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("autopilot buff: station buff starts", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Buff);
        FoughtBackAndResumed(w, arrows, AutopilotState.Buff);
    }

    [Fact]
    public void Upkeep_the_heal_in_place_fights_back_first_then_resumes_and_ends_as_ever()
    {
        var w = new ApWorld(Temple, output, atHome: false);
        ReadVitals(w);
        byte sequence = 0;
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        Vital(w, ref sequence, 2, 20); // under the upkeep's floor
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep);
        Vital(w, ref sequence, 2, 60); // the heal is under way, over the ground's retreat line: under it the retreat rule decides (AutopilotRetreatTests)
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        Vital(w, ref sequence, 2, 100); // the fight's own heal
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep);
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("the keeper restored the health", StringComparison.Ordinal)));

        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Upkeep && a.Why == "the keeper's fight-back is over: the heal in place resumes");
    }

    [Fact]
    public void Travel_a_recovery_home_on_the_ground_fights_back_first_then_goes_home()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var failed = false;
        w.Factory.FailWith = spec =>
        {
            if (spec.Kind != StationKinds.DenFight || failed)
            {
                return null;
            }

            failed = true;
            return "scripted";
        };
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Travel);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        w.Run(autopilot, a => a.State == AutopilotState.Travel);

        FoughtBackAndResumed(w, arrows, AutopilotState.Travel);
        Assert.Equal(2, w.Factory.Made.Count(s => s.Kind == StationKinds.RecallHome)); // made again from its start; the first never ran
    }

    [Fact]
    public void Buff_a_hostile_before_the_ground_pass_fights_back_first_then_the_pass_runs()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Buff);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        w.Run(autopilot, a => a.State == AutopilotState.Buff);

        FoughtBackAndResumed(w, arrows, AutopilotState.Buff);
    }

    [Fact]
    public void Upkeep_a_hostile_before_the_upkeeps_station_fights_back_first_then_the_upkeep_resumes()
    {
        var w = new ApWorld(Den, output, atHome: false);
        ArmourBuffLedger.For(w.Trip.View.State).MarkSeeded(); // every wanted line is under its margin in the scripted world
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep);

        FoughtBackAndResumed(w, arrows, AutopilotState.Upkeep);
    }

    [Fact]
    public void Death_a_resumed_death_stations_phase_on_the_ground_fights_back_first_then_the_station_runs()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions(), seed: new AutopilotSeed(1, 0, PendingDeath: new DeathTally()));
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Death);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        w.Run(autopilot, a => a.State == AutopilotState.Death);

        FoughtBackAndResumed(w, arrows, AutopilotState.Death);
    }

    [Fact]
    public void Death_a_scripted_death_is_left_alone_it_is_there_to_die()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions { TestDeath = true });
        w.Run(autopilot, a => a.State == AutopilotState.Death);
        Hit(w);
        w.Run(autopilot, a => a.State != AutopilotState.Death, 400);

        Assert.DoesNotContain(w.Lines, l => l.StartsWith(Stops, StringComparison.Ordinal));
    }

    [Fact]
    public void Fight_a_hostile_in_the_fights_own_phase_starts_it_at_once_and_no_state_waits()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        Hit(w);
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("autopilot fight: station den-fight starts", StringComparison.Ordinal)));
        var until = w.Now + 20;
        w.Run(autopilot, a => w.Now >= until);

        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Fight && a.Why.Contains("the fight starts at once (D88)", StringComparison.Ordinal));
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (keeper-fight-back)", StringComparison.Ordinal));
    }

    /// <summary>A station that fails on a refused cast for mana, so the recovery table starts its mana dance.</summary>
    private sealed class ManaRefused(ApWorld w, string name) : IStationRun
    {
        public string Name => name;

        public string Stage => "scripted";

        public string? Failure { get; private set; }

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => false;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (Failure is null)
            {
                var outcome = new ActionOutcome(ActionOutcomeKind.Refused, 0, "not enough mana: the cast needs more", ActionReason.NotEnoughMana);
                w.Trip.Vendor.H.ActionLog.Add(new ActionLogEntry(9000 + session.ActionLog.Total, ActionKind.SetCombatMode, ActionSource.Automation, "test", outcome, 0, 0));
                Failure = "cast: " + outcome.Kind + ": " + outcome.Detail;
            }

            return ScenarioStatus.Failed;
        }

        public string VerdictFields() => string.Empty;
    }

    [Fact]
    public void M6_7_finish_the_recoverys_mana_dance_gives_way_to_a_hostile_and_the_state_resumes()
    {
        ApWorld? world = null;
        var w = new ApWorld(Den, output) { KeeperMaker = c => new VitalsKeeper(world!.Trip.View, c.Spells, new VitalsOptions(), c.Log) };
        world = w;
        ReadVitals(w);
        byte sequence = 0;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Logistics)
            {
                return null;
            }

            Vital(w, ref sequence, 6, 1); // the mana is gone as the station starts, so the fix has a dance to do
            return new ManaRefused(w, spec.Name);
        };
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2 });
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, _ => w.Lines.Any(l => l.StartsWith("autopilot recovery: reason=NotEnoughMana fix=mana-dance after", StringComparison.Ordinal)));
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Contains(w.Lines, l => l.StartsWith(Stops + " the recovery's mana dance (reason=NotEnoughMana) of the trip state", StringComparison.Ordinal) && l.Contains("the fix and its retry are dropped", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("fix=mana-dance done", StringComparison.Ordinal));
        Assert.Equal(AutopilotPlain.AttackedOnHerWay, autopilot.Plain.Why); // the panel says why she fights in the middle of her trip
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Trip && a.Why.StartsWith("the keeper's fight-back is over: ", StringComparison.Ordinal));

        // The story tells the trip once: the fight-back is not her coming back to the ground, and the trip's resume is not a second leaving.
        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        output.WriteLine(string.Join(Environment.NewLine, story));
        Assert.Single(story, l => l.StartsWith("Left ", StringComparison.Ordinal));
        Assert.StartsWith("Left ", story[0], StringComparison.Ordinal); // the newest line: nothing was added after the trip began
    }

    /// <summary>A station standing in a wait, then done.</summary>
    private sealed class WaitingRun(string name, string? waiting) : IStationRun, IStationWait
    {
        public string? Waiting => waiting;

        public string Name => name;

        public string Stage => "wait";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => true;

        public ScenarioStatus Step(IGameSessionView session, double now) => ScenarioStatus.Running;

        public string VerdictFields() => string.Empty;
    }

    [Fact]
    public void A_stations_wait_ends_by_name_on_a_ground_and_the_station_runs_again_from_its_start()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var made = 0;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : ++made == 1 ? new WaitingRun(spec.Name, "the buff pass's mana wait") : new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "buffs=24/24");
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Buff && a.CurrentRun is not null);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Contains(w.Lines, l => l.StartsWith(Stops + " the buff pass's mana wait in the buff station of the buff state", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Buff);
        FoughtBackAndResumed(w, arrows, AutopilotState.Buff);
        Assert.Equal(2, made);
    }

    [Fact]
    public void A_station_at_work_is_left_alone()
    {
        var w = new ApWorld(Den, output, atHome: false);
        w.Factory.Script = spec => spec.Kind == StationKinds.Buff ? new WaitingRun(spec.Name, null) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Buff && a.CurrentRun is not null);
        Hostile(w);
        Hit(w);
        var until = w.Now + 5;
        w.Run(autopilot, a => w.Now >= until);

        Assert.Equal(AutopilotState.Buff, autopilot.State);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(Stops, StringComparison.Ordinal));
    }

    /// <summary>
    /// The r6 shape (cache/m6/sprint/run-fresh-m6r6/one-window.log, 2026-12-07 13:46:53.368 to 13:47:38.961 UTC): the buff bot's trip went in a lull with a Tusker Redeemer 7.1 m away whose last hit was 22 s old; the trip's
    /// keeper read it in reach and fought back with the loot held, the Redeemer hit back, and after 46 s she left by Lifestone Recall with two kills unlooted. Now the keeper reads the trip's own lull: no fight-back starts, the
    /// trip's station runs, and no urgent recall comes. Had a fight-back started, the creature hits back every 3 s, as the Redeemer did, so the old reads reach the 45 s cap's recall here.
    /// </summary>
    [Fact]
    public void A_creature_near_her_whose_last_hit_is_older_than_the_quiet_starts_no_fight_back_when_the_trip_goes_and_no_recall_at_the_cap()
    {
        var w = RecallReady(out var autopilot); // the forced trip after two kills; Lifestone Recall payable, as hers was
        var hold = true;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? new ScriptedRun(spec.Name, _ => hold ? null : ScenarioStatus.Succeeded, () => "sold=3 bought=2") : null;
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w, 7.1f);
        Hit(w, "Tusker Guard"); // it hit her once, then only stands
        var hitAt = w.Now;
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.True(w.Now - hitAt >= HostileWatch.AttackQuietSeconds, $"the trip went {w.Now - hitAt:0.#} s after the hit"); // in the lull

        var began = w.Now;
        var next = 0.0;
        w.Run(autopilot, _ => w.Now >= began + AutopilotScenario.KeeperTripLullSeconds + 10, 8000, _ =>
        {
            if (autopilot.State == AutopilotState.Fight && w.Now >= next)
            {
                next = w.Now + 3;
                Hit(w, "Tusker Guard"); // a fight-back would wake it
            }
        });

        Assert.Equal(AutopilotState.Trip, autopilot.State);
        Assert.DoesNotContain(arrows, a => a.From == AutopilotState.Trip && a.To == AutopilotState.Fight);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(Stops, StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("autopilot trip: station logistics starts", StringComparison.Ordinal));
        Assert.True(w.Trip.View.State.Objects.TryGet(Guard, out _)); // it still stands there
        hold = false;
    }

    [Fact]
    public void An_attacker_on_her_has_no_cap_the_fight_stands_until_she_is_quiet()
    {
        var w = new ApWorld(Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2 });
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Hostile(w);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        var until = w.Now + AutopilotScenario.KeeperTripLullSeconds + 20;
        var next = w.Now;
        w.Run(
            autopilot,
            a => w.Now >= until,
            perFrame: _ =>
            {
                if (w.Now >= next)
                {
                    next = w.Now + 3;
                    Hit(w);
                }
            });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot keeper: the fight-back is over after ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_forced_trip_waits_for_the_lull_by_name_and_goes_at_the_lull()
    {
        var w = new ApWorld(Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2 });
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w);
        var until = w.Now + 90; // far past the two kills
        var next = 0.0;
        w.Run(autopilot, a => w.Now >= until, 8000, _ =>
        {
            if (w.Now >= next)
            {
                next = w.Now + 3;
                Hit(w); // an attacker on her every 3 s: no lull
            }
        });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Single(w.Lines, l => l.StartsWith("autopilot fight: the trip waits for the lull: the forced trip: Male Tusker hit her ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (forced-trip)", StringComparison.Ordinal));

        w.Run(autopilot, a => a.State == AutopilotState.Trip); // the hits stop: the lull, with the guard still near
        Assert.Contains(w.Lines, l => l.Contains("stop asked (forced-trip)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_creature_that_only_stands_in_reach_and_never_hits_does_not_hold_a_forced_trip()
    {
        // Sprint 20, 14:25 to 14:28 UTC: a tusker she could not hit stood 14.6 m away without an attack notice and held the buff bot's trip for 3 min.
        var w = new ApWorld(Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2 });
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w);
        w.Run(autopilot, a => a.State == AutopilotState.Trip);

        Assert.Equal(AutopilotState.Trip, autopilot.State);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot fight: the trip waits for the lull: ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("stop asked (forced-trip)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_stop_still_waits_while_a_creature_stands_in_reach_though_no_hit_lands()
    {
        var w = new ApWorld(Den, output);
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w);
        autopilot.RequestStop("test");
        var until = w.Now + 30;
        w.Run(autopilot, _ => w.Now >= until, 2000);

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Single(w.Lines, l => l.StartsWith("autopilot fight: the stop (request:test) waits for the lull, at most 120 s: Tusker Guard 0x80000BD1 at 6 m (reach 20 m); no hit heard on her", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (stop-rule)", StringComparison.Ordinal));

        Gone(w);
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("stop asked (stop-rule)", StringComparison.Ordinal)), 200);
        Assert.Contains(w.Lines, l => l.Contains("stop asked (stop-rule)", StringComparison.Ordinal));
    }

    [Fact]
    public void The_counters_trip_for_the_taper_waits_for_the_lull_by_name_when_her_way_home_is_not_payable()
    {
        var ground = GroundCatalog.Get(Den);
        var low = AutopilotRig.TaperLine(ground);
        var lowered = false;
        var w = new ApWorld(Den, output, atHome: false, onKill: (world, _) => // the fight uses the line up with a hostile on her
        {
            if (!lowered)
            {
                lowered = true;
                Hostile(world);
                world.SetHeld(low.Wcid, low.TripUnder - 1);
            }
        });
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => lowered);
        var until = w.Now + 60;
        var next = 0.0;
        w.Run(autopilot, a => w.Now >= until, 8000, _ =>
        {
            if (w.Now >= next)
            {
                next = w.Now + 3;
                Hit(w);
            }
        });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Single(w.Lines, l => l.StartsWith(Urgent, StringComparison.Ordinal) && l.Contains("Male Tusker hit her ", StringComparison.Ordinal) && l.Contains("she fights on and the trip waits for the lull", StringComparison.Ordinal)); // no recall in the book: the trip waits
        Gone(w);
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.Contains(w.Lines, l => l.Contains("stop asked (logistics-trip)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_counters_trip_the_lull_holds_is_recorded_with_its_hold_since_it_first_stood_and_cleared_when_it_goes()
    {
        var ground = GroundCatalog.Get(Den);
        var low = AutopilotRig.TaperLine(ground);
        var lowered = false;
        var w = new ApWorld(Den, output, atHome: false, onKill: (world, _) =>
        {
            if (!lowered)
            {
                lowered = true;
                Hostile(world);
                world.SetHeld(low.Wcid, low.TripUnder - 1);
            }
        });
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => lowered);
        Assert.Null(autopilot.TripNow); // nothing was due before the line ran low

        const double HeldSeconds = 30; // the scripted world's bound on the hold: an attacker on her every 3 s
        var until = w.Now + HeldSeconds;
        var next = 0.0;
        var firstSince = double.NaN;
        w.Run(autopilot, a => w.Now >= until, 8000, _ =>
        {
            if (w.Now >= next)
            {
                next = w.Now + 3;
                Hit(w);
            }

            if (double.IsNaN(firstSince) && autopilot.TripNow is { } seen)
            {
                firstSince = seen.Since;
            }
        });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        var call = Assert.IsType<TripCall>(autopilot.TripNow);
        Assert.Equal((TripHold.Lull, LogisticsCause.StockLow, low.Wcid), (call.Hold, call.Verdict.Cause, call.Verdict.Line?.Wcid ?? 0));
        Assert.Equal(firstSince, call.Since); // the same trigger under the same hold keeps the clock it first stood at
        Assert.True(call.At - call.Since >= HeldSeconds - (2 * AutopilotScenario.CounterCheckSeconds), $"checked from {call.Since} to {call.At}");

        Gone(w);
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.Contains(w.Lines, l => l.Contains("stop asked (logistics-trip)", StringComparison.Ordinal));
        Assert.Null(autopilot.TripNow); // the order carries it from here
    }

    /// <summary>A level up run on the outskirts whose first kill burns a stock line under its stop line (sold at home, so a trip restocks it) with an attacker on her; every scrivener's line known, so nothing else calls a trip.</summary>
    private ApWorld Climber(bool payable, out AutopilotScenario autopilot, out Func<bool> burned, RecallDanceMode? dance = null)
    {
        const string Outskirts = "holtburg-outskirts";
        var ground = GroundCatalog.Get(Outskirts);
        var low = ground.Supplies.Stock.First(l => !ground.IsCarried(l.Wcid) && l.StopUnder > 0);
        var done = false;
        var w = new ApWorld(Outskirts, output, atHome: false, onKill: (world, kills) =>
        {
            if (kills >= 2 && !done)
            {
                done = true;
                Hit(world);
                world.SetHeld(low.Wcid, low.StopUnder - 1);
            }
        })
        {
            Spells = new Dictionary<uint, SpellInfo> { [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 0 } },
        };
        w.Level(5);
        w.Quests = new QuestTimers("Keeper");
        w.Quests.Complete(QuestCatalog.Get("worcer-heirlooms"), DateTimeOffset.UnixEpoch, QuestTimers.HowReply); // M6 8 B2a: level 5 is in the band of the first two ladder errands (worcer-heirlooms, nen-ai-pet-drudge); recorded done, as this rig has no quest station (the errand is LadderErrandTests' subject)
        w.Quests.Complete(QuestCatalog.Get("nen-ai-pet-drudge"), DateTimeOffset.UnixEpoch, QuestTimers.HowReply);
        w.Quests.Complete(QuestCatalog.Get("monroe-stipend"), w.Trip.View.Clock.Time.GetUtcNow(), QuestTimers.HowItem);
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        foreach (var spell in ScrivenerCatalog.Default.Spells)
        {
            book.Learn(spell.SpellId);
        }

        book.Learn(RecallHome.LifestoneRecallSpell);
        w.Prime = c => c.Facts.LifestoneRecallUnavailable = !payable;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        autopilot = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, Minutes = 30, GroundRules = dance is { } d ? AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse($"[Settings]{Environment.NewLine}recall_dance = {d.ToString().ToLowerInvariant()}{Environment.NewLine}").Settings) : null });
        w.Factory.RecallNeeds = new RecallHomeStation().Needs;
        burned = () => done;
        return w;
    }

    [Fact]
    public void A_stop_line_with_an_attacker_on_her_takes_lifestone_recall_by_name_with_no_keepers_pass_and_the_trip_runs_from_home()
    {
        var w = Climber(payable: true, out var autopilot, out var burned);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        var next = 0.0;
        w.Run(
            autopilot,
            a => a.State == AutopilotState.Trip && arrows.Any(t => t.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal)),
            8000,
            _ =>
            {
                if (burned() && autopilot.State == AutopilotState.Fight && w.Now >= next)
                {
                    next = w.Now + 3;
                    Hit(w);
                }
            });

        Assert.Contains(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal) && l.Contains("Lifestone Recall is payable", StringComparison.Ordinal));
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
        Assert.Contains(RecallHomeStation.StationName, Kinds(w));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(Stops, StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("buff refresh: leave asked", StringComparison.Ordinal));
        Assert.Equal(AutopilotState.Trip, autopilot.State);
        Assert.Contains(arrows, a => a.To == AutopilotState.Trip && a.Why == "the trip again after it was cut");
        Assert.Equal(JourneyPlans.TripForced, w.Factory.Made.Last(s => s.Kind == StationKinds.Logistics).Arguments[JourneyPlans.TripArgument]); // the stop line is what it restocks
    }

    /// <summary>
    /// The urgent recall's station finds her mana under its share (it was paid when the leave was decided, then a drain took it; scripted: the mana is set to 1 once the urgent trip begins), with an attacker on her and no drink held: the recall is never
    /// cast unpaid (ACE refuses a cast whose cost is over the mana held: <c>Player.CalculateManaUsage</c>, <c>Player_Magic.cs</c>). Off: the station fails as before. Report: it says what it would press. On: she presses Lifestone Recall again, no fight-back (the owner, 2026-12-09).
    /// </summary>
    [Theory]
    [InlineData(RecallDanceMode.Off, false, false)]
    [InlineData(RecallDanceMode.Report, false, true)]
    [InlineData(RecallDanceMode.On, true, false)]
    public void The_urgent_recall_whose_mana_is_gone_answers_by_the_recall_dance_mode(RecallDanceMode mode, bool presses, bool reportLine)
    {
        var w = Climber(payable: true, out var autopilot, out var burned, mode);
        var r = w.Trip.Vendor.H.R;
        byte sequence = 0;
        var next = 0.0;
        var seen = double.NaN;
        autopilot.StateChanged = t =>
        {
            if (t.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal))
            {
                r.Reducer.OnPrivateUpdate(r.Context, new PrivateUpdateMsg(PrivateUpdateKind.VitalCurrent, ++sequence, 6, 1, default, default, default)); // 6 is the mana: drained as the urgent run begins, applied now, before its station reads the need
            }
        };
        w.Run(
            autopilot,
            _ => !double.IsNaN(seen) && w.Now >= seen + 30,
            8000,
            _ =>
            {
                if (double.IsNaN(seen) && w.Lines.Any(l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal) && l.Contains("Lifestone Recall is payable", StringComparison.Ordinal)))
                {
                    seen = w.Now;
                    w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdatePropertyInt(++sequence, CombatModes.Property, CombatModes.Magic)); // the scripted world holds no wand to switch with: she stands in the magic stance the fight left her in
                }

                if (w.Now >= next && burned() && (double.IsNaN(seen) || w.Now < seen + 20))
                {
                    next = w.Now + 3;
                    Hit(w);
                }
            });

        Assert.False(double.IsNaN(seen), "the urgent trip was decided");
        Assert.DoesNotContain(w.Lines, l => l.Contains("she fights back (M5 D88), then the way home resumes", StringComparison.Ordinal) && l.Contains("the recall-home station's need mana does not hold", StringComparison.Ordinal));
        Assert.Equal(presses, autopilot.RecallPressesSent > 0);
        Assert.Equal(reportLine, w.Lines.Any(l => l.Contains("would press Lifestone Recall again", StringComparison.Ordinal) && l.Contains("recall_dance is report", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_stop_line_with_lifestone_recall_not_payable_fights_on_by_name_and_the_trip_waits_for_the_lull()
    {
        var w = Climber(payable: false, out var autopilot, out var burned);
        var next = 0.0;
        var seen = double.NaN;
        w.Run(
            autopilot,
            _ => !double.IsNaN(seen) && w.Now >= seen + 30,
            8000,
            _ =>
            {
                if (burned() && autopilot.State == AutopilotState.Fight && w.Now >= next)
                {
                    next = w.Now + 3;
                    Hit(w);
                }

                if (double.IsNaN(seen) && w.Lines.Any(l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal)))
                {
                    seen = w.Now;
                }
            });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Single(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal) && l.Contains("Lifestone Recall is not payable (refused for components this run)", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (logistics-trip)", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Trip, 2000); // the attacks stop: the lull
        Assert.Equal(AutopilotState.Trip, autopilot.State);
    }

    /// <summary>The Den's forced trip after two kills, with Lifestone Recall in her book and payable: the rig of the fight-back that owes a trip.</summary>
    private ApWorld RecallReady(out AutopilotScenario autopilot, int? tripWait = null, bool payable = true)
    {
        var w = new ApWorld(Den, output) { Spells = RecallSpells };
        LearnRecall(w);
        // Reach the fight via the rig's scripted den recall even when the den also has a walking route.
        w.Trip.Vendor.State.Self.Spellbook.Learn(DenTravelStation.PortalRecallSpell);
        w.Prime += c => c.Facts.LifestoneRecallUnavailable = !payable;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 2, GroundRules = TripWaitRules(tripWait) });
        return w;
    }

    private static readonly IReadOnlyDictionary<uint, SpellInfo> RecallSpells = new Dictionary<uint, SpellInfo> { [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 0 } };

    private static void LearnRecall(ApWorld w)
    {
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        book.Learn(RecallHome.LifestoneRecallSpell);
        w.Prime += c => c.Facts.LifestoneTied = true; // These cases exercise a payable spell, with an established link.
    }

    /// <summary>Her settings file with <c>trip_wait_seconds</c> at <paramref name="seconds"/>, or none when null.</summary>
    private static AutopilotGroundRules? TripWaitRules(int? seconds) => seconds is { } n
        ? AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse($"[Settings]{Environment.NewLine}{AutopilotSettingsFile.TripWaitSecondsKey} = {n}{Environment.NewLine}").Settings)
        : null;

    /// <summary>Runs the fight-back with an attacker on her every 3 s until <paramref name="until"/> holds.</summary>
    private static void Attacked(ApWorld w, AutopilotScenario autopilot, Func<AutopilotScenario, bool> until)
    {
        var next = 0.0;
        w.Run(autopilot, until, 8000, _ =>
        {
            if (autopilot.State == AutopilotState.Fight && w.Now >= next)
            {
                next = w.Now + 3;
                Hit(w);
            }
        });
    }

    [Fact]
    public void A_fight_back_that_owes_a_trip_and_never_gets_a_lull_leaves_by_lifestone_recall_after_its_wait()
    {
        // Try 5 in the Tusker Barracks, 2026-11-26 09:28:32 to 09:48 UTC: the guards never stopped, the trip was owed, and the fight-back burned 286 tapers.
        var w = RecallReady(out var autopilot);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Hostile(w);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        var began = w.Now;
        Attacked(w, autopilot, a => w.Now >= began + AutopilotScenario.KeeperTripLullSeconds - 5);
        Assert.Equal(AutopilotState.Fight, autopilot.State); // inside the wait: she fights on
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal));

        Attacked(w, autopilot, a => arrows.Any(t => t.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal)));
        var left = w.Lines.Single(l => l.StartsWith("autopilot fight: urgent-trip: the fight-back owes a trip (it stands in for the trip state) and no lull came in ", StringComparison.Ordinal));
        Assert.Contains($"({AutopilotScenario.KeeperTripTag})", left, StringComparison.Ordinal);
        Assert.Contains("Lifestone Recall is payable", left, StringComparison.Ordinal);
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (keeper-fight-back)", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.Contains(RecallHomeStation.StationName, Kinds(w));

        // the HUD's story says why she left, in a player's words (docs/session.md section 212)
        var told = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        var said = Assert.Single(told, t => t.EndsWith(AutopilotPlain.NoLullRecall[1..], StringComparison.Ordinal));
        Assert.StartsWith("Left Black Spawn Den: due in town", said, StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(said));
    }

    [Fact]
    public void A_stop_line_in_a_fight_back_leaves_by_lifestone_recall_at_once()
    {
        var ground = GroundCatalog.Get(Den);
        var low = ground.Supplies.Stock.First(l => !ground.IsCarried(l.Wcid) && l.StopUnder > 0);
        var w = RecallReady(out var autopilot);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Hostile(w);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        var began = w.Now;
        w.SetHeld(low.Wcid, low.StopUnder - 1); // the fight-back burns the line under its stop line
        Attacked(w, autopilot, a => arrows.Any(t => t.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal)) || w.Now >= began + AutopilotScenario.KeeperTripLullSeconds);

        Assert.True(w.Now < began + AutopilotScenario.KeeperTripLullSeconds, "the stop line does not wait for the trip's lull");
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: the fight-back: ", StringComparison.Ordinal) && l.Contains("Lifestone Recall is payable", StringComparison.Ordinal));
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
    }

    private const string TripWaitingLine = "autopilot fight: the trip waits for the lull: ";
    private const string Urgent = "autopilot fight: urgent-trip: ";

    private static bool UrgentArrow(IEnumerable<AutopilotTransition> arrows) => arrows.Any(t => t.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));

    /// <summary>The forced trip owed with an attacker on her every 3 s, at the file's limit of 30 s: she waits the limit, then leaves by Lifestone Recall and the trip runs from home.</summary>
    [Fact]
    public void A_forced_trip_that_waited_the_files_limit_for_a_lull_leaves_by_lifestone_recall()
    {
        var w = RecallReady(out var autopilot, tripWait: 30);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w);
        Attacked(w, autopilot, _ => w.Lines.Any(l => l.StartsWith(TripWaitingLine + "the forced trip", StringComparison.Ordinal)));
        var began = w.Now;
        Attacked(w, autopilot, _ => w.Now >= began + 25);
        Assert.Equal(AutopilotState.Fight, autopilot.State); // inside the limit: she fights on
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(Urgent, StringComparison.Ordinal));

        Attacked(w, autopilot, _ => UrgentArrow(arrows));
        Assert.InRange(w.Now - began, 30, 36);
        var wait = Assert.Single(w.Lines, l => l.StartsWith(TripWaitingLine + "the forced trip", StringComparison.Ordinal));
        Assert.Contains(", at most 30 s (trip_wait_seconds)", wait, StringComparison.Ordinal);
        var left = Assert.Single(w.Lines, l => l.StartsWith(Urgent + "the forced trip: no lull came in 30 s (trip_wait_seconds): ", StringComparison.Ordinal));
        Assert.Contains("Lifestone Recall is payable", left, StringComparison.Ordinal);
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("buff refresh: leave asked", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.Contains(RecallHomeStation.StationName, Kinds(w));

        var told = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        var said = Assert.Single(told, t => t.EndsWith(AutopilotPlain.NoLullRecall[1..], StringComparison.Ordinal));
        Assert.Null(AutopilotPlain.Jargon(said));
    }

    /// <summary>The counters' trip for the taper under its line, with an attacker on her every 3 s: the line is the stop line, so she leaves at once by Lifestone Recall and waits for no lull (trip_wait_seconds is for the trips that can wait).</summary>
    [Fact]
    public void The_counters_trip_for_a_taper_line_under_its_trip_line_leaves_at_once_by_lifestone_recall_though_attacked()
    {
        var ground = GroundCatalog.Get(Den);
        var low = AutopilotRig.TaperLine(ground);
        var lowered = false;
        var w = new ApWorld(Den, output, atHome: false, onKill: (world, _) =>
        {
            if (!lowered)
            {
                lowered = true;
                Hostile(world);
                world.SetHeld(low.Wcid, low.TripUnder - 1);
            }
        })
        {
            Spells = RecallSpells,
        };
        LearnRecall(w);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions { GroundRules = TripWaitRules(30) });
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => lowered);
        var began = w.Now;
        Attacked(w, autopilot, _ => UrgentArrow(arrows));
        Assert.InRange(w.Now - began, 0, 10); // not the 30 s of a trip that can wait

        Assert.DoesNotContain(w.Lines, l => l.StartsWith(TripWaitingLine, StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith(Urgent, StringComparison.Ordinal) && l.Contains("Lifestone Recall", StringComparison.Ordinal));
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Assert.Contains(RecallHomeStation.StationName, Kinds(w));
    }

    /// <summary>The recall cannot be paid at the limit: she fights on and says why once, the trip goes at the lull as before.</summary>
    [Fact]
    public void A_trip_whose_wait_ran_the_limit_with_lifestone_recall_not_payable_fights_on_by_name_and_goes_at_the_lull()
    {
        var w = RecallReady(out var autopilot, tripWait: 20, payable: false);
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is not null);
        Hostile(w);
        Attacked(w, autopilot, _ => w.Lines.Any(l => l.StartsWith(TripWaitingLine + "the forced trip", StringComparison.Ordinal)));
        var began = w.Now;
        Attacked(w, autopilot, _ => w.Now >= began + 60);

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Single(w.Lines, l => l.StartsWith(Urgent + "the forced trip: no lull came in 20 s (trip_wait_seconds): ", StringComparison.Ordinal) && l.Contains("Lifestone Recall is not payable (refused for components this run)", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (forced-trip)", StringComparison.Ordinal));
        w.Run(autopilot, a => a.State == AutopilotState.Trip, 2000); // the attacks stop: the lull
        Assert.Equal(AutopilotState.Trip, autopilot.State);
        Assert.Contains(w.Lines, l => l.Contains("stop asked (forced-trip)", StringComparison.Ordinal));
    }

    /// <summary>The fight-back that owes a trip leaves at the file's limit too, in place of its own 45 s: one figure for how long an owed trip waits.</summary>
    [Fact]
    public void A_fight_back_that_owes_a_trip_leaves_at_the_files_limit_in_place_of_its_own_wait()
    {
        var w = RecallReady(out var autopilot, tripWait: 20);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Trip);
        Hostile(w);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        var began = w.Now;
        Attacked(w, autopilot, a => w.Now >= began + 15);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(Urgent, StringComparison.Ordinal));

        Attacked(w, autopilot, a => UrgentArrow(arrows));
        Assert.InRange(w.Now - began, 20, AutopilotScenario.KeeperTripLullSeconds - 5);
        Assert.Single(w.Lines, l => l.StartsWith(Urgent + "the fight-back owes a trip", StringComparison.Ordinal) && l.Contains("Lifestone Recall is payable", StringComparison.Ordinal));
    }

    /// <summary>
    /// The owner, 2026-12-17: under her taper line she leaves at once by the recall, whatever would hold another trip: the minimum stint, and attackers on her. The line is her settings file's, on every ground.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Under_her_taper_line_she_leaves_the_fight_at_once_held_by_nothing(bool attacked)
    {
        var taper = GroundCatalog.Get(Den).Supplies.StockOf(GearKit.PrismaticTaperWcid)!;
        var low = double.NaN;
        var w = new ApWorld(Den, output, atHome: false, onKill: (world, _) =>
        {
            if (double.IsNaN(low))
            {
                low = world.Now;
                if (attacked)
                {
                    Hostile(world);
                }

                world.SetHeld(taper.Wcid, taper.TripUnder - 1);
            }
        })
        {
            Spells = RecallSpells,
            MinStintSeconds = 10_000, // a trip for a line she is not out of waits this long
        };
        LearnRecall(w);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Trip(spec) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, _ => !double.IsNaN(low));
        if (attacked)
        {
            Attacked(w, autopilot, _ => UrgentArrow(arrows));
        }
        else
        {
            w.Run(autopilot, _ => UrgentArrow(arrows));
        }

        Assert.InRange(w.Now - low, 0, 5); // the counters read each second
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("held back by the minimum stint", StringComparison.Ordinal) || l.StartsWith(TripWaitingLine, StringComparison.Ordinal) || l.StartsWith("buff refresh: leave asked", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, false, null, null, true, 60u, 50u, true, "mana 60 of 50 needed, the components held")]
    [InlineData(true, false, true, null, true, 50u, 50u, true, "mana 50 of 50 needed, the components held")]
    [InlineData(false, false, null, null, true, 60u, 50u, false, "not in the book")]
    [InlineData(true, true, null, null, true, 60u, 50u, false, "refused for components this run")]
    [InlineData(true, false, false, null, true, 60u, 50u, false, "the lifestone tie is known false")]
    [InlineData(true, false, null, "1 Prismatic Taper", true, 60u, 50u, false, "the pack is short: 1 Prismatic Taper")]
    [InlineData(true, false, null, null, false, 0u, 50u, false, "the mana is unread")]
    [InlineData(true, false, null, null, true, 49u, 50u, false, "mana 49 under 50")]
    public void The_urgent_recall_is_paid_or_named(bool known, bool unavailable, bool? tied, string? shortOf, bool manaRead, uint mana, uint cost, bool payable, string why) =>
        Assert.Equal((payable, why), ManaWayOut.RecallPayable(known, unavailable, tied, shortOf, manaRead, mana, cost));
}
