using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class BlockedShotAndLeftReleaseTests
{
    [Theory]
    [InlineData(ShotAnswer.Blocked, true)]
    [InlineData(ShotAnswer.Clear, false)]
    [InlineData(ShotAnswer.NotChecked, false)]
    public void The_shot_verdict_is_shared(ShotAnswer answer, bool blocked) =>
        Assert.Equal(blocked, Skirmish.Blocked(new ShotVerdict(answer, "line")));

    [Theory]
    [InlineData(true, true, double.NaN, 10.0, true)]
    [InlineData(true, true, 9.9, 10.0, true)]
    [InlineData(true, true, 10.1, 10.0, false)]
    [InlineData(true, false, 5.0, 10.0, false)]
    [InlineData(false, true, 5.0, 10.0, false)]
    public void A_creature_left_for_range_is_released_by_an_attack_from_within_its_reach(bool forRange, bool again, double metres, double reach, bool due) =>
        Assert.Equal(due, LeftRelease.IsDue(forRange, again, metres, reach));

    [Fact]
    public void A_notice_releases_both_matching_creatures_when_facing_is_unknown()
    {
        var left = new Dictionary<uint, (string Name, bool ForRange)> { [1] = ("Male Tusker", true), [2] = ("Male Tusker", true), [3] = ("Drudge", true) };
        var told = new List<uint>();
        LeftRelease.Release(left, [], record => (record.ForRange, record.Name == "Male Tusker", 10.0), _ => 4.0, (guid, _) => told.Add(guid));
        Assert.Equal([1u, 2u], told.Order());
        Assert.Equal([3u], left.Keys);
    }

    [Fact]
    public void A_creature_given_up_is_never_released()
    {
        var left = new Dictionary<uint, (string Name, bool ForRange)> { [1] = ("Male Tusker", false) };
        LeftRelease.Release(left, [], record => (record.ForRange, true, 10.0), _ => 1.0, (_, _) => Assert.Fail("released"));
        Assert.Single(left);
    }
}
