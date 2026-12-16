using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The quest's hunt hands the creature its walk stopped for to the fight-back on the walk's own read (docs/session.md section 80, "A hunt in the quest's dungeon"), not on a fresh read after the stance. Sprint m6r5 (<c>cache/m6/sprint/run-fresh-m6r5/one-window.log</c>):
/// 2026-12-06T04:56:02.718 UTC the walk stopped for a Drudge Slinker read clear; after the stance, at 04:56:03.271, the read of what she sees took a nearer Drudge Skulker whose drop had ended (it moved 1.7 m), found it blocked and
/// ended the defence "none in sight" with no cast. 05:01:25.295: a Drudge Skulker read clear at 15.0 m stopped the walk, and the read after the stance, at 05:01:25.331, found none within the 15 m. Scripted over the stand-in ACE
/// (<see cref="QuestRig"/>); nothing is drawn by luck.
/// </summary>
public sealed class QuestSeenHandOverTests
{
    private const uint Seen = 0x80010D53;
    private const uint Nearer = 0x80010C78;

    private static QuestPlace Bowl => new(QuestRig.HomeCell, new Vector3(90, 30, 94), "where the bowl lies");

    /// <summary>
    /// The walk meets the creature it stops for at <paramref name="seenMetres"/> and, when <paramref name="nearerMetres"/> is set, another one farther off. While she changes stance the other one comes to
    /// <paramref name="nearerThen"/>, nearer than the one she stopped for, or the one she stopped for steps to <paramref name="seenThen"/>. The one she stopped for is the first cast at, in the first fight-back.
    /// </summary>
    [Theory]
    [InlineData("another creature comes nearer during the stance (04:56:02.718)", 12f, 14f, 8f, 12f, true)]
    [InlineData("the creature steps past the 15 m of reach during the stance (05:01:25.295)", 14.8f, 0f, 0f, 15.3f, true)]
    [InlineData("the creature steps 3 m in the stance: the hold ends and says why (r7 03:20:33)", 10f, 0f, 0f, 13f, false)]
    public void The_creature_the_walk_stopped_for_is_cast_at_in_the_first_fight_back(string what, float seenMetres, float nearerMetres, float nearerThen, float seenThen, bool held)
    {
        var rig = new QuestRig();
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.R.Api.UseShots(new Shots(_ => ShotAnswer.Clear));
        rig.CastAt = (_, target) => rig.Kill(target);
        rig.Travel.RunningSteps = r =>
        {
            if (rig.Travel.Requests.Count > 1)
            {
                return 0;
            }

            rig.R.CombatModeIs(1); // she walks in peace, as live
            rig.Creature(Seen, "Drudge Slinker", seenMetres);
            if (nearerMetres > 0)
            {
                rig.Creature(Nearer, "Drudge Skulker", nearerMetres);
            }

            return 40; // ten seconds of walk, then it arrives
        };
        var moved = false;
        var run = new QuestRun(
            rig.Context(),
            QuestRig.Quest("test-hunt", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to the bowl", place: Bowl), QuestRig.Step(1, QuestStepKind.Talk, "never reached", target: new QuestThing(1, "nobody"))) with
            {
                Hunt = new QuestHunt(QuestRig.HomeCell >> 16, null, null, "test"),
            },
            JourneyPlans.FromHome,
            null,
            "0-0");

        rig.Run(run, maxSeconds: 60, pump: () =>
        {
            if (moved || !rig.Acts.Contains("mode:8"))
            {
                return;
            }

            moved = true; // the stance is under way: the world moves before the fight-back's next read
            if (nearerMetres > 0)
            {
                rig.Reported(Nearer, nearerThen);
            }

            rig.Reported(Seen, seenThen);
        });

        var trace = string.Join(" | ", rig.R.H.Log.Lines.Where(l => l.Contains("fight-back", StringComparison.Ordinal) || l.Contains("defend", StringComparison.Ordinal) || l.Contains("hunt", StringComparison.Ordinal) || l.Contains("shot", StringComparison.Ordinal)).Take(30));
        Assert.True(moved, what + ": " + trace);
        var casts = rig.Events.FindAll(e => e.StartsWith("cast:", StringComparison.Ordinal));
        Assert.True(casts.Count > 0 && casts[0].EndsWith($"@{Seen:X8}", StringComparison.Ordinal), what + ": " + trace);
        Assert.True(rig.Lines("walk fight-back 2:").Count == 0, what + ": " + trace); // the first fight-back took it
        Assert.True(rig.Lines("hunt: 'Drudge Slinker' 0x80010D53 is held as the walk's stop read it").Count == (held ? 1 : 0), what + ": " + trace);
        Assert.True(rig.Lines("hunt: 0x80010D53 is no longer held as the walk's stop read it: she moved 0.0 m and it moved 3.0 m").Count == (held ? 0 : 1), what + ": " + trace);
    }

    /// <summary>
    /// A creature a level over or under her is not in reach, whatever the straight line: the Holtburg Redoubt's levels are 6 m apart, and a Drudge Slinker 13.9 m off on the level below took her walk down to it for 13.6 s (sprint m6r17,
    /// 2026-12-16T12:53:11 UTC). One on her own level, farther off, still stops the walk and is the only one cast at.
    /// </summary>
    [Theory]
    [InlineData(-6f, false, 0)]
    [InlineData(6f, false, 0)]
    [InlineData(-6f, true, 1)]
    [InlineData(-1.5f, false, 1)] // a step or a ramp under her: her own level
    public void A_creature_on_another_level_is_not_hunted(float up, bool anotherOnHerLevel, int casts)
    {
        var rig = new QuestRig();
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.R.Api.UseShots(new Shots(_ => ShotAnswer.Clear));
        rig.CastAt = (_, target) => rig.Kill(target);
        rig.Travel.RunningSteps = r =>
        {
            if (rig.Travel.Requests.Count > 1)
            {
                return 0;
            }

            rig.Creature(Seen, "Drudge Slinker", 8f, up: up);
            if (anotherOnHerLevel)
            {
                rig.Creature(Nearer, "Drudge Skulker", 12f);
            }

            return 40;
        };
        var quest = QuestRig.Quest("test-hunt", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to the bowl", place: Bowl), QuestRig.Step(1, QuestStepKind.Talk, "never reached", target: new QuestThing(1, "nobody"))) with
        {
            Hunt = new QuestHunt(QuestRig.HomeCell >> 16, null, null, "test"),
        };

        rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null, "0-0"), maxSeconds: 60);

        var at = rig.Events.FindAll(e => e.StartsWith("cast:", StringComparison.Ordinal));
        Assert.True(at.Count == casts, string.Join(" | ", at.Concat(rig.Lines("hunt")).Take(20)));
        Assert.All(at, e => Assert.EndsWith($"@{(anotherOnHerLevel ? Nearer : Seen):X8}", e, StringComparison.Ordinal));
    }

    /// <summary>The check's answer by target; no spot search is offered.</summary>
    private sealed class Shots(Func<uint, ShotAnswer> answer) : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => new(answer(target), answer(target) == ShotAnswer.Blocked ? "the room's wall" : "open air");

        public IReachWorld? ReachWorld(IGameSessionView session) => null;

        public CellFrame? GroundAt(in CellFrame near, Vector2 offset) => null;
    }
}
