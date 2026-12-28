using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// <c>--quest-exit-recall</c> (<see cref="QuestExitRecallRule"/>, <see cref="QuestRun"/>'s exit choice): the recall when it is faster, the walk when the walk is, the walk after a refusal, no change with the option off, through
/// the files of worcer-heirlooms and lubziklan-stolen-goods (a dungeon pick-up and a town turn-in each). The recall's delay and her run speed are the test's own (the rig has no dats).
/// </summary>
public sealed class QuestExitRecallTests
{
    private const uint WorcerCell = 0xA9B40169;
    private const uint LubziklanCell = 0x7D630000;
    private const uint DungeonCell = 0x016301A9;
    private static readonly Vector3 Front = new(129.714f, -50.129f, 0);

    [Theory]
    [InlineData(300, 600, 7, 8, 10, true)] // walk 112.5 s against 10 + 0.9 s
    [InlineData(5, 2, 600, 8, 10, false)] // walk 0.9 s against 10 + 75 s
    [InlineData(80, 0, 0, 8, 10, false)] // walk 10 s against a recall of 10 s: not faster, the walk
    [InlineData(300, 600, 7, 0, 10, false)] // no run speed read: the walk
    public void The_recall_is_chosen_only_when_its_time_is_the_shorter(double toExit, double outMetres, double fromStone, double speed, double delay, bool recall)
    {
        var decision = QuestExitRecallRule.Decide(new QuestExitRecallRule.Input(toExit, outMetres, fromStone, speed, delay));

        Assert.Equal(recall, decision.Recall);
    }

    [Theory]
    [InlineData("worcer-heirlooms", 18, 20)]
    [InlineData("lubziklan-stolen-goods", 19, 21)]
    public void The_exit_of_a_files_dungeon_is_found_from_its_steps(string key, int exit, int next)
    {
        var quest = QuestCatalog.Get(key);

        Assert.True(QuestExitRecallRule.IsDungeonExit(quest, exit, out var resume));
        Assert.Equal(next, resume);
        Assert.False(QuestExitRecallRule.IsDungeonExit(quest, exit - 1, out _)); // a pick-up's walk is not the way out
        Assert.False(QuestExitRecallRule.IsDungeonExit(quest with { NeedsExit = true }, exit, out _)); // a file that needs the exit
    }

    [Fact]
    public void Worcers_exit_is_a_recall_when_it_is_faster_and_the_portals_use_is_not_made()
    {
        var rig = Rig(out var run, "worcer-heirlooms", 18, 20, bound: (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)), worcer: true);
        rig.RecallTo = (QuestRig.HomeCell, new Vector3(84, 7.7f, 94));

        rig.Run(run);

        Assert.Equal(["recall"], rig.Acts);
        Assert.Contains(rig.Lines("quest exit:"), l => l.Contains("recall", StringComparison.Ordinal) && l.Contains("check before", StringComparison.Ordinal));
        Assert.Contains(rig.Lines("quest exit:"), l => l.Contains("check after") && l.Contains(": recalled", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("quest_step: n=19 kind=use")); // the portal's use is passed over
        Assert.Single(rig.Lines("quest_step: n=18 kind=go"), l => l.Contains("via=lifestone-recall", StringComparison.Ordinal));
        Assert.Equal(WorcerCell >> 16, rig.Travel.Requests.Last().Destination.Location.Position.CellId >> 16); // then the walk to Worcer
    }

    [Fact]
    public void Lubziklans_exit_keeps_the_walk_when_her_lifestone_is_far_from_the_turn_in()
    {
        var rig = Rig(out var run, "lubziklan-stolen-goods", 19, 19, bound: (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)));

        rig.Run(run);

