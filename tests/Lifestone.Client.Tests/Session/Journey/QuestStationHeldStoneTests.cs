using System.Numerics;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-villa-held-stone</c>, docs/session.md section 148): a stone fetch with a stone of its cave already held fetches one more. Runs 9, 10 and 11 (run 10 2026-11-21 08:08:51 UTC, <c>villa=on,gather,writs:0/7,stones:2</c>):
/// the go said "is held already and the next step picks it up: no walk", the pick-up said "is held already", and the done check, which reads the done item arrived (its count risen, item 5's contract), failed
/// <c>done:not-seen</c>; the errand was then not called again that run. The quest's own done item is never held enough: its go walks and its floor pick-up is checked by the count held. An item a later step uses (the Atlan
/// wand's stone) is still held enough (<c>AtlanWandReadyTests.A_stone_held_skips_the_walk_to_it</c>).
/// </summary>
public sealed class QuestStationHeldStoneTests
{
    private const uint Stone = 6320;
    private const uint Held = 0x80000801, Floor = 0x800097E7; // run 8's floor stone

    private static readonly QuestThing StoneThing = new(Stone, "Minor Smoldering Stone");
    private static readonly QuestPlace Cave = new(QuestRig.HomeCell, new Vector3(90, 10, 94), "where the Minor Smoldering Stone lies");

    /// <summary>The stone file's shape (<c>minor-smoldering-stone.json</c>): go to the stone, pick it up from the floor, done by the stone; here in the rig's landblock.</summary>
    private static Quest Fetch() => QuestRig.Quest(
        "test-stone-fetch",
        new QuestDone(null, null, StoneThing),
        3600,
        QuestRig.Step(0, QuestStepKind.Go, "to the Minor Smoldering Stone", place: Cave, target: StoneThing),
        QuestRig.Step(1, QuestStepKind.PickUp, "the Minor Smoldering Stone from the floor", item: StoneThing));

    [Fact]
    public void A_stone_fetch_with_one_held_walks_and_picks_up_one_more_and_its_done_check_holds()
    {
        var rig = new QuestRig();
        rig.PackItem(Held, Stone, "Minor Smoldering Stone"); // the stone of an earlier fetch, still held (the hand-in never met the Agent)
        rig.Npc(Floor, "Minor Smoldering Stone", Stone, QuestRig.HomeCell, new Vector3(90.5f, 10, 94)); // the generator's stone on the floor

        var (run, status) = rig.Run(new QuestRun(rig.Context(), Fetch(), JourneyPlans.FromHome, null));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.Lines("quest")));
        Assert.True(run.Ok);
        Assert.Single(rig.Lines("go: to the Minor Smoldering Stone: Minor Smoldering Stone (6320) is held (1), and it is the quest's done item: the run fetches one more, so the walk is made (m6-villa-held-stone)"));
        Assert.Empty(rig.Lines("is held already"));
        Assert.Contains(rig.Travel.Requests, r => r.Destination.Location.Position.CellId == QuestRig.HomeCell); // the go's walk
        Assert.Single(rig.Events, e => e == "pick-up:" + Floor.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Single(rig.Lines("pick-up: check before: 1 Minor Smoldering Stone (6320) held; the step picks up one more (m6-villa-held-stone)"));
        Assert.Single(rig.Lines("pick-up: check after: Minor Smoldering Stone arrived: held 1 -> 2"));
        Assert.Single(rig.Lines("done: item Minor Smoldering Stone (6320): reply=- item=yes stamp=-: done=yes"));
        Assert.Contains("done=yes", Assert.Single(rig.Lines("quest: key=test-stone-fetch")), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_villa_stone_file_is_done_by_the_stone_it_picks_up_so_the_rule_holds_for_each_fetch()
    {
        foreach (var cave in WritFacts.Caves)
        {
            var quest = QuestCatalog.Get(cave.QuestKey);
            Assert.Equal(cave.StoneWcid, quest.Done.Item?.Wcid);
            Assert.Null(quest.Done.Reply);
            Assert.Contains(quest.Steps, s => s.Kind == QuestStepKind.Go && s.Target?.Wcid == cave.StoneWcid);
            Assert.Contains(quest.Steps, s => s.Kind == QuestStepKind.PickUp && s.Target is null && s.Item?.Wcid == cave.StoneWcid);
        }
    }
}
