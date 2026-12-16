using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// One rule on two callers (docs/autopilot-rules.md, "A quest's dungeon is hunted"): a creature in reach of her walk in a hunted dungeon with no line from where she stands is fought, on a quest's walk as on the ladder's hunt.
/// Sprint m6r11 (<c>cache/m6/sprint/run-fresh-m6r11/one-window.log</c>, 2026-12-11 UTC): on Worcer's Missing Heirlooms in the Holtburg Redoubt the quest's hunt read dropped five drudges 7.6 to 14.6 m off for a blocked shot, nine
/// times, and she walked past them. Now the quest's walk stops and its fight-back steps toward the creature for a line, then bolts; the ladder's hunt walks its leg, then bolts. One past the quest's reach is not walked to.
/// Scripted over the stand-in ACE; nothing is drawn by luck.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint PassedDrudge = 0x80006869;

    [Theory]
    [InlineData("the quest's walk", 10f, true)]
    [InlineData("the quest's walk", 16f, false)] // past the hunt's reach, QuestStepLeg.CastRange
    [InlineData("the ladder's hunt", 20f, true)]
    public void A_creature_in_reach_with_no_line_is_walked_to_for_a_line_and_killed(string caller, float metres, bool fought)
    {
        var (walked, castAt, dead, trace) = caller == "the quest's walk" ? QuestWalkPast(metres) : LadderHuntPast(metres);
        Assert.True((walked, castAt, dead) == (fought, fought, fought), $"{caller} at {metres} m: walked for a line {walked}, cast at {castAt}, dead {dead}: {trace}");
    }

    /// <summary>A quest's go step through its hunt's dungeon meets one creature <paramref name="metres"/> off whose line is blocked from where the walk stopped and clear once she walks toward it.</summary>
    private static (bool Walked, bool CastAt, bool Dead, string Trace) QuestWalkPast(float metres)
    {
        var rig = new QuestRig();
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.R.Api.UseShots(new LineOnceWalked(rig));
        rig.CastAt = (_, target) => rig.Kill(target);
        rig.Travel.RunningSteps = r =>
        {
            if (rig.Travel.Requests.Count > 1)
            {
                return 4; // the step for a line, a second of walk: the line is read while she walks
            }

            rig.R.CombatModeIs(1); // she walks in peace, as live
            rig.Creature(PassedDrudge, "Drudge Skulker", metres);
            return 40; // ten seconds of walk, then it arrives
        };
        var place = new QuestPlace(QuestRig.HomeCell, new Vector3(90, 30, 94), "where the heirloom lies");
        var run = new QuestRun(
            rig.Context(),
            QuestRig.Quest("test-hunt", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to the heirloom", place: place), QuestRig.Step(1, QuestStepKind.Talk, "never reached", target: new QuestThing(1, "nobody"))) with
            {
                Hunt = new QuestHunt(QuestRig.HomeCell >> 16, null, null, "test"),
            },
            JourneyPlans.FromHome,
            null,
            "0-0");

        rig.Run(run, maxSeconds: 90);

        var trace = string.Join(" | ", rig.R.H.Log.Lines.Where(l => l.Contains("fight-back", StringComparison.Ordinal) || l.Contains("hunt", StringComparison.Ordinal) || l.Contains("shot", StringComparison.Ordinal)).Take(30));
        var walked = rig.Lines($"fight-back: the walk toward 'Drudge Skulker' 0x{PassedDrudge:X8} found a clear line").Count == 1;
        var castAt = rig.Events.Exists(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{PassedDrudge:X8}", StringComparison.Ordinal));
        var dead = !rig.R.H.State.Objects.TryGet(PassedDrudge, out _);
        if (walked)
        {
            Assert.Single(rig.Lines("went on after 1 fight-back(s): it arrived")); // the same walk goes on to its point after the one stop
        }
        else
        {
            Assert.Empty(rig.Lines("walk fight-back 1:")); // no stop: the walk goes by
        }

        return (walked, castAt, dead, trace);
    }

    /// <summary>The ladder's hunt: one tusker <paramref name="metres"/> off behind a wall until a leg has arrived (<see cref="FakeWalk.BlockedCell"/>).</summary>
    private static (bool Walked, bool CastAt, bool Dead, string Trace) LadderHuntPast(float metres)
    {
        var r = new Rig();
        var tusker = r.Add(0x80001001, TuskerSlave, 0x01050303, PlayerY + metres);
        var walk = new FakeWalk { BlockedCell = 0x01050303 };
        var scenario = r.Scenario(walk);
        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));
        return (walk.Legs == 1 && scenario.Tally.BlockedPicks == 1, r.CastTargets.Contains(tusker.Guid), tusker.Dead, string.Join(" | ", r.Log.Lines.Where(l => l.Contains("blocked", StringComparison.Ordinal)).Take(10)));
    }

    /// <summary>The shot check of the quest's walk: blocked from where the walk stopped (before any step for a line), clear once a step for a line is under way; no spot search is offered.</summary>
    private sealed class LineOnceWalked(QuestRig rig) : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) =>
            rig.Travel.Requests.Count > 1 ? new(ShotAnswer.Clear, "open air") : new(ShotAnswer.Blocked, "the room's wall");

        public IReachWorld? ReachWorld(IGameSessionView session) => null;

        public CellFrame? GroundAt(in CellFrame near, Vector2 offset) => null;
    }
}
