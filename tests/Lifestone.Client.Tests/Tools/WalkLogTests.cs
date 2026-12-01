using System.Globalization;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The reader of a climb's log for the walks' fights and the table of cutoffs for the owner's pick (docs/rating.md section 9; <c>tools/fight-sim/RateCheckWalks.cs</c>, plain C#, compiled here). The lines are made up in
/// the skirmish's, the journey runner's, the server's and the ladder's own shapes; the real logs are read by <c>tools\fight-sim.ps1 trivial-history</c>.
/// </summary>
public sealed class WalkLogTests
{
    private const string Lord = "8000A001";
    private const string Other = "8000A002";

    private static string At(double second, string text) =>
        new DateTime(2026, 11, 30, 0, 13, 0, DateTimeKind.Utc).AddSeconds(second).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + " INFO  " + text;

    private static string Station(double second, string text) => At(second, $"[station] [live quest-atlan-wand t={second:0.0}] {text}");

    private static string Begins(double second, string to) => At(second, $"[journey-runner] a leg on foot begins leg=cell-43 to={to} goal=\"0xA66C0000 [83.55 141.65 16.80]\" cell=0xA66C0100 from=0xA8720037 object=null");

    private static string Arrived(double second, double speed) => At(second, $"[journey-runner] the leg arrived leg=cell-43 fields=\"route_m=47.7 run_s=6.3 speed_mps={speed.ToString(CultureInfo.InvariantCulture)} plans=1 replans=0\"");

    private static string RunEnded(double second, string how, double metres, double seconds) =>
        At(second, $"[wayfinding] run ended {how} route_m={metres.ToString(CultureInfo.InvariantCulture)} run_s={seconds.ToString(CultureInfo.InvariantCulture)} speed_mps=7.00 plans=1");

    private static string Stopped(double second, string why) => Station(second, $"travel to to the Minor Smoldering Stone: the walk is stopped: {why}");

    private static string Start(double second, int n, string leg, int health, int max) =>
        Station(second, $"fight-back {n} on the {leg} leg: the walk is stopped; health {health}/{max}, mana 396/396; the way out's reserve none: no mana reserve (M5 D88: always fight back an attacker)");

    private static string Target(double second, string name, string guid) => Station(second, $"fight-back: target '{name}' 0x{guid} at 18.3 m; health 235/235 (no report yet: full); of the group she pulls (M6 aggro reach)");

    private static string Cast(double second, string name, string guid, uint wcid, int health, int max) =>
        Station(second, $"fight-back: cast Ilservian's Flame (the line that hits weenie {wcid} hardest: Ilservian's Flame (2128, fire x1: 158.9 a plain hit) over Dissolving Vortex) at '{name}' 0x{guid} (18.3 m): Confirmed: projectile 0x80005A2E created; health {health}/{max}, mana 380/396");

    private static string Done(double second, int n, string leg, int casts, int kills, int health, int max) =>
        Station(second, $"fight-back {n} on the {leg} leg: done: no attacker left in reach and no step's creature handed over (no attack heard on her in the last 30 s); casts={casts} kills={kills} s=7.7; health {health}/{max}, mana 347/396");

    private static string Melee(double second, string who, int damage, bool critical = false) =>
        At(second, $"[chat] chat line kind=System type=21 text=\"{(critical ? "Critical hit! " : string.Empty)}{who} scratches your upper arm for {damage} point{(damage == 1 ? string.Empty : "s")} of slashing damage!\"");

    private static string Spell(double second, string who, int damage) => At(second, $"[chat] chat line kind=System type=7 text=\"{who} shocks you for {damage} points with Lightning Bolt IV.\"");

    private static string Ladder(double second, int level, string ground, int kills) =>
        At(second, $"[autopilot] [ladder] at=cycle n=2 level={level} rung=armory ground={ground} kills={kills} xp_per_h=9947474 deaths=0 scrolls_bought=10 learned=10 trained=none spent_xp=10161464 quests_done=0 granted=0 walk_s=544 rest_s=30 s=3359 move_on_level=126");

