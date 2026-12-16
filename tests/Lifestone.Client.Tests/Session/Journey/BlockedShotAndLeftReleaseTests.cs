using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The two folds' owners: <c>Skirmish.AnswerShot</c> (what each fight does with a Blocked shot verdict) and <c>LeftRelease</c> (when a left-alone attacker is fought again). Each fight's current answer is pinned, so a change of one
/// is seen; the answers differ between fights (docs/automation-engine.md, BlockedShotAnswer).
/// </summary>
public sealed class BlockedShotAndLeftReleaseTests
{
    [Theory]
    [InlineData("FightBack", "StepThenLife")]
    [InlineData("GroundFight", "WallStayThenDrop")]
    [InlineData("QuestKill", "WalkOnceThenDrop")]
    [InlineData("QuestSeek", "WalkOnceThenDrop")]
    public void Each_fight_answers_a_blocked_shot_its_own_way(string fightName, string expectedName)
    {
        var fight = Enum.Parse<Skirmish.ShotFight>(fightName);
        var expected = Enum.Parse<Skirmish.ShotMove>(expectedName);
        AssertAnswers(fight, expected);
    }

    private static void AssertAnswers(Skirmish.ShotFight fight, Skirmish.ShotMove expected)
    {
        Assert.Equal(expected, Skirmish.AnswerShot(new ShotVerdict(ShotAnswer.Blocked, "wall"), fight));
        foreach (var other in new[] { ShotAnswer.Clear, ShotAnswer.NotChecked })
        {
            Assert.Equal(Skirmish.ShotMove.Cast, Skirmish.AnswerShot(new ShotVerdict(other, "n/a"), fight));
        }
    }

    [Theory]
    [InlineData(true, true, double.NaN, 10.0, true)]
    [InlineData(true, true, 9.9, 10.0, true)]
    [InlineData(true, true, 10.1, 10.0, false)]
    [InlineData(true, false, 5.0, 10.0, false)]
    [InlineData(false, true, 5.0, 10.0, false)]
    public void A_creature_left_for_range_is_released_by_an_attack_from_within_its_reach(bool forRange, bool again, double metres, double reach, bool due) =>
        Assert.Equal(due, LeftRelease.IsDue(forRange, again, metres, reach));

    [Fact]
    public void One_notice_of_two_creatures_of_one_name_releases_both_today()
    {
        // With no shared rule both reads go by name: one notice from "Male Tusker" releases every left Male Tusker. Under shared_fight_answers the one she can tell attacked is released alone (SharedFightAnswersTests).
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
