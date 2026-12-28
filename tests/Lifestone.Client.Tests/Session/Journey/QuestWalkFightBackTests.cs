using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 8 G (<c>m6-quest-go-fight-back</c>; M5 D88: she always fights back an attacker): the quest station's walks over a stand-in ACE (<see cref="QuestRig"/>): attacked in mid-walk she stops, fights (<see cref="QuestStepLeg.TravelFightingBack"/>, the station's own fight-back) and the same walk goes on; a walk that cannot go on
/// ends by name; what does not attack her, or stands out of reach, changes nothing. Item 7's night ended with its one death on a walk that had no answer: a Jungle Reaver on the road.
/// </summary>
public sealed class QuestWalkFightBackTests
{
    private const uint Npc = 0x7F68200D;
    private const uint Reaver = 0x80001950;
    private const string ReaverName = "Jungle Reaver";

    private static QuestPlace Room => new(QuestRig.HomeCell, new Vector3(89, 12, 94), "her room");

    private static QuestThing Brighteyes => new(22642, "Brighteyes, the Tailor");

    private static QuestRig Rig()
    {
        var rig = new QuestRig();
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) => rig.Kill(target);
        return rig;
    }

    /// <summary>One go to her room, the range that ends there: the walk is all the run does.</summary>
    private static QuestRun GoRun(QuestRig rig) =>
        new(rig.Context(), QuestRig.Quest("test-go", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Brighteyes", place: Room, target: Brighteyes), QuestRig.Step(1, QuestStepKind.Talk, "her intro", target: Brighteyes)), JourneyPlans.FromHome, null, "0-0");

    /// <summary>The first walk to her room runs until it is stopped, with <paramref name="attacked"/> done on it.</summary>
    private static void FirstWalkAttacked(QuestRig rig, Action attacked)
    {
        var first = true;
        rig.Travel.RunningSteps = r =>
        {
            if (!first || r.Destination.Name != "her room")
            {
                return 0;
            }

            first = false;
            attacked();
            return int.MaxValue;
        };
    }

    private static int WalksToTheRoom(QuestRig rig) => rig.Travel.Requests.Count(r => r.Destination.Name == "her room");

    [Fact]
    public void Attacked_in_mid_walk_she_fights_and_the_same_walk_finishes()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () => rig.Attacker(Reaver, ReaverName, 3f));
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("the walk is stopped: 'Jungle Reaver' 0x80001950 attacked the player and stands 3.0 m away (within 40 m): fight back (M5 D88)"), l => l.Contains("travel to Brighteyes", StringComparison.Ordinal));
        Assert.Contains("cast:", Assert.Single(rig.Events, e => e.EndsWith("@80001950", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Single(rig.Lines("walk fight-back 1: check before: the walk to to Brighteyes is stopped"));
        Assert.Single(rig.Lines("walk fight-back 1: no attacker left; the same walk to to Brighteyes goes on from cell 0x"));
        Assert.Single(rig.Lines("walk fight-back: check after: the walk to to Brighteyes went on after 1 fight-back(s): it arrived"));
        Assert.Equal(2, WalksToTheRoom(rig)); // the same walk, not a new errand
        Assert.Contains(rig.Lines("quest_step: n=0 kind=go"), l => l.Contains(" ok=yes ", StringComparison.Ordinal) && l.Contains(" fought_back=1", StringComparison.Ordinal));
        Assert.Equal(CombatModes.NonCombat, rig.R.H.State.Self.Qualities.CombatMode); // the walk goes on in peace
    }

    private sealed class FixedCheck(params Lifestone.Client.Session.Casting.ShotVerdict[] answers) : Lifestone.Client.Session.Casting.IShotCheck
    {
        private int _next;

        public Lifestone.Client.Session.Casting.ShotVerdict Check(Lifestone.Client.Session.Contracts.IGameSessionView session, uint spellId, uint target) => answers[Math.Min(_next++, answers.Length - 1)];
    }

    private static readonly Lifestone.Client.Session.Casting.ShotVerdict Blocked = new(Lifestone.Client.Session.Casting.ShotAnswer.Blocked, "a ledge");

    private static readonly Lifestone.Client.Session.Casting.ShotVerdict Clear = new(Lifestone.Client.Session.Casting.ShotAnswer.Clear, "open air");

    /// <summary>M6 8 (the long round): the walk's stop and the fight's pick must agree, or they go round until the cap ends the errand.</summary>
    [Fact]
    public void An_attacker_the_shot_rule_dropped_does_not_stop_the_walk_again_from_afar()
    {
        var rig = Rig();
        rig.R.Api.UseShots(new FixedCheck(Blocked));
        var walks = 0;
        rig.Travel.RunningSteps = r =>
        {
            if (r.Destination.Name != "her room")
            {
                return 0;
            }

            walks++;
            if (walks == 1)
            {
                rig.Attacker(Reaver, ReaverName, 6f);
                return int.MaxValue;
            }

            return walks == 2 ? 8 : 0;
        };

        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("walk fight-back 1: check before"));
        Assert.Empty(rig.Lines("walk fight-back 2"));
        Assert.Empty(rig.Lines("fight-back-cap"));
    }

    [Theory]
    [InlineData(6.0, true)]
    [InlineData(3.0, false)]
    [InlineData(1.6, false)]
    public void A_drop_holds_only_while_the_attacker_stands_off(double metres, bool holds)
    {
        var lines = new List<string>();
        var ledger = new Lifestone.Client.Session.Casting.ShotLedger(lines.Add);
        ledger.Drop(Reaver, ReaverName, 0, "a ledge");

        Assert.Equal(holds, ledger.IsDropped(Reaver, 1, metres));
        Assert.Equal(holds, ledger.IsDropped(Reaver, 2)); // back means the drop is over, not only for this look
    }

    [Fact]
    public void A_bolt_from_afar_stops_the_walk_as_a_bite_does()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () =>
        {
            rig.Creature(Reaver, ReaverName, 12f);
            rig.MagicLine(ReaverName + " casts Flame Bolt I on you");
        });
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("attacked by Jungle Reaver (spell cast on the player)"));
        Assert.Single(rig.Lines("walk fight-back 1: no attacker left"));
    }

    [Fact]
    public void A_creature_that_does_not_attack_or_stands_out_of_reach_changes_nothing()
    {
        var quiet = Rig();
        quiet.Travel.RunningSteps = r =>
        {
            quiet.Creature(Reaver, ReaverName, 3f);
            return 20;
        };
        Assert.Equal(ScenarioStatus.Succeeded, quiet.Run(GoRun(quiet)).Status);
        Assert.Empty(quiet.Lines("walk fight-back"));
        Assert.Equal(1, WalksToTheRoom(quiet));

        var far = Rig();
        far.Travel.RunningSteps = r =>
        {
            far.Attacker(Reaver, ReaverName, 60f);
            return 20;
        };
        Assert.Equal(ScenarioStatus.Succeeded, far.Run(GoRun(far)).Status);
        Assert.Empty(far.Lines("walk fight-back"));
        Assert.Equal(1, WalksToTheRoom(far));
    }

    [Fact]
    public void A_walk_she_cannot_resume_recovers_once_and_then_ends_by_name()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () => rig.Attacker(Reaver, ReaverName, 3f));
        var walks = 0;
        rig.Travel.Refuse = r => r.Destination.Name == "her room" && ++walks > 1 ? "no path: the fight carried her off the way" : null;
        var (_, status) = rig.Run(GoRun(rig));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Single(rig.Lines("walk fight-back 1: no attacker left"));
        Assert.Single(rig.Lines("recovery=step-away: the walk to to Brighteyes was refused (no path: the fight carried her off the way)"));
        Assert.Equal(3, WalksToTheRoom(rig)); // cut, resumed and refused, planned once more
        Assert.Contains(rig.Lines("quest: key=test-go"), l => l.Contains(" ok=no ", StringComparison.Ordinal));
    }

    /// <summary>Long round 4: the go to Worcer aimed at his own standing point; his body stopped her 2.1 m short, and the step failed after three plans. A refused walk that leaves her within the use reach of the step's person is in reach.</summary>
    [Fact]
    public void A_refused_walk_that_leaves_her_in_reach_of_the_steps_person_is_in_reach_and_one_out_of_reach_still_ends_by_name()
    {
        var rig = Rig(); // Brighteyes stands 1 m from the room's point, where the walk is refused
        rig.Put(QuestRig.HomeCell, new Vector3(86.5f, 12, 94)); // the body stopped 3.5 m short of her: beyond "in reach already" (2.5 m), within the use reach (5 m)
        rig.Travel.Refuse = r => r.Destination.Name == "her room" ? "stuck after 3 plans: a body on the point" : null;
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(10)));
        Assert.Single(rig.Lines("reach=use: the walk to to Brighteyes was refused (stuck after 3 plans: a body on the point), but its person stands "));
        Assert.Empty(rig.Lines("recovery=step-away"));
        Assert.Equal(1, WalksToTheRoom(rig));

        var far = new QuestRig();
        far.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(150, 12, 94)); // well out of reach
        far.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        far.Travel.Refuse = r => r.Destination.Name == "her room" ? "stuck after 3 plans: a body on the point" : null;
        Assert.Equal(ScenarioStatus.Failed, far.Run(GoRun(far)).Status);
        Assert.Empty(far.Lines("reach=use: the walk to"));
        Assert.Single(far.Lines("recovery=step-away: the walk to to Brighteyes was refused"));
    }

    [Fact]
    public void A_fight_during_which_the_server_moved_her_ends_the_walk_by_name()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () => rig.Attacker(Reaver, ReaverName, 3f));
        rig.CastAt = (_, target) =>
        {
            rig.Kill(target);
            rig.Teleport(0xA9B40001, new Vector3(10, 10, 94));
        };
        var (_, status) = rig.Run(GoRun(rig));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains(rig.Lines("quest: key=test-go"), l => l.Contains(" fail=walk:moved-in-the-fight", StringComparison.Ordinal));
        Assert.Equal(1, WalksToTheRoom(rig)); // never resumed from the wrong place
    }

    /// <summary>A walk stopped again and again where she stands, each fight-back a kill: it gains nothing on its goal, so it ends by name after the long window (<see cref="Lifestone.Client.Session.Vitals.WalkStops"/>).</summary>
    [Fact]
    public void A_walk_stopped_again_and_again_without_gaining_ground_ends_by_name_as_stalled()
    {
        var rig = Rig();
        var next = Reaver;
        rig.Travel.RunningSteps = r =>
        {
            if (r.Destination.Name != "her room")
            {
                return 0;
            }

            rig.Attacker(++next, ReaverName, 3f);
            return int.MaxValue;
        };
        var (_, status) = rig.Run(GoRun(rig));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal(Lifestone.Client.Session.Vitals.WalkStops.LongWindow(AutopilotSettings.DefaultTriesBeforeMovingOn) + 1, WalksToTheRoom(rig));
        Assert.Contains(rig.Lines("walk: fight-back-cap: the walk to to Brighteyes was stopped"), l => l.Contains(": stalled: ", StringComparison.Ordinal));
        Assert.Contains(rig.Lines("quest: key=test-go"), l => l.Contains(" fail=walk:fight-back-cap", StringComparison.Ordinal));
    }

    /// <summary>
    /// Live 2026-12-09 15:42:58-15:44:05 UTC (the walk to the Minor Stinging Stone, a room of Sewer Rats): the notices carry only a name, and each kill forgot every rat of that name, so each fight-back ended after one kill
    /// while the rest bit on, and the stops stalled the walk. Three attackers of one name within melee reach (<see cref="Lifestone.Client.Session.Vitals.RunPast.MeleeReachMetres"/>): the one fight-back kills all three, then the walk goes on.
    /// </summary>
    [Fact]
    public void Three_attackers_of_one_name_are_all_fought_in_the_one_fight_back()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () =>
        {
            rig.Attacker(Reaver, ReaverName, 3f);
            rig.Attacker(Reaver + 1, ReaverName, 4f);
            rig.Attacker(Reaver + 2, ReaverName, 5f);
        });
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.All(new[] { Reaver, Reaver + 1, Reaver + 2 }, guid => Assert.Single(rig.Lines($"fight-back: 'Jungle Reaver' 0x{guid:X8} is dead")));
        Assert.Single(rig.Lines("walk fight-back 1: check before:"));
        Assert.Empty(rig.Lines("walk fight-back 2: check before:"));
        Assert.Equal(2, WalksToTheRoom(rig));
    }

    /// <summary>A hostile in melee reach that sent no notice, of another name than the attacker's, is fought before the fight-back ends: every living hostile at her is an attacker, whatever its name.</summary>
    [Fact]
    public void A_silent_hostile_of_another_name_in_melee_reach_is_fought_before_the_fight_back_ends()
    {
        const uint Rat = 0x80009A9E;
        var rig = Rig();
        FirstWalkAttacked(rig, () =>
        {
            rig.Attacker(Reaver, ReaverName, 3f);
            rig.Creature(Rat, "Sewer Rat", (float)Lifestone.Client.Session.Vitals.RunPast.MeleeReachMetres - 1f);
        });
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("fight-back: 'Jungle Reaver' 0x80001950 is dead"));
        Assert.Single(rig.Lines($"fight-back: 'Sewer Rat' 0x{Rat:X8} is dead"));
        Assert.Single(rig.Lines("walk fight-back 1: check before:"));
        Assert.Empty(rig.Lines("walk fight-back 2: check before:"));
        Assert.Equal(2, WalksToTheRoom(rig));
    }

    /// <summary>A dead attacker's name alone keeps no fight alive: another creature of the name past the reach the bite was heard from and out of melee reach, which never attacked, is not fought, and the walk goes on after the one kill.</summary>
    [Fact]
    public void A_dead_attackers_name_with_no_living_one_in_reach_ends_the_fight_back()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () =>
        {
            rig.Attacker(Reaver, ReaverName, 3f);
            rig.Creature(Reaver + 1, ReaverName, (float)QuestStepLeg.CastRange + 10f);
        });
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("fight-back: 'Jungle Reaver' 0x80001950 is dead"));
        Assert.DoesNotContain(rig.Events, e => e.EndsWith($"@{Reaver + 1:X8}", StringComparison.Ordinal));
        Assert.Single(rig.Lines("walk fight-back 1: no attacker left; the same walk to to Brighteyes goes on"));
        Assert.Equal(2, WalksToTheRoom(rig));
    }

    /// <summary>
    /// Live 2026-11-30 00:13:23-00:16:25 UTC: the walk to the Minor Smoldering Stone was stopped 9 times by Lich Lords, a Shadow Wisp and Monougas, most of them her own pulls; every fight-back killed, her health stayed at 246 of 263
    /// or more and the walk gained ground each time, and the count of 8 ended it. Stopped more often than <see cref="Skirmish.MaxWalkFightBacks"/> while she gains on the goal and kills, the walk goes on and arrives.
    /// </summary>
    [Fact]
    public void A_walk_stopped_more_than_the_count_while_gaining_ground_and_killing_goes_on_and_arrives()
    {
        var rig = Rig();
        var next = Reaver;
        var stops = Skirmish.MaxWalkFightBacks + 3;
        rig.Travel.RunningSteps = r =>
        {
            if (r.Destination.Name != "her room" || stops-- <= 0)
            {
                return 0;
            }

            rig.Put(QuestRig.HomeCell, new Vector3(79 - (5 * stops), 12, 94)); // 5 m nearer the room at each stop
            rig.Attacker(++next, ReaverName, 3f);
            return int.MaxValue;
        };
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Empty(rig.Lines("fight-back-cap"));
        Assert.Equal(Skirmish.MaxWalkFightBacks + 4, WalksToTheRoom(rig));
        Assert.Single(rig.Lines($"walk stops: the walk to to Brighteyes, stop {Skirmish.MaxWalkFightBacks + 3}: gaining: "));
    }

    private const uint Gout = 0x80007AA4;
    private const uint GoutWcid = 21164; // creature-resists.json: ResistFire 0, ResistCold 0.65 (the world database's table)

    /// <summary>The fire line and the cold line in the book and the table (the cold levels the fire levels' data under their own ids and names), a wand in the hand; the scripted caster answers her dance.</summary>
    private static (QuestRig Rig, ushort[] Fire, ushort[] Cold) GoutRig()
    {
        var rig = new QuestRig();
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        var fire = ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id).ToArray();
        var cold = WarSpellData.BoltLineIds["cold"].Take(fire.Length).Select(id => (ushort)id).ToArray();
        for (var i = 0; i < cold.Length; i++)
        {
            rig.Caster.Table[cold[i]] = rig.Caster.Table[fire[i]] with { Id = cold[i], Name = "Frost Bolt " + LevelFloor.Roman[i] };
        }

        rig.Armed([.. fire, .. cold]);
        rig.CasterVitals = true;
        rig.Caster.ManaRegenPerSecond = 0; // the dance, not the regeneration, pays the bolt
        rig.Caster.StaminaRegenPerSecond = 0;
        return (rig, fire, cold);
    }

    private const uint Sneaker = 0x800052B9;
    private const uint SneakerWcid = 940; // Drudge Sneaker, the live log's weenie (try 5, 2026-11-25 22:00:01.496 UTC: "weenie 940")

    /// <summary>The walker's failure as the live log wrote it at 22:01:59.748 UTC (try 5, the Greenmire Cheese walk), naming <paramref name="guid"/>.</summary>
    private static string LaneFailure(uint guid) =>
        $"run 'journey-cell-65' to 0x01540000 [18.29 -57.02 -5.96] in cell 0x01540178 plan 2 rung 0: no path: npc-in-lane:0x{guid:X8}: 0x{guid:X8} (Drudge Sneaker) at 0x01530000 (49.51, 135.72, 0.00), disc 1.16 m stands where the plan cannot go round (waited 3 s and planned once more; the walker never pushes)";

    [Fact]
    public void The_lane_failure_names_the_body_that_stands_in_it()
    {
        Assert.Equal(Sneaker, QuestStepLeg.LaneBlockerIn(LaneFailure(Sneaker)));
        Assert.Equal(0u, QuestStepLeg.LaneBlockerIn("door-closed-timeout: door 0x7860204D did not open"));
        Assert.Equal(0u, QuestStepLeg.LaneBlockerIn("no path: npc-in-lane:0x12"));
        Assert.Equal(0u, QuestStepLeg.LaneBlockerIn(null));
    }

    /// <summary>
    /// Try 5, 2026-11-25 22:01:37 to 22:01:59 UTC (Nen Ai's Pet Drudge, step 8 to the Greenmire Cheese): a Drudge Sneaker a fight-back left standing became a body on the plan, the walker waited for it as for a peaceful NPC, and
    /// the quest failed on <c>npc-in-lane</c>. Now a hostile creature the walker names in the lane is fought, and the same walk goes on.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hostile_creature_in_the_lane_is_fought_and_the_same_walk_goes_on(bool drop)
    {
        var rig = Rig();
        rig.Creature(Sneaker, "Drudge Sneaker", 10f, SneakerWcid); // hostile, not attacking
        var walks = 0;
        var failure = drop
            ? $"run 'journey-cell-20' to object 0x75D483EC plan 1 rung 0: leg-in-a-fight: the Drop drop 0x5D480143>0x5D480111: creature 0x{Sneaker:X8} stands 18.1 m from her, inside its awareness (26.3 m): no jump is taken in a fight; not taken"
            : LaneFailure(Sneaker);
        rig.Travel.Refuse = r => r.Destination.Name == "her room" && ++walks == 1 ? failure : null;
        var run = GoRun(rig);
        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("walk fight-back 1: check before: the walk to to Brighteyes is blocked by 'Drudge Sneaker' 0x800052B9, a hostile creature standing where the plan cannot go round"));
        Assert.Single(rig.Lines("she fights it, then walks on; health"));
        Assert.Single(rig.Lines("travel to Brighteyes: the walk is blocked, the caller's fight-back follows and the same walk goes on: "));
        Assert.Empty(rig.Lines("the stop is skipped")); // the lane's hostile is fought, so no stop is skipped
        Assert.Contains("cast:", Assert.Single(rig.Events, e => e.EndsWith("@800052B9", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Single(rig.Lines("walk fight-back 1: 'Drudge Sneaker' 0x800052B9 is dead; the same walk to to Brighteyes goes on"));
        Assert.Empty(rig.Lines("recovery=step-away"));
        Assert.Equal(2, WalksToTheRoom(rig)); // refused, then the same walk after the fight
        Assert.Contains(rig.Lines("quest_step: n=0 kind=go"), l => l.Contains(" ok=yes ", StringComparison.Ordinal) && l.Contains(" fought_back=1", StringComparison.Ordinal));
        var said = ((IStationSays)run).Said?.Text;
        Assert.Equal("A Drudge Sneaker stood in the only way to Brighteyes: fighting it, then walking on.", said);
        Assert.Null(AutopilotPlain.Jargon(said!));
    }

    /// <summary>
    /// The creature in the lane stands where no fight of hers reaches it: past a drop, or out of range. The fight leaves it, and its body is off the plans of the same walk, which would else be refused again for it.
    /// </summary>
    [Fact]
    public void A_creature_in_the_lane_that_no_fight_reaches_is_no_body_on_the_same_walk()
    {
        var rig = Rig();
        rig.Creature(Sneaker, "Drudge Sneaker", 90f, SneakerWcid);
        var board = rig.R.H.State.Objects.WalkAwareness;
        board.KeepClearOf([Sneaker]);
        rig.Travel.Refuse = r => r.Destination.Name == "her room" && board.IsKeptClear(Sneaker) ? LaneFailure(Sneaker) : null;
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("walk fight-back 1: 'Drudge Sneaker' 0x800052B9 still stands (the fight left it): its body is off this walk's plans"));
        Assert.Equal(2, WalksToTheRoom(rig));

        board.KeepClearOf([Sneaker]); // the next fight-back of the walk ends beside it
        Assert.Equal((false, true), (board.IsKeptClear(Sneaker), Fed()));
        board.ClearRunPast(); // and another walk begins
        board.KeepClearOf([Sneaker]);
        Assert.Equal((true, false), (board.IsKeptClear(Sneaker), Fed()));

        bool Fed() // what a drop or a jump of the walk is told of it (NavRunner.HostileOnHer)
        {
            var seen = new List<NavCreature>();
            new HostileCreatureFeed(rig.R.H.State.Objects, rig.R.H.State.Self.Guid).Fill(NavMap.FromCellFrame(rig.R.H.State.Self.Position!.Value).Global, 200f, seen);
            return Assert.Single(seen, c => c.Guid == Sneaker).RunPast;
        }
    }

    /// <summary>
    /// Her settings file's <c>fight_back_cap</c> is the walk's cap: two hostile creatures stand in the lane one after the other. With no cap named the walk's own (8) fights both; at 1 the walk fights the first, and the
    /// second's refusal is the walker's as for any body (the step skipped, the step-away recovery).
    /// </summary>
    [Theory]
    [InlineData("", 2)]
    [InlineData("[Settings]\nfight_back_cap = 1", 1)]
    public void Her_settings_files_fight_back_cap_bounds_the_fights_in_the_lane(string settings, int fought)
    {
        const uint Second = Sneaker + 1;
        var rig = Rig();
        rig.R.H.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse(settings).Settings);
        rig.Creature(Sneaker, "Drudge Sneaker", 10f, SneakerWcid);
        rig.Creature(Second, "Drudge Sneaker", 12f, SneakerWcid);
        var walks = 0;
        rig.Travel.Refuse = r => r.Destination.Name != "her room" ? null : ++walks switch { 1 => LaneFailure(Sneaker), 2 => LaneFailure(Second), _ => null };
        rig.Run(GoRun(rig));

        Assert.Single(rig.Lines("walk fight-back 1: check before: the walk to to Brighteyes is blocked by 'Drudge Sneaker' 0x800052B9"));
        Assert.Equal(fought - 1, rig.Lines("walk fight-back 2: check before: the walk to to Brighteyes is blocked by 'Drudge Sneaker' 0x800052BA").Count);
        Assert.Equal(fought, rig.Events.Count(e => e.Contains("cast:", StringComparison.Ordinal) && (e.EndsWith("@800052B9", StringComparison.Ordinal) || e.EndsWith("@800052BA", StringComparison.Ordinal))));
    }

    /// <summary>A peaceful NPC in the lane is not fought: the walker's wait and the step-away recovery stand as before.</summary>
    [Fact]
    public void A_peaceful_npc_in_the_lane_is_waited_for_not_fought()
    {
        const uint Crier = 0x7F682011;
        var rig = Rig();
        rig.Npc(Crier, "Town Crier", 1, QuestRig.HomeCell, new Vector3(86, 10, 94), creature: true); // a creature that may not be attacked
        var walks = 0;
        rig.Travel.Refuse = r => r.Destination.Name == "her room" && ++walks == 1 ? LaneFailure(Crier) : null;
        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Empty(rig.Lines("is blocked by"));
        Assert.Single(rig.Lines("travel to Brighteyes: failed, the stop is skipped: ")); // a refusal nobody fights back still says it
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@7F682011", StringComparison.Ordinal));
        Assert.Single(rig.Lines("recovery=step-away: the walk to to Brighteyes was refused (run 'journey-cell-65'"));
        Assert.Equal(2, WalksToTheRoom(rig));
    }
}
