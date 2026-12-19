using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The quest's hunt and its hold (<see cref="QuestHunt"/>, <see cref="QuestHoldRead"/>, <see cref="QuestHoldClock"/>; docs/session.md section 80, "A hunt in the quest's dungeon"): the file's field read strictly, Worcer's file holding it,
/// the hold's arithmetic and its bound, the HUD's sentences through the jargon check, and the level total read from the dats' xp table. Scripted: nothing is drawn and no creature stands anywhere.
/// </summary>
public sealed class QuestHuntTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static JsonObject Pathwarden() => JsonNode.Parse(QuestCatalog.ResourceText("pathwarden.json")!)!.AsObject();

    private static JsonObject WithLadder()
    {
        var file = Pathwarden();
        file["ladder"] = new JsonObject { ["from_level"] = 5, ["before_level"] = 10, ["once"] = true };
        file["experience"] = new JsonObject { ["amount"] = 36000, ["kind"] = "fixed", ["max"] = null, ["percent"] = null, ["source"] = "test" };
        return file;
    }

    private static JsonObject Hunt(JsonNode? hold, JsonNode? idle, string landblock = "0x0163") =>
        new() { ["landblock"] = landblock, ["hold_before_step"] = hold, ["idle_seconds"] = idle, ["source"] = "test" };

    [Fact]
    public void A_quest_hunt_object_loads_with_or_without_a_hold_and_is_null_when_absent()
    {
        var held = WithLadder();
        held["hunt"] = Hunt(2, 300);
        var q = QuestCatalog.Parse("pathwarden.json", held.ToJsonString());
        Assert.Equal(new QuestHunt(0x0163, 2, 300, "test"), q.Hunt);
        Assert.True(q.Hunt!.In(0x016301AC));
        Assert.False(q.Hunt.In(0xAAB10020));

        var open = Pathwarden();
        open["hunt"] = Hunt(null, null);
        Assert.Equal(new QuestHunt(0x0163, null, null, "test"), QuestCatalog.Parse("pathwarden.json", open.ToJsonString()).Hunt);

        Assert.Null(QuestCatalog.Parse("pathwarden.json", Pathwarden().ToJsonString()).Hunt);
    }

    [Fact]
    public void A_quest_hunt_object_is_read_strictly()
    {
        void Bad(JsonObject file, JsonNode value, string path)
        {
            file["hunt"] = value;
            var e = Assert.Throws<QuestFileException>(() => QuestCatalog.Parse("pathwarden.json", file.ToJsonString()));
            Assert.Equal(path, e.JsonPath);
        }

        Bad(WithLadder(), 1, "$.hunt");
        Bad(WithLadder(), Hunt(2, 300, "0x01630000"), "$.hunt.landblock");
        Bad(WithLadder(), Hunt(2, 300, "0x0000"), "$.hunt.landblock");
        Bad(WithLadder(), Hunt(99, 300), "$.hunt.hold_before_step"); // no such step
        Bad(WithLadder(), Hunt(-1, 300), "$.hunt.hold_before_step");
        Bad(WithLadder(), Hunt(2, null), "$.hunt.idle_seconds"); // a hold needs its bound
        Bad(WithLadder(), Hunt(2, 0), "$.hunt.idle_seconds");
        Bad(WithLadder(), Hunt(null, 300), "$.hunt.idle_seconds"); // the bound is the hold's only
        Bad(Pathwarden(), Hunt(2, 300), "$.hunt.hold_before_step"); // no ladder: no level to hold for
        var noAward = WithLadder();
        noAward["experience"] = null;
        Bad(noAward, Hunt(2, 300), "$.hunt.hold_before_step"); // no award to count toward it
        var extra = Hunt(2, 300);
        extra["until"] = "level";
        Bad(WithLadder(), extra, "$.hunt.until");
    }

    [Fact]
    public void Worcers_file_hunts_the_redoubt_and_holds_before_its_surface_portal()
    {
        var q = QuestCatalog.Get("worcer-heirlooms");
        var hunt = q.Hunt!;
        Assert.Equal(0x0163u, hunt.Landblock);
        Assert.Equal(300, hunt.IdleSeconds);
        var hold = q.Steps[hunt.HoldBeforeStep!.Value];
        Assert.Equal((QuestStepKind.Go, "to the Redoubt's Surface portal"), (hold.Kind, hold.What)); // the way out: the hold stands before it
        Assert.True(hunt.In(hold.Place!.Cell));
        Assert.False(hunt.In(q.Steps[hunt.HoldBeforeStep.Value + 1].Place!.Cell)); // the portal's arrival is outside
        Assert.True(q.Steps.Take(hunt.HoldBeforeStep.Value).Count(s => s.Place is { } p && hunt.In(p.Cell)) >= 8); // the eight heirlooms' places are the hold's tour
        Assert.Equal(new QuestLadder(5, 10, true), q.Ladder);
        Assert.Equal(36000, q.Experience!.Amount); // the eight Give emotes' AwardNoShareXP
    }

    [Fact]
    public void The_active_trinket_leaves_one_drudge_to_reach_the_island_portal()
    {
        var quest = QuestCatalog.Get("worcer-heirlooms");
        IReadOnlyList<ulong> table = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 83511];
        var read = QuestHoldRead.Of(quest, table, 45488, 8, out _, 1.04f)!.Value;
        Assert.Equal((37440L, 583L), (read.HandIn, read.Short));
        Assert.False(QuestHoldRead.Of(quest, table, 46528, 8, out _, 1.04f)!.Value.Holds);
        Assert.Equal(2023, QuestHoldRead.Of(quest, table, 45488, 8, out _)!.Value.Short);
    }

    [Fact]
    public void The_hold_holds_while_the_hand_in_falls_short_of_the_levels_total()
    {
        IReadOnlyList<ulong> table = [0, 0, 1000, 3000, 6000, 10000]; // a hand-made table: level n's total at index n
        var q = QuestCatalog.Get("worcer-heirlooms") with { Ladder = new QuestLadder(1, 5, true), Experience = new QuestExperience(2500, QuestExperienceKind.Fixed, null, null, "test") };

        var shortOf = QuestHoldRead.Of(q, table, 7000, 4, out var why)!.Value;
        Assert.Equal(string.Empty, why);
        Assert.Equal((7000L, 2500L, 5, 10000L, 500L, true), (shortOf.Experience, shortOf.HandIn, shortOf.Level, shortOf.LevelTotal, shortOf.Short, shortOf.Holds));
        Assert.Equal("experience 7,000 + the hand-in's 2,500 = 9,500; level 5's total 10,000; short 500", shortOf.ToString());

        var exactly = QuestHoldRead.Of(q, table, 7500, 4, out _)!.Value;
        Assert.Equal((0L, false), (exactly.Short, exactly.Holds)); // at the total: no hold
        Assert.False(QuestHoldRead.Of(q, table, 9000, 4, out _)!.Value.Holds); // past it: no hold

        Assert.Null(QuestHoldRead.Of(q, null, 7000, 4, out why));
        Assert.StartsWith("TODO(quest-hold-xptable): ", why, StringComparison.Ordinal); // no table: named, never a guess
        Assert.Null(QuestHoldRead.Of(q with { Hunt = null }, table, 7000, 4, out _));
        Assert.Null(QuestHoldRead.Of(q with { Ladder = null }, table, 7000, 4, out _));

        var proportional = q with { Experience = new QuestExperience(null, QuestExperienceKind.Proportional, null, 0.5, "test") };
        Assert.Equal(2000, QuestHoldRead.Of(proportional, table, 7000, 4, out _)!.Value.HandIn); // half of level 4 to 5 (4,000), read at her level now
    }

    [Fact]
    public void The_holds_bound_ends_it_after_its_seconds_with_no_creature_in_sight_and_no_experience_gained()
    {
        var clock = new QuestHoldClock(100, 5000);
        Assert.False(clock.Over(399.9, 300));
        Assert.True(clock.Over(400, 300)); // 300 s with no sign

        clock.Saw(350); // a creature in sight starts the stretch again
        Assert.False(clock.Over(600, 300));
        Assert.True(clock.Over(650, 300));

        Assert.Equal(0, clock.Read(620, 5000)); // no gain: no sign
        Assert.True(clock.Over(650, 300));
        Assert.Equal(1040, clock.Read(640, 6040)); // a kill's experience is a sign
        Assert.False(clock.Over(650, 300));
        Assert.Equal(10, clock.Idle(650));

        clock.Saw(double.NegativeInfinity); // an old sighting never moves the stretch back
        Assert.Equal(640, clock.LastSign);
    }

    [Fact]
    public void The_hud_says_why_she_hunts_before_the_hand_in_in_a_players_words_with_the_live_numbers()
    {
        var hold = new QuestHoldNow("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 4000);
        var facts = new PlainFacts(AutopilotState.Trip, AutopilotState.Fight, StationKinds.Quest, null, null, false, false, false, null, null, "Holtburg Redoubt", null, true, QuestName: "Worcer's Missing Heirlooms (eight heirlooms)", Hold: hold);
        var plain = AutopilotPlain.Describe(facts);
        Assert.Equal(
            new PlainNow(
                "Hunting in Holtburg Redoubt.",
                "Handing in Worcer's Missing Heirlooms will bring her to level 10 once she earns 4,000 more experience here.",
                "Stayed to hunt in Holtburg Redoubt: handing in Worcer's Missing Heirlooms will bring her to level 10 with 4,000 more experience."),
            plain);
        Assert.Equal("On a quest: Worcer's Missing Heirlooms.", AutopilotPlain.Describe(facts with { Hold = null }).Doing); // no hold: the quest's own words

        var over = new[]
        {
            AutopilotPlain.QuestHoldOver("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 0),
            AutopilotPlain.QuestHoldOver("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 1500),
        };
        Assert.Equal("Left Holtburg Redoubt to hand in Worcer's Missing Heirlooms: it will bring her to level 10.", over[0]);
        Assert.Equal("Left Holtburg Redoubt to hand in Worcer's Missing Heirlooms: nothing more to hunt there, 1,500 experience short of level 10.", over[1]);
        foreach (var text in new[] { plain.Doing, plain.Why, plain.Story! }.Concat(over))
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }

    [RequiresDatsFact]
    public void Worcers_hold_reads_level_10s_total_from_the_dats_xp_table()
    {
        var table = XpTableData.Load(fixture.Dats).CharacterLevelXpList;
        var q = QuestCatalog.Get("worcer-heirlooms");
        Assert.Equal(83_511UL, table[q.Ladder!.BeforeLevel]); // the dats' XpTable 0x0E000018, CharacterLevelXpList[10]

        var read = QuestHoldRead.Of(q, table, 40_250, 7, out _)!.Value; // live 2026-11-24 20:34:53 UTC (cache/m6/sprint/run-fresh/one-window.log): 40,250 before the first give, level 7
        Assert.Equal((long)table[10], read.LevelTotal);
        Assert.Equal(q.Experience!.Amount, read.HandIn);
        Assert.Equal((long)table[10] - 40_250 - 36_000, read.Short);
        Assert.True(read.Holds);
        Assert.False(QuestHoldRead.Of(q, table, (long)table[10] - 36_000, 9, out _)!.Value.Holds); // the hand-in reaches it exactly: no hold
    }
}