    [Fact]
    public void A_walks_fight_runs_from_the_stop_to_the_walk_going_on_and_counts_the_damage_lines_on_her_in_it()
    {
        var log = WalkLogReader.Parse(
        [
            At(0, "[autopilot] autopilot start: Qwinnie on tusker-armory (minutes=off level=80)"),
            Ladder(1, 72, "tusker-armory", 0),
            Begins(2, "\"where the Minor Smoldering Stone lies\""),
            Melee(5, "Lich Lord", 9), // on the run, before the stop: no fight's
            Stopped(10, "aggro: pull: she stops at the spot she stands inside its disc already (18.3 m from it, its disc 19.1 m)"),
            Start(10, 1, "quest", 263, 263),
            Target(10, "Lich Lord", Lord),
            At(11, "[chat] chat line kind=System type=7 text=\"You incinerate Lich Lord for 181 points with Ilservian's Flame.\""), // hers: not on her
            Melee(12, "Lich Lord", 7),
            Cast(13, "Lich Lord", Lord, 1630, 256, 263),
            Melee(14, "Lich Lord", 1),
            Spell(15, "Lich Lord", 10),
            Melee(16, "Skeleton Lord", 12, critical: true), // one she never aimed at
            At(16.5, "[chat] chat line kind=System type=21 text=\"You evaded Lich Lord!\""),
            Done(17.7, 1, "quest", 2, 1, 250, 263),
            Melee(18, "Skeleton Lord", 3), // after the done line and before the walk goes on: still the fight's cost
            Begins(20, "\"where the Minor Smoldering Stone lies\""),
            Arrived(32, 7.5),
        ]);

        Assert.Equal("Qwinnie", log.Character);
        var fight = Assert.Single(log.Fights);
        Assert.Equal(("quest", "quest-atlan-wand", "where the Minor Smoldering Stone lies", 1, WalkStop.Pull, 72), (fight.Leg, fight.Station, fight.Walk, fight.Number, fight.Why, fight.Level));
        Assert.Equal((263, 263, 250), (fight.HealthMax, fight.HealthStart, fight.HealthLow));
        Assert.Equal((5, 33, 12), (fight.Hits, fight.DamageTaken, fight.LargestHit));
        Assert.Equal((2, 1), (fight.Casts, fight.Kills));
        Assert.Equal(7.7, fight.FightSeconds, 2); // the test's own stamp is cut to the millisecond
        Assert.Equal(10, fight.CostSeconds, 3);
        Assert.Equal(12, fight.WalkSecondsLeft, 3);
        Assert.Equal(7.5, fight.SpeedMetresPerSecond, 3);
        Assert.False(fight.Retreated || fight.Died);
        Assert.Equal([new WalkCreature("Lich Lord", 1630, 1), new WalkCreature("Skeleton Lord", 0, 1)], fight.Creatures);
        Assert.Equal((1, 9, 8 + 12), (log.RunningHits, log.RunningDamage, (int)log.RunningSeconds));
        Assert.Equal([1630u], log.Classes["Lich Lord"]);
    }

    [Fact]
    public void The_seconds_left_of_a_walk_are_the_running_after_the_fight_with_later_fights_left_out()
    {
        var log = WalkLogReader.Parse(
        [
            Begins(0, "entry-front"),
            RunEnded(10, "Cancelled", 70, 10),
            Stopped(10, "'Lich Lord' 0x8000A001 attacked the player and stands 19.0 m away (within 40 m): fight back (M5 D88)"),
            Start(10, 1, "run", 200, 200),
            Target(10, "Lich Lord", Lord),
            Begins(12, "\"a spot with a line\""), // her step for a line is the fight's: no walk going on, and no other walk
            RunEnded(14, "Arrived", 6, 2),
            Arrived(14, 3),
            Done(18, 1, "run", 2, 1, 200, 200),
            Begins(20, "entry-front"), // 5 s of running
            RunEnded(25, "Cancelled", 35, 5),
            Start(25, 2, "run", 200, 200), // no stop line of its own: the stop's why is not read
            Target(25, "Lich Lord", Other),
            Target(26, "Lich Lord", Lord),
            Done(30, 2, "run", 1, 1, 200, 200),
            Start(31, 3, "run", 200, 200), // she fights again where she stands
            Done(33, 3, "run", 0, 0, 200, 200),
            Begins(40, "entry-front"), // 7 s of running to the walk's end: no arrival line, its station took over
            RunEnded(47, "Cancelled", 49, 7),
            Begins(60, "home-lifestone-point"),
            Ladder(70, 55, "tusker-armory", 3),
        ]);

        Assert.Equal(3, log.Fights.Count);
        var (first, second, third) = (log.Fights[0], log.Fights[1], log.Fights[2]);
        Assert.Equal((WalkStop.Attacked, WalkStop.Other), (first.Why, second.Why));
        Assert.Equal((12, 7, 7), (first.WalkSecondsLeft, second.WalkSecondsLeft, third.WalkSecondsLeft));
        Assert.All(log.Fights, f => Assert.Equal(7, f.SpeedMetresPerSecond, 3)); // 154 m in 22 s of the walk's own runs
        Assert.Equal((10, 6, 9), (first.CostSeconds, second.CostSeconds, third.CostSeconds)); // the second's ends at the third's stop
        Assert.Equal(new WalkCreature("Lich Lord", 0, 2), Assert.Single(second.Creatures));
        Assert.Empty(third.Creatures);
        Assert.All(log.Fights, f => Assert.Equal(55, f.Level)); // the level the log says first, for the fights before it
    }