        Assert.Empty(rig.Acts);
        Assert.Contains(rig.Lines("quest exit:"), l => l.EndsWith(": walk", StringComparison.Ordinal));
        Assert.Single(rig.Travel.Requests); // the walk to the exit portal
    }

    [Fact]
    public void Lubziklans_exit_is_a_recall_when_her_lifestone_is_by_the_turn_in()
    {
        var rig = Rig(out var run, "lubziklan-stolen-goods", 19, 21, bound: (0x7D630019, new Vector3(20, 80, 12)), lubziklan: true);
        rig.RecallTo = (0x7D630019, new Vector3(20, 80, 12));

        rig.Run(run);

        Assert.Equal(["recall"], rig.Acts);
    }

    /// <summary>
    /// A recall ACE answers "too busy" (Player_Location.cs TooBusyToRecall: the last pick-up's motion still runs) is asked again once a second for <see cref="QuestRun.RecallBusySeconds"/>, then the walk out. Sprint m6r12
    /// (2026-12-11 03:53:28.179 UTC): the recall went 7 ms after the Antique Mug's pick-up, was refused as too busy, and the walk out took 160 s and 7 fights.
    /// </summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(null, false)]
    public void A_recall_refused_as_too_busy_is_asked_again_and_a_lasting_refusal_walks_out(int? refusals, bool recalled)
    {
        var rig = Rig(out var run, "worcer-heirlooms", 18, 18, bound: (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)));
        rig.RecallRefusedWith = 0x001D;
        rig.RecallRefusedTimes = refusals;
        rig.RecallTo = (QuestRig.HomeCell, new Vector3(84, 7.7f, 94));

        rig.Run(run);

        Assert.All(rig.Acts, a => Assert.Equal("recall", a));
        Assert.NotEmpty(rig.Lines("the server answered too busy"));
        Assert.Equal(recalled, rig.Lines("quest exit:").Exists(l => l.Contains(": recalled", StringComparison.Ordinal)));
        Assert.Equal(!recalled, rig.Lines("quest exit:").Exists(l => l.Contains("recovery=walk-out", StringComparison.Ordinal)));
        if (recalled)
        {
            Assert.Equal(2, rig.Acts.Count);
        }
        else
        {
            Assert.InRange(rig.Acts.Count, 2, (int)QuestRun.RecallBusySeconds + 1); // bounded: once a second for the wait's length
            Assert.Equal(DungeonCell, rig.Travel.Requests.First().Destination.Location.Position.CellId); // the exit portal's front
        }
    }

    /// <summary>His way home by command binds his hands: while his health does not last it the quest takes the walk, before the first send and before it is sent again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_recall_his_health_does_not_last_is_not_sent_and_he_walks_out(bool sentOnce)
    {
        QuestRig? made = null;
        var rig = made = Rig(out var run, "worcer-heirlooms", 18, 18, bound: (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)), shortNow: () => sentOnce && made!.Acts.Count == 0 ? null : "one is on him");
        rig.RecallRefusedWith = 0x001D;

        rig.Run(run);

        Assert.Equal(sentOnce ? ["recall"] : [], rig.Acts);
        Assert.Contains(rig.Lines("quest exit:"), l => l.Contains("one is on him", StringComparison.Ordinal));
        Assert.Equal(DungeonCell, rig.Travel.Requests.First().Destination.Location.Position.CellId);
    }

    [Fact]
    public void With_the_option_off_the_quest_walks_out_as_before()
    {
        var rig = Rig(out var run, "worcer-heirlooms", 18, 18, bound: (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)), on: false);

        rig.Run(run);

        Assert.Empty(rig.Acts);
        Assert.Empty(rig.Lines("quest exit:"));
        Assert.Equal(DungeonCell, rig.Travel.Requests.First().Destination.Location.Position.CellId);
    }

    [Fact]
    public void A_file_that_needs_the_exit_is_not_changed()
    {
        var rig = new QuestRig();
        var quest = QuestCatalog.Get("worcer-heirlooms") with { NeedsExit = true };
        rig.Put(DungeonCell, new Vector3(100, -40, 0));
        var context = rig.Context();
        context.Facts.QuestExitRecall = true;
        context.Facts.BoundAt = new CellFrame(QuestRig.HomeCell, new AcFrame(new Vector3(84, 7.7f, 94), Quaternion.Identity));

        rig.Run(new QuestRun(context, quest, JourneyPlans.FromHome, null, "18-18") { ExitReadForTest = (10, 8) });

        Assert.Empty(rig.Acts);
        Assert.Empty(rig.Lines("quest exit:"));
    }

    [Fact]
    public void The_hud_sentences_are_plain()
    {
        Assert.Equal("Recalled to the Holtburg lifestone: faster than walking out of the Redoubt.", AutopilotPlain.RecalledOutOfDungeon("Holtburg", "the Redoubt"));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.RecalledOutOfDungeon("Holtburg", "the Redoubt")));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.RecallFailedWalksOut("the Redoubt")));
    }

    private static QuestRig Rig(out QuestRun run, string key, int first, int last, (uint Cell, Vector3 At) bound, bool on = true, bool worcer = false, bool lubziklan = false, Func<string?>? shortNow = null)
    {
        var rig = new QuestRig();
        var quest = QuestCatalog.Get(key);
        var exit = quest.Steps[first].Place!;
        rig.Put(exit.Cell, exit.Point!.Value + new Vector3(-30, 0, 0)); // 30 m from the portal's front, in the dungeon
        if (worcer)
        {
            rig.Npc(0x7F680001, "Worcer", 5035, WorcerCell, new Vector3(107.7f, 46.1f, 94));
        }

        if (lubziklan)
        {
            rig.Npc(0x7F680002, "Lubziklan al-Luq", 5178, LubziklanCell, new Vector3(23.5f, 82, 12));
        }

        var context = rig.Context();
        context.Facts.QuestExitRecall = on;
        context.Facts.WayHomeShort = shortNow is null ? null : _ => shortNow();
        context.Facts.BoundAt = new CellFrame(bound.Cell, new AcFrame(bound.At, Quaternion.Identity));
        run = new QuestRun(context, quest, JourneyPlans.FromHome, null, $"{first}-{last}") { ExitReadForTest = (10, 8) };
        return rig;
    }
}
