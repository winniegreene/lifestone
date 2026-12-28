using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// The fight-back of a character of the swinging role on the road (<see cref="Skirmish"/>, <c>Skirmish.Swing.cs</c>), through each of its hosts, against the scripted melee of <see cref="HuntScriptRig"/>.
/// </summary>
public sealed partial class SwingFightBackTests(DatSetFixture dats, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IDisposable
{
    private const uint First = 0x80001001, Second = 0x80001002;

    /// <summary>Who holds the fight-back: a trip's walk, a quest's walk, a station's look round before it hurts itself.</summary>
    public enum Host
    {
        Trip,
        Quest,
        Station,
    }

    public static TheoryData<Host> Hosts => new() { Host.Trip, Host.Quest, Host.Station };

    private HuntScriptRig? _rig;

    public void Dispose() => output.WriteLine(_rig?.Tail(600) ?? "no rig");

    private HuntScriptRig On(Host host, Action<HuntScriptRig> ready, bool outdoors = false) =>
        _rig = HuntScriptRig.OnTheRoad((r, context) => RunOf(host, r, context), ready, outdoors: outdoors);

    private static IStationRun RunOf(Host host, HuntScriptRig r, JourneyContext context) => host switch
    {
        Host.Trip => new Walk(context, r.Floors(30)),
        Host.Quest => new QuestRun(context, WalkQuest(r.Floors(30)), JourneyPlans.FromHome, null),
        _ => new HarmHealStation().Start(context),
    };

    private static Quest WalkQuest(CellFrame goal) => QuestRig.Quest(
        "test-go",
        new QuestDone(null, "never said", null),
        null,
        QuestRig.Step(0, QuestStepKind.Go, "the far end", place: new QuestPlace(goal.CellId, goal.Frame.Origin, "the far end")));

    /// <summary>The line that says the host goes on with what the attacker stopped.</summary>
    private static string GoesOn(Host host) => host switch
    {
        Host.Trip => "after fight-back 1: arrived by Run",
        Host.Quest => "quest_step: n=0 kind=go what=the_far_end ok=yes",
        _ => ": the harm begins",
    };

    private static void Slave(HuntScriptRig r, uint guid, double north, double east = 0, uint health = 100, uint? cell = null) =>
        r.PlaceCreature(guid, "Tusker Slave", north, health, HuntScriptRig.TuskerSlave, eastMetres: east, inCell: cell);

    /// <summary>How far off an attacker stands that he must walk to. A trip runs past what hits him from afar and stops only for one that keeps within 5 m (<see cref="RunPast.MeleeReachMetres"/>, centre to centre); he swings from 4 m between the bodies.</summary>
    private static double Off(Host host) => host == Host.Trip ? 4.95 : 12;

    /// <summary>Plays the host until it goes on or ends.</summary>
    private static void Plays(HuntScriptRig rig, Host host, double seconds = 200)
    {
        var on = rig.RunUntil(() => rig.Logged(GoesOn(host)), seconds);
        Clean(rig);
        Assert.True(on, "the host did not go on" + rig.Tail(60));
    }

    /// <summary>What holds in every fight of his: the server never swallowed an attack, and he never walked while it held a target.</summary>
    private static void Clean(HuntScriptRig rig)
    {
        Assert.True(rig.SwallowedAttacks == 0, "an attack was sent while the server held a target" + rig.Tail(60));
        Assert.True(rig.Road.UnderHold == 0, "he walked while the server held a target" + rig.Tail(60));
    }

    /// <summary>The swings, the hits he was told of and the end of each run, from the fight-back's own lines.</summary>
    private static (int Swings, int Hits, string End)[] Runs(HuntScriptRig rig) =>
        [.. rig.Log.Lines.Select(l => RunLine().Match(l)).Where(m => m.Success).Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value))];

    [GeneratedRegex(@"fight-back: swung at .*?: (\d+) swing\(s\), (\d+) hit\(s\) for .*? evaded; (\w+):")]
    private static partial Regex RunLine();

    /// <summary>A walk up to an attacker out of his reach.</summary>
    private static bool WalksUp(TravelRequest walk) => walk.Destination.Location.Name == "a spot with a line";

    /// <summary>What the host last told the player, or null.</summary>
    private static string? Told(HuntScriptRig rig) => (rig.Station as IStationSays)?.Said?.Text;

    /// <summary>A trip's walk to a place on the floor.</summary>
    private sealed class Walk(JourneyContext context, CellFrame goal) : TravelLeg("trip", context), IStationSays
    {
        public (double At, string Text)? Said { get; private set; }

        protected override void SayMove(string sentence) => Said = (S.Clock.Now, sentence);

        protected override IEnumerable<ActionHandle?> Body()
        {
            Stage = "walk";
            foreach (var h in WalkGuarded("run", "trip", "the far end", goal.CellId, goal.Origin, TravelPurpose.Cell, "to the far end"))
            {
                yield return h;
            }
        }
    }

    /// <summary>
    /// His sword does nothing to the attacker (weenie_properties_float 67 of 23082, what a Nubilous Golem takes of fire, is 0), and the dirk in his pack does. No quiet comes while it lives, so he takes the dirk in hand with it on him.
    /// </summary>
    [RequiresDatsTheory]
    [MemberData(nameof(Hosts))]
    public void He_takes_the_weapon_of_his_pack_that_hurts_the_attacker(Host host)
    {
        const uint Fire = 0x10, NubilousGolem = 23082;
        using var rig = On(host, r =>
        {
            r.Session.UseSpellsFrom(dats.Dats);
            r.Session.UseStatTables(null, SkillTableData.Load(dats.Dats));
            r.WeaponShows = SwingRig.Profile(42, 30, 1.05, Fire);
            r.SpareWeapon("Academy Dirk", 12750, SwingRig.Profile(18, 15, 1.0));
            r.PlaceCreature(First, "Nubilous Golem", 3, 100, NubilousGolem);
            r.AttacksPlayer(First);
        });

        Plays(rig, host);

        Assert.Equal([(GameActionTypes.PutItemInContainer, rig.FirstWeapon), (GameActionTypes.GetAndWieldItem, HuntScriptRig.SpareGuid)], rig.HandSends);
        Assert.Equal(1, rig.Kills);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void After_a_rest_lying_down_he_swings_at_an_attacker_at_once(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 3);
            r.AttacksPlayer(First);
            r.HasRestedLyingDown();
        });

        Assert.True(rig.RunUntil(() => rig.Swings > 0, 30), rig.Tail(60));
        Assert.False(rig.Logged("a walk is under way"), rig.Tail(60));
        Plays(rig, host);
    }

    /// <summary>His feet are off the ground for a moment as he stops for an attacker: the swing waits for them, and the attacker is not left for it.</summary>
    [Theory]
    [MemberData(nameof(Hosts))]
    public void Off_the_ground_he_waits_for_his_feet(Host host)
    {
        var up = true;
        using var rig = On(host, r =>
        {
            Slave(r, First, 3);
            r.AttacksPlayer(First);
            r.HasABody(() => !up);
        });
        Assert.True(rig.RunUntil(() => rig.Logged("fight-back: target"), 5), rig.Tail(60));
        rig.Run(1);
        Assert.Empty(rig.Attacks);

        up = false;
        Assert.True(rig.RunUntil(() => rig.Attacks.Count > 0, 1), rig.Tail(60));
        Plays(rig, host);
        Assert.DoesNotContain(Runs(rig), run => run.Swings == 0);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void He_swings_at_an_attacker_until_it_falls_and_goes_on(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 3);
            r.AttacksPlayer(First);
        });

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
        Assert.DoesNotContain(rig.Sends, s => s.Type is GameActionTypes.CastTargetedSpell or GameActionTypes.CastUntargetedSpell);

        // the blow that kills sends no message of a hit (Player_Combat.cs 157 @95ef426d), and the run still ends as a kill
        var (swings, hits, end) = Runs(rig).Last();
        Assert.Equal((nameof(SwingEnd.Killed), swings - 1), (end, hits));
        Assert.Equal(host == Host.Station ? null : "Attacked by a Tusker Slave: swinging at it, then going on.", Told(rig));
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void With_two_on_him_he_keeps_the_one_he_swings_at(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5);
            Slave(r, Second, 1.5, east: 1.5);
            r.AttacksPlayer(First);
            r.AttacksPlayer(Second);
        });

        Plays(rig, host);

        Assert.Equal(2, rig.Kills);
        var targets = rig.Attacks.Select(a => a.Target).ToArray();
        Assert.Equal(2, targets.Zip(targets.Skip(1)).Count(p => p.First != p.Second) + 1); // one change of target: the second only after the first fell
    }

    /// <summary>The hunt's rule for one that runs round him (<see cref="FightSwingTests"/>), in a fight-back.</summary>
    [Theory]
    [MemberData(nameof(Hosts))]
    public void One_that_ran_off_on_the_server_is_not_swung_at_where_its_body_is_still_drawn(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: 300);
            r.PlaceCreature(Second, "Tusker Guard", 1.5, 300, HuntScriptRig.TuskerSlave, eastMetres: 1.5); // its own name: a notice of an attack tells no more of who made it
            r.AttacksPlayer(First);
            r.AttacksPlayer(Second);
        });
        Assert.True(rig.RunUntil(() => rig.Swings == 1, 60), rig.Tail(60));
        var runner = rig.Attacks[^1].Target;
        rig.RunsRound(runner, 9);
        Assert.True(rig.RunUntil(() => rig.Attacks.Count == 2, 60), rig.Tail(60));

        Assert.NotEqual(runner, rig.Attacks[^1].Target);
        Clean(rig);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void An_attacker_that_falls_to_one_blow_with_no_message_is_a_kill(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: 1);
            r.AttacksPlayer(First);
        });

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.Equal([(1, 0, nameof(SwingEnd.Killed))], Runs(rig));
    }

    /// <summary>The way to it goes round no creature that an earlier fight left standing: two behind a closed door shut the plan before the door was reached (the Shoushi Grotto, 0x01F70148).</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void An_attacker_out_of_his_reach_is_walked_up_to(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 0, east: Off(host));
            r.AttacksPlayer(First);
            r.Follows(First, "the far end");
            r.Session.State.Objects.WalkAwareness.KeepClearOf([First]);
        });
        Assert.True(rig.RunUntil(() => rig.Attacks.Count > 0, 60), rig.Tail(60));
        Assert.Equal(0, rig.Session.State.Objects.WalkAwareness.KeptClear);
        Assert.True(SwingReach.Read(rig.Session, First).InReach, rig.Tail(20));
        Assert.Equal("Attacked by a Tusker Slave: walking up to it, to swing at it.", Told(rig));
        Assert.All(new[] { true, false }, walksUp => Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.StopsToFight("Olthoi Eviscerator", walksUp))));

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.Contains(rig.Road.Requests, WalksUp);
        Assert.All(rig.Road.Requests.Where(WalksUp), r => Assert.Equal(First, r.Beside));
    }

    /// <summary>It goes off, slower than he runs. He does not stop at the edge of his reach, where it is gone again before he stands, and the place he walks to keeps up with it.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void An_attacker_that_goes_off_while_he_walks_up_to_it_is_caught_on_the_way(Host host)
    {
        const float MetresAFrame = 0.125f;
        const int Frames = 400;
        using var rig = On(host, r =>
        {
            Slave(r, First, 0, east: Off(host));
            r.AttacksPlayer(First);
            r.Follows(First, "the far end");
        });
        var (moves, astray) = (0, 0.0);
        rig.Road.OnWalk = (walk, _) =>
        {
            if (WalksUp(walk))
            {
                var it = rig.Session.State.Objects.TryGet(First, out var o) ? o.Position!.Value.Frame.Origin : default;
                astray = Math.Max(astray, Vector3.Distance(walk.Destination.Location.Position.Local, it) - Math.Max(SwingHand.MovedMetres, rig.MetresTo(First) / 4));
            }
        };

        Assert.True(rig.RunUntil(() =>
        {
            if (rig.Road.Requests.Exists(WalksUp) && moves++ < Frames)
            {
                rig.MoveCreature(First, new Vector3(MetresAFrame, 0, 0));
            }

            return rig.Swings > 0;
        }, 30), rig.Tail(60));

        Clean(rig);
        Assert.True(moves < Frames, "he came to it only when it stood" + rig.Tail(60));
        Assert.True(astray < SwingReach.StandMetres + (2 * HuntScriptRig.BodyRadius) + 0.5, $"he walked to a place {astray:0.0} m from it" + rig.Tail(60));
        Assert.InRange(rig.Road.Requests.Count(WalksUp), 1, 10);
    }

    /// <summary>Far off, the way to its old place is the way to its new one but for the last of it.</summary>
    [Fact]
    public void The_way_to_an_attacker_far_off_that_moves_is_not_planned_again_at_every_metre()
    {
        using var rig = On(Host.Quest, r =>
        {
            Slave(r, First, 0, east: 14); // a quest answers a blow from within QuestStepLeg.CastRange, 15 m
            r.AttacksPlayer(First);
            r.Follows(First, "the far end");
        });

        // it walks 2 m a second to the side, and he runs 4
        Assert.True(rig.RunUntil(() =>
        {
            if (rig.Road.Requests.Exists(WalksUp))
            {
                rig.MoveCreature(First, new Vector3(0, 0.1f, 0));
            }

            return rig.Attacks.Count > 0;
        }, 30), rig.Tail(60));

        Clean(rig);
        Assert.InRange(rig.Road.Requests.Count(WalksUp), 1, 4); // planned at every metre, it is walked to 5 times
    }

    /// <summary>It keeps ahead of him, and the server cuts his charge off at 15 m each time.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void One_that_two_attacks_in_a_row_bring_no_swing_at_is_left(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 0, east: 3.5);
            r.AttacksPlayer(First);
            r.Follows(First, "the far end");
            r.KeepOff[First] = 5.5; // the server swings with no charge at one within 4 m of touching
        });

        Plays(rig, host);

        Assert.Equal(0, rig.Swings);
        Assert.Equal([First, First], rig.Attacks.Select(a => a.Target));
        Assert.True(rig.Logged("it is fought again only if it attacks her from where he can swing at it"), rig.Tail(60));
    }

    [RequiresDatsTheory]
    [MemberData(nameof(Hosts))]
    public void The_weapon_is_appraised_before_the_first_swing(Host host)
    {
        using var rig = On(host, r =>
        {
            r.Session.UseSpellsFrom(dats.Dats);
            r.Session.UseStatTables(null, SkillTableData.Load(dats.Dats));
            r.WeaponShows = SwingRig.Profile(22, 30, 1.05); // the Sword of Lost Light's (weenie_properties_int 44 and 49, _float 62)
            r.WeaponWeighs(1600);
            Slave(r, First, 1.5);
            r.AttacksPlayer(First);
        });

        Assert.True(rig.RunUntil(() => rig.Attacks.Count > 0, 60), rig.Tail(60));

        Assert.Single(rig.Identified, rig.InHisHand);
        var choice = new SwingChoice(dats.Dats, new RecordingLogSink(), Policies.Swordsman().Swings.Margin).At(rig.Session.State, rig.Session.SkillTable, HuntScriptRig.TuskerSlave).Choice!;
        Assert.Equal((First, (uint)choice.Height, (float)choice.Power), rig.Attacks[0]);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Without_stamina_he_swings_on_with_an_empty_bar(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: 60);
            Slave(r, Second, 1.5, east: 1.5, health: 60);
            r.AttacksPlayer(First);
            r.AttacksPlayer(Second);
            r.LosesHisStaminaDrinks();
            r.HasStamina(3);
        });

        Plays(rig, host);

        Assert.Equal(2, rig.Kills);
        Assert.True(rig.Attacks[0].Power > 0, rig.Tail(60));
        Assert.Equal(0, rig.Attacks[^1].Power);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void One_he_can_not_get_to_is_left_and_no_swing_is_asked_for(Host host)
    {
        using var rig = On(host, r =>
        {
            r.CellAt = at => at.X > 100.5 ? 0 : HuntScriptRig.FloorCell; // it stands across a chasm
            Slave(r, First, 0, east: Off(host), cell: HuntScriptRig.FloorCell);
            r.AttacksPlayer(First);
            r.Follows(First);
        });

        if (host == Host.Station)
        {
            // it keeps its spot, and says what it does when an attacker is left standing
            Assert.True(rig.RunUntil(() => rig.Logged("CHECK FAILED: precondition:hostile-in-reach: 'Tusker Slave' 0x80001001"), 120), rig.Tail(60));
            Clean(rig);
        }
        else
        {
            Plays(rig, host);
        }

        Assert.Empty(rig.Attacks);
        Assert.True(rig.Logged("it is fought again only if it attacks her from where he can swing at it"), rig.Tail(60));
    }

    [Theory]
    [InlineData(Host.Trip, 1.5, 100.6f, true)] // beside him, on the other side of the border
    [InlineData(Host.Quest, 1.5, 100.6f, true)]
    [InlineData(Host.Station, 1.5, 100.6f, true)]
    [InlineData(Host.Trip, 3.5, 101.5f, false)] // near enough, but a swing would carry him over it
    [InlineData(Host.Quest, 3.5, 101.5f, false)]
    [InlineData(Host.Trip, 4.95, 100.5f, false)] // too far, and no floor on his side is near enough
    [InlineData(Host.Quest, 12, 102, false)]
    public void An_attacker_where_the_walk_may_not_go_is_swung_at_only_from_beside_the_border(Host host, double east, float border, bool swings)
    {
        using var rig = On(host, r =>
        {
            r.CellAt = at => at.X > border ? HuntScriptRig.ForbiddenCell : HuntScriptRig.FloorCell;
            Slave(r, First, 0, east: east, cell: HuntScriptRig.ForbiddenCell);
            r.AttacksPlayer(First);
            r.Follows(First);
        });

        Plays(rig, host);

        Assert.Equal(swings, rig.Attacks.Any(a => a.Target == First));
        Assert.Equal(!swings, rig.Lives(First));
        Assert.All(rig.Road.Requests, r => Assert.Equal(HuntScriptRig.FloorCell, r.Destination.Location.Position.CellId));
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_long_fight_is_his_action_and_he_does_not_run_past_it(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: 600);
            r.AttacksPlayer(First);
        });
        Assert.True(rig.RunUntil(() => rig.Attacks.Count > 0, 60), rig.Tail(60));
        var began = rig.Now;

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.True(rig.Now - began > 2 * Skirmish.FightBackDecisionSeconds, rig.Tail(20));
        Assert.False(rig.Logged("runs past"), rig.Tail(60));
    }

    /// <summary>An Armored Tusker (weenie 11540) sleeps in the way; it wakes from 25 m, by the world database. The guard answers that he wins against it.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void In_the_open_he_stops_short_of_a_sleeper_in_the_way_and_goes_up_to_it(Host host)
    {
        using var rig = On(
            host,
            r =>
            {
                r.PlaceCreature(First, "Armored Tusker", 29, 100, 11540, eastMetres: 2);
                var race = new LosingRaceInput(245, 0, 0, 9.4, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on him" };
                r.Journey.Facts.WakeRace = (_, _) => (race, LosingRace.Decide(in race));
                r.Journey.Facts.WakeRead = (_, _, guid, at, heard, why) => new ComingCreature(guid, "Armored Tusker", at, heard, 2.96, 11, 517, 22.6, why);
            },
            outdoors: true);

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.True(rig.Logged("m off with his swings (a swing reaches 4 m; the spots keep within 2.5 m of it)"), rig.Tail(60));
    }

    [Fact]
    public void At_the_bound_of_a_fight_a_way_home_that_outlasts_his_health_is_not_begun_and_he_fights_on()
    {
        using var rig = On(Host.Trip, r =>
        {
            Slave(r, First, 1.5, health: 100_000);
            r.AttacksPlayer(First);
            r.Journey.Facts.WayHomeShort = _ => "his health is gone before the way home is over";
        });

        Assert.True(rig.RunUntil(() => rig.Logged("no way home begins under it now"), 240), rig.Tail(60));
        var swings = rig.Swings;
        Assert.True(rig.RunUntil(() => rig.Swings > swings + 3, 20), rig.Tail(60));
        Assert.False(rig.Logged("why=timeout"), rig.Tail(60));

        rig.Journey.Facts.WayHomeShort = null; // now it lasts: the next bound begins the way home
        Assert.True(rig.RunUntil(() => rig.Logged("why=timeout"), 240), rig.Tail(60));
        Clean(rig);
    }

    [Fact]
    public void One_that_keeps_away_from_him_is_run_past_when_the_window_is_over()
    {
        using var rig = On(Host.Trip, r =>
        {
            Slave(r, First, 0, east: Off(Host.Trip));
            r.AttacksPlayer(First);
            r.Follows(First);
        });

        Plays(rig, Host.Trip);

        Assert.Empty(rig.Attacks);
        Assert.True(rig.Logged("no swing at it in 10 s of this fight-back"), rig.Tail(60));
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_kit_in_the_middle_of_a_run_ends_it_and_he_swings_again_at_the_same_creature(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: 200);
            Slave(r, Second, 1.5, east: 1.5, health: 200);
            r.AttacksPlayer(First);
            r.AttacksPlayer(Second);
            r.RunIsHeld = Guard(r, line: 170);
        });
        Assert.True(rig.RunUntil(() => rig.Swings == 2, 60), rig.Tail(60));
        rig.Run(1); // the kit's motion lasts into the next swing, which finds him busy
        var target = rig.Attacks[^1].Target;
        rig.HitsHim("Tusker Slave", 20);
        Assert.True(rig.RunUntil(() => rig.Attacks.Count == 2, 60), rig.Tail(60));

        Assert.Equal(target, rig.Attacks[^1].Target);
        Plays(rig, host);

        Assert.True(rig.HealthNow().Current > 167, "nothing healed him" + rig.Tail(60));
        Assert.Equal(2, rig.Kills);
        Assert.Contains(Runs(rig), run => run.End == nameof(SwingEnd.Interrupted));
    }

    /// <summary>The vitals guard's part: under <paramref name="line"/> health it uses what the pack holds, and the run waits for it.</summary>
    private static Func<bool> Guard(HuntScriptRig rig, uint line)
    {
        var heal = new FieldHeal(rig.Log, "guard");
        return () =>
        {
            heal.Learn(rig.Session, rig.Now);
            return (heal.Pending || rig.HealthNow().Current < line) && heal.Step(rig.Session, rig.Now, default, "guard");
        };
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void With_too_little_stamina_for_the_fight_he_drinks_and_swings_again(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: 300);
            r.AttacksPlayer(First);
        });
        Assert.True(rig.RunUntil(() => rig.Swings == 1, 60), rig.Tail(60));
        rig.HasStamina(3);

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.True(rig.StaminaDrinks > 0, rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
    }

    [Theory]
    [InlineData(Host.Trip, "fight-back:run:swing-stalled")]
    [InlineData(Host.Quest, "fight-back:quest:swing-stalled")]
    [InlineData(Host.Station, "fight-back 1: ended (swing-stalled: the server did not answer his swings, nor after peace and the stance again")]
    public void A_server_that_answers_no_swing_is_asked_again_after_peace_and_then_the_fight_ends_by_name(Host host, string failure)
    {
        using var rig = On(host, r =>
        {
            r.Deaf = true;
            Slave(r, First, 1.5);
            r.AttacksPlayer(First);
        });

        var ended = rig.RunUntil(() => rig.Logged(failure), 120);

        Clean(rig);
        Assert.True(ended, rig.Tail(60));
        Assert.Equal(1, rig.LineCount("recovery: peace, then the stance again"));
        if (host != Host.Station)
        {
            Assert.Equal(AutopilotPlain.SwingsUnanswered, AutopilotPlain.StopReason("failed:trip:" + JourneyVerdict.Token(rig.Station.Failure!))); // the run's stop as AutopilotScenario names it
        }
    }
}