    [Fact]
    public void A_retreat_ends_the_fight_and_the_walk_and_its_stop_lines_metres_stand_for_the_seconds_left()
    {
        var log = WalkLogReader.Parse(
        [
            At(0, "[journey] [live rung-change t=382.9] rung_change: ground=tusker-barracks level=40 route=by-facility-hub hops=5"),
            Begins(1, "entry-front"),
            Stopped(2, "aggro: pull: she stops at the spot 0.0 m along the route"),
            At(2, "[journey] [live rung-change t=383.0] walk stops: the walk to entry-front, stop 1: stop 1, 17 m from the goal: fewer than 3 stops to judge"),
            At(2, "[journey] [live rung-change t=383.0] fight-back 1 on the run leg: the walk is stopped; health 196/196, mana 321/321; the way out's reserve none"),
            At(3, "[journey] [live rung-change t=384.1] fight-back: target 'Tusker Worshipper' 0x800038A7 at 24.6 m; its health as data: 'Tusker Worshipper' 0x800038A7 health 190 of 190"),
            At(17, "[chat] chat line kind=System type=7 text=\"Tusker Worshipper stabs you for 44 points with Force Bolt V.\""),
            At(20.7, "[journey] [live rung-change t=401.7] retreat due on the walk: why=health: health 152/196 is under the retreat line 80% (from the attackers present: 'Tusker Worshipper') with 'Tusker Worshipper' 0x800038A7 attacking"),
            At(21, "[journey] [live rung-change t=401.7] life check before the retreat on the run leg: health=152/196 alive=yes deaths=unread vitae=none cell=0xF07E0040"),
            At(35, "[journey] [live rung-change t=416.6] retreat on run: why=health way=recall from=0xF07E0040 to=0xA9B40019"),
            Begins(90, "entry-front"), // the next try at the same walk is another walk
            Arrived(99, 7),
        ]);

        var fight = Assert.Single(log.Fights);
        Assert.True(fight.Retreated);
        Assert.False(fight.Died);
        Assert.Equal((40, 196, 152, 44, 1), (fight.Level, fight.HealthMax, fight.HealthLow, fight.DamageTaken, fight.Hits));
        Assert.Equal(18.7, fight.FightSeconds, 2);
        Assert.Equal(33, fight.CostSeconds, 3);
        Assert.True(double.IsNaN(fight.WalkSecondsLeft));
        Assert.Equal(17, fight.GoalMetres);
        Assert.Equal(new WalkCreature("Tusker Worshipper", 0, 1), Assert.Single(fight.Creatures));
    }

    [Fact]
    public void A_stop_before_a_walks_first_leg_is_that_walks_fight()
    {
        var log = WalkLogReader.Parse(
        [
            Begins(0, "hub-barracks"),
            Arrived(2, 3),
            At(5, "[play] the server teleported the player cell=0xF07E0040"),
            Start(10, 1, "run", 200, 200), // the plan stopped her where she arrived, before any leg of the walk to the entry
            Target(10, "Tusker Slave", Lord),
            Done(18, 1, "run", 2, 1, 200, 200),
            Begins(20, "entry-front"),
            RunEnded(50, "Arrived", 210, 30),
            Arrived(50, 7),
        ]);

        var fight = Assert.Single(log.Fights);
        Assert.Equal(("entry-front", 30.0, 7.0), (fight.Walk, fight.WalkSecondsLeft, fight.SpeedMetresPerSecond));
    }

    public static TheoryData<string> WalkEnders() => new()
    {
        "[play] the server teleported the player cell=0xF07E0040",
        "[fight] vitals policy: bolt (no fill is due): health 196/196; attackers 1; target 400 next bolt kills 0 %",
    };

