using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The quest's hold over the quest's stand-in ACE (<see cref="QuestRig"/>; docs/session.md section 80, "A hunt in the quest's dungeon"), with the dats' own xp table: a quest whose hunt is the rig's landblock (Holtburg's) and
/// whose hold stands before its third step. No creature stands anywhere and nothing is drawn: what these prove is the hold's arithmetic on the live state, its tour of the quest's own places, its ends by name and that the quest goes
/// on after each. Whom she fights in the hold is the steps' fight-back, proved by its own tests.
/// </summary>
public sealed class QuestHoldTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const long HandIn = 36_000; // the test quest's award (Worcer's file's amount, as test data)
    private const double Idle = 20;

    private static readonly QuestPlace Far = new(QuestRig.HomeCell, new Vector3(90, 12, 94), "the far corner");
    private static readonly QuestPlace Near = new(QuestRig.HomeCell, new Vector3(86, 9, 94), "the near corner");
    private static readonly QuestPlace Out = new(QuestRig.HomeCell, new Vector3(84, 7.7f, 94), "the way out");

    private static Quest HoldQuest() =>
        QuestRig.Quest(
            "test-hold",
            new QuestDone(null, "never said", null),
            null,
            QuestRig.Step(0, QuestStepKind.Go, "to the far corner", place: Far),
            QuestRig.Step(1, QuestStepKind.Go, "to the near corner", place: Near),
            QuestRig.Step(2, QuestStepKind.Go, "to the way out", place: Out),
            QuestRig.Step(3, QuestStepKind.Talk, "never reached", target: new QuestThing(1, "nobody")))
        with
        {
            Ladder = new QuestLadder(5, 10, true),
            Experience = new QuestExperience(HandIn, QuestExperienceKind.Fixed, null, null, "test"),
            Hunt = new QuestHunt(QuestRig.HomeCell >> 16, 2, Idle, "test"),
        };

    private (QuestRig Rig, QuestRun Run, ScenarioStatus Status, long Total) Run(long shortOf, Action<QuestRig, long>? during = null)
    {
        var table = XpTableData.Load(fixture.Dats);
        var total = (long)table.CharacterLevelXpList[10];
        var rig = new QuestRig(level: 9) { XpTable = table };
        rig.SetExperience(total - HandIn - shortOf);
        during?.Invoke(rig, total);
        var run = new QuestRun(rig.Context(), HoldQuest(), JourneyPlans.FromHome, null, "0-2");
        var (_, status) = rig.Run(run);
        return (rig, run, status, total);
    }

    [RequiresDatsFact]
    public void Short_of_the_level_with_nothing_in_sight_she_tours_the_quests_places_until_the_bound_then_goes_on_by_name()
    {
        var (rig, run, status, _) = Run(shortOf: 5_000);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: check before: level 9; experience "));
        Assert.Single(rig.Lines("short 5,000 (test; the hand-in: test); she hunts the dungeon before the way out until the hand-in reaches level 10"));
        Assert.Single(rig.Lines("hold: the tour is the quest's own 3 place(s) in the dungeon; the bound: 20 s with no creature in sight and no experience gained"));
        var warn = Assert.Single(rig.Lines("(hold:idle); the quest goes on"));
        Assert.Contains("with 5,000 experience short", warn, StringComparison.Ordinal);
        Assert.Single(rig.Lines("hold: check after: idle: "));
        Assert.Contains(rig.Travel.Requests, r => r.Destination.Name == Far.Name); // the tour walks the quest's own places
        Assert.Contains(rig.Travel.Requests, r => r.Destination.Name == Near.Name);
        Assert.Single(rig.Lines("quest_step: n=2 kind=go what=to_the_way_out ok=yes")); // the way out runs after the hold
        Assert.Null(run.HoldNow);
        Assert.Equal("Left the dungeon to hand in test-hold: nothing more to hunt there, 5,000 experience short of level 10.", ((IStationSays)run).Said!.Value.Text);
    }

    [RequiresDatsFact]
    public void Experience_gained_in_the_hold_is_one_line_and_reaching_the_total_ends_it()
    {
        var (rig, run, status, _) = Run(shortOf: 5_000, (r, total) => r.After(5, () => r.SetExperience(total - HandIn)));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: +5,000 experience (0 kill(s) in the hold, "));
        Assert.Single(rig.Lines("hold: check after: reached: "));
        Assert.Empty(rig.Lines("(hold:idle)"));
        Assert.Single(rig.Lines("quest_step: n=2 kind=go what=to_the_way_out ok=yes"));
        Assert.Equal("Left the dungeon to hand in test-hold: it will bring her to level 10.", ((IStationSays)run).Said!.Value.Text);
    }

    [RequiresDatsFact]
    public void At_the_total_already_there_is_no_hold_and_no_tour()
    {
        var (rig, run, status, _) = Run(shortOf: 0);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("short 0 (test; the hand-in: test); no hold: handing in reaches level 10"));
        Assert.Empty(rig.Lines("hold: the tour"));
        Assert.Empty(rig.Lines("hold: check after"));
        Assert.Equal(3, rig.Travel.Requests.Count); // the three go steps' own walks, no more
        Assert.Null(((IStationSays)run).Said);
    }
    /// <summary>
    /// The hold's read, made as she walks the quest's steps (<c>QuestRun.EnoughNow</c>): while the hand-in falls short of its level she stops for what she passes; once it reaches it she hunts nothing she passes and leaves the
    /// corpses (docs/autopilot-rules.md, "A quest's dungeon is hunted"). Sprint m6r12 (2026-12-11 UTC): 36 kills and 133 s of walks for a line in the Redoubt, with the hold already met at its read before the way out.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5_000L, true)]
    [InlineData(0L, false)]
    public void On_the_quests_walk_she_hunts_what_she_passes_only_while_the_hand_in_falls_short(long shortOf, bool hunted)
    {
        const uint Passed = 0x80006871;
        var (rig, _, status, _) = Run(shortOf, (r, _) =>
        {
            r.Armed([.. Lifestone.Client.Session.Mage.ArenaProfile.LineNamed(Lifestone.Client.Session.Mage.ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.CastAt = (_, target) => r.Kill(target);
            r.Creature(Passed, "Drudge Skulker", 10f);
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(hunted, rig.Events.Exists(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{Passed:X8}", StringComparison.Ordinal)));
        Assert.Equal(!hunted, rig.Lines("hunt: she has enough: the hand-in reaches its level").Count == 1);
    }
}
