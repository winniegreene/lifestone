using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Rating;

public sealed partial class SwordsmanPickDatTests
{
    /// <summary>With the dirk or with the sword at a level under the bot's round, "alone" under his own lines with a kit, or as he was in a run of his.</summary>
    private (HerSheet Sheet, RatedBody Body) Him(string who) => who.Split(' ') is [var how, var at] && int.Parse(at, CultureInfo.InvariantCulture) is var level
        ? how switch
        {
            "dirk" => (SwordsmanSheet.Plain(level, fixture.Dats), SwordsmanSheet.Body(level)),
            "sword" => (SwordsmanSheet.At(level, fixture.Dats), SwordsmanSheet.Body(level)),
            _ => SwordsmanSheet.Alone(fixture.Dats, level, kit: true),
        }
        : SwordsmanSheet.Lived(fixture.Dats, who);

    /// <summary>The map's creatures at their places, as his hunt reads them of the server's objects.</summary>
    private static List<WakeCreature> InTheGame(DungeonMap map, SpotHer him)
    {
        var standing = new List<WakeCreature>();
        foreach (var slot in map.Slots.Where(s => him.Kills.GetValueOrDefault(s.Wcid) is not { Attackable: false }))
        {
            var weenie = new WeenieDesc { Header = WeenieHeaderFlags.None, Name = slot.Name, WeenieClassId = slot.Wcid, IconId = 0x06000001, ItemType = HostileCreatureFeed.CreatureItemType, ObjectDescriptionFlags = HostileCreatureFeed.AttackableFlag };
            var physics = new PhysicsDesc { Flags = PhysicsDescFlags.None, State = PhysicsState.None, Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1) };
            var o = new WorldObject(new CreateObjectMsg(0x80000000 + (uint)slot.Id, ModelData.Empty, physics, weenie), isSelf: false, createdAt: 0) { Position = new CellFrame(slot.Cell, new AcFrame(slot.Point, Quaternion.Identity)) };
            Assert.True(HostileCreatureFeed.IsHostile(o, self: 1));
            standing.Add(HostileCreatureFeed.WakeAt(o, o.Position.Value, null, onHer: false));
        }

        return standing;
    }

    /// <summary>
    /// The limit his hunt gets with a ground is in the hunt's own count, so it keeps him from nothing he was promised: every creature of the round is within it, those he goes to and those that come to him by themselves, and he survives the
    /// pull of each. In the picked ground and in his ladder's own, for the sheets of <see cref="Him"/>.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("dirk 5")]
    [InlineData("dirk 10")]
    [InlineData("dirk 12")]
    [InlineData("dirk 20")]
    [InlineData("sword 20")]
    [InlineData("dirk 30")]
    [InlineData("sword 30")]
    [InlineData("dirk 40")]
    [InlineData("sword 40")]
    [InlineData("alone 20")]
    [InlineData("alone 30")]
    [InlineData("alone 40")]
    [InlineData("alone 60")]
    [InlineData("h13-a")]
    [InlineData("h14-own")]
    [InlineData("h19-own")]
    [InlineData("h23-own")]
    public void His_hunt_may_go_to_every_creature_of_the_round_he_was_promised(string who)
    {
        var (him, body) = Him(who);
        var (pick, rated) = Pick(him, body);
        foreach (var ground in new[] { pick.Best!.Key, Rung(him.Level) }.Distinct().Where(key => rated[key].Survives))
        {
            var (map, hunter) = (On(ground).Map.Map!, Hunter(him, body, ground));
            SpotRanking.Rank(map, hunter, 1, null, out var tour);
            var most = pick.HuntPulls![ground];
            Assert.Equal((rated[ground].KillsPerHour, rated[ground].LargestPull), (tour!.KillsPerHour, tour.LargestPull));
            Assert.Equal(most, tour.LargestPull);

            var standing = InTheGame(map, hunter);
            foreach (var stop in tour.Stops)
            {
                var spot = SpotRanking.Score(map, hunter, map.Candidates.Single(c => c.Id == stop.Candidate));
                var comes = SpotRanking.StandingPack(map, hunter with { ReachRule = PackReachRule.Rooms }, spot);
                Assert.All(stop.Hits.Concat(comes).Distinct(), slot =>
                {
                    var pull = WakeReach.PullSize(standing, standing.FindIndex(c => c.Guid == 0x80000000 + (uint)slot));
                    Assert.InRange(pull, 1, most);
                    Assert.Equal((pull, null), SpotRanking.Pull(map, hunter, slot));
                });
            }
        }
    }

    /// <summary>With <c>fight_rated_pulls</c> off his ground is rated with the pulls he dies to as well: four times the kills an hour of the Abode at 38. His hunt gets no limit then.</summary>
    [RequiresDatsFact]
    public void With_the_rule_off_his_ground_is_rated_with_every_pull()
    {
        var (him, body) = Him("h23-own");
        var on = Pick(him, body, key => key == Abode);
        var off = Pick(him with { Swing = him.Swing! with { KeepsToRatedPulls = false } }, body, key => key == Abode);

        Assert.Equal((4, null), (on.Rated[Abode].LargestPull, off.Rated[Abode].LargestPull));
        Assert.Equal((true, false), (on.Pick.HuntPulls!.ContainsKey(Abode), off.Pick.HuntPulls!.ContainsKey(Abode)));
        Assert.True(off.Rated[Abode].KillsPerHour > 3 * on.Rated[Abode].KillsPerHour, $"{off.Rated[Abode].KillsPerHour} with every pull, {on.Rated[Abode].KillsPerHour} with those he survives");
    }
}