    [Theory]
    [MemberData(nameof(WalkEnders))]
    public void A_fight_at_a_portals_front_ends_when_the_portal_takes_her_or_the_grounds_fight_begins(string line)
    {
        var log = WalkLogReader.Parse(
        [
            Begins(0, "entry:tusker-armory"),
            Start(5, 1, "hop", 200, 200),
            Target(5, "Armored Tusker", Lord),
            Done(6, 1, "hop", 0, 0, 200, 200),
            At(9, line),
            Melee(20, "Armored Tusker", 30), // the hunting ground's: no walk's fight is on
        ]);

        var fight = Assert.Single(log.Fights);
        Assert.Equal((0, 4.0), (fight.DamageTaken, fight.CostSeconds));
    }

    [Fact]
    public void A_cycle_holds_the_ladders_numbers_and_the_fights_lines_before_it()
    {
        var log = WalkLogReader.Parse(
        [
            At(0, "[fight] stamina read: Armored Tusker 0x800044E8 (weenie 11540): no appraisal of it was answered yet; assumed 660"),
            At(1, "[cast] fight bolt: try 1 Ilservian's Flame (2128) at 0x800044E8, level 7 of 7, mana 360 of up to 35 (Bolt, Automation)"),
            At(4, "[fight] kill 1: casts=1 (Armored Tusker is incinerated by your assault!)"),
            Ladder(10, 55, "tusker-armory", 116),
            At(11, "[fight] kill 2: casts=2 (Armored Tusker is incinerated by your assault!)"),
        ]);

        var cycle = log.Cycles[0];
        Assert.Equal(("tusker-armory", 55, 116, 3359.0, 544.0, 30.0, 3), (cycle.Ground, cycle.Level, cycle.Kills, cycle.Seconds, cycle.WalkSeconds, cycle.RestSeconds, cycle.FightLines.Count));
        Assert.Equal(1, log.TailKillLines);

        // the kill after the last cycle line: a cycle the log did not close, on that line's ground, with no walk or rest seconds
        Assert.Equal(2, log.Cycles.Count);
        var open = log.Cycles[1];
        Assert.Equal(("tusker-armory" + WalkLogReader.UnclosedMark, 55, 1, 1.0, 0.0, 0.0, 1), (open.Ground, open.Level, open.Kills, open.Seconds, open.WalkSeconds, open.RestSeconds, open.FightLines.Count));
        Assert.Equal([11540u], log.Classes["Armored Tusker"]);
    }

    public static TheoryData<double, int, double, double, double, string[], string[]> Cutoffs() => new()
    {
        // cutoff; fights run past; their live cost's median and worst; seconds saved; the ones that cost the cutoff or more; the ones lost
        { 0.01, 0, double.NaN, double.NaN, 0, [], [] },
        { 0.02, 1, 0, 0, 8, [], [] },
        { 0.05, 2, 0.03, 0.06, 18, ["bites"], [] },
        { 0.10, 3, 0.06, 0.07, 48, [], [] },
        { 0.20, 4, 0.065, 0.30, 78, ["retreat"], ["retreat"] },
    };

    [Theory]
    [MemberData(nameof(Cutoffs))]
    public void A_cutoff_runs_past_the_fights_rated_under_it_and_names_the_ones_that_cost_more_live(double cutoff, int passed, double median, double worst, double seconds, string[] over, string[] lost)
    {
        JudgedWalkFight[] fights =
        [
            new("harmless", 0.015, 0, 8, false, false),
            new("bites", 0.04, 0.06, 10, false, false), // rated under 5 %, cost 6 % live
            new("slow", 0.05, 0.07, 30, false, false), // at a cutoff is not under it
            new("retreat", 0.12, 0.30, 30, true, false),
            new("heavy", 0.40, 0.10, 60, false, false),
            new("no number", double.NaN, 0.5, 99, false, true), // no rating: in no row
        ];

        var row = Assert.Single(TrivialHistory.Table(fights, [cutoff]));
        Assert.Equal((cutoff, passed, seconds), (row.Cutoff, row.Passed, row.SecondsSaved));
        Assert.Equal(median, row.MedianLive, 9);
        Assert.Equal(worst, row.WorstLive, 9);
        Assert.Equal(over, row.Over.Select(f => f.Name));
        Assert.Equal(lost, row.Lost.Select(f => f.Name));
    }
}
