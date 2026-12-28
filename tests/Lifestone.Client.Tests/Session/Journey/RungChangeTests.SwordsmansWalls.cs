using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>Which creatures a swordsman's walks keep out of: the rating prices bolts, so his own race answers (<see cref="UnbeatableWalls"/>).</summary>
public sealed partial class RungChangeTests
{
    /// <summary>
    /// A field walked by a swordsman, the creatures beside his way, whose guard reads each alone on him by <paramref name="read"/> (its damage a second, its largest hit, its health and his seconds to kill it). The rating of bolts calls
    /// every class deadly, as it did for him live.
    /// </summary>
    private static (RungRig Rig, JourneyContext Context) SwordsmansField(Func<(double Incoming, double Largest, double Health, double? Kill)> read)
    {
        var (t, context) = CynicFieldRig([(60f, -40f), (60f, 42f), (60f, 60f)], [(0f, 100f), (0f, 100f)]);
        t.R.H.State.Policy = Policies.Swordsman();
        context.Facts.WallDeath = (_, _) => 1;
        context.Facts.WakeRace = (_, _) => WalkingRace();
        context.Facts.WakeRead = (_, _, guid, at, heard, why) =>
        {
            var (incoming, largest, health, kill) = read();
            return new ComingCreature(guid, "Mosswart Cynic", at, heard, incoming, largest, health, kill, why);
        };
        return (t, context);
    }

    /// <summary>The creature as a wall to any walker's next plan.</summary>
    private static bool IsAWall(RungRig t, uint guid)
    {
        var feed = new HostileCreatureFeed(t.R.H.State.Objects, t.R.H.State.Self.Guid);
        var layer = new List<NavCreature>();
        feed.Fill(NavMap.FromCellFrame(t.R.H.State.Self.Position!.Value).Global, 500f, layer);
        var creature = layer.Single(c => c.Guid == guid);
        return creature.Wall > creature.Radius;
    }

    /// <summary>
    /// The figures are a Tusker Guard's on him at level 40 under the buff bot's round (fight-sim matchup 1629: 0.08 health a second, 5 at most, 7.4 s a kill). Live such a camp stood before the way in of his ground: with each of them a
    /// wall no walk there had a plan. The leg on foot makes none of them a wall, and no later walk keeps out of them either.
    /// </summary>
    [Fact]
    public void A_creature_a_swordsman_beats_is_no_wall_of_his_walks_whatever_the_rating_of_bolts_says()
    {
        var (t, context) = SwordsmansField(() => (0.08, 5, 400, 7.4));
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal)).Take(20));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(t.Lines("aggro: wall: "));
        Assert.False(IsAWall(t, StandAgain(t)), trace);
    }

    /// <summary>
    /// One he cannot beat is a wall, and stays one until he is another fighter: with a round of buffs on him it is read again. One the guard cannot read, while his weapon is not known, is no wall and is asked again.
    /// </summary>
    [Fact]
    public void A_creature_he_cannot_beat_is_a_wall_until_his_buffs_change_and_one_not_read_is_asked_again()
    {
        var (deadly, beaten) = ((40.0, 90.0, 4275.0, (double?)300), (0.08, 5.0, 400.0, (double?)7.4));
        var now = deadly with { Item4 = null };
        var (t, context) = SwordsmansField(() => now);
        var lines = new List<string>();
        context.Facts.Walls.Install(t.Session, null, lines.Add);
        var near = StandAgain(t);

        Assert.False(IsAWall(t, near)); // not read: his weapon is not known
        now = deadly;
        t.R.Tick(0.25);
        Assert.True(IsAWall(t, near));
        Assert.Contains(context.Facts.Walls.WalledNow(), w => w.Guid == near);

        now = beaten;
        t.R.Tick(0.25);
        Assert.True(IsAWall(t, near)); // the same man
        t.R.H.State.Self.Qualities.Enchantments = [new EnchantmentDesc(2052, 1, 51, 0, 300, 0, 1800, 1, 0, 0, 0, 0, 0, 0, 0, EnchantmentBucket.Additive)];
        t.R.Tick(0.25);
        Assert.False(IsAWall(t, near));
        Assert.Empty(context.Facts.Walls.WalledNow());
        Assert.Single(lines, l => l.Contains("aggro: wall: 'Mosswart Cynic'", StringComparison.Ordinal));
    }
}
