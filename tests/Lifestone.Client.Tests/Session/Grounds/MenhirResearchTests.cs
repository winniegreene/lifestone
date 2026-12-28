using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Grounds;

public sealed class MenhirResearchTests
{
    [Fact]
    public void The_command_collects_ten_different_signatures_before_confirming()
    {
        var q = QuestCatalog.Get("menhir-research");
        Assert.Equal(AutopilotQuestUse.Command, AutopilotSettingsFile.QuestDefaults().Single(x => x.Key == q.Key).Value);
        Assert.Equal(50, q.Level!.Min);
        Assert.Equal(QuestStepKind.Talk, q.Steps[1].Kind);
        var fields = q.Steps.Where(s => s.Kind == QuestStepKind.Use).ToList();
        Assert.Equal(10, fields.Count);
        Assert.Equal(10, fields.Select(s => s.Place!.Cell).Distinct().Count());
        Assert.All(fields, field =>
        {
            Assert.Equal(q.Steps[1].Expect.Item, field.Item);
            Assert.InRange(field.Target!.Wcid!.Value, 80200u, 80219u);
            Assert.Equal(QuestStepKind.Go, q.Steps[field.Index - 1].Kind);
        });
        Assert.Equal(q.Giver, q.Steps[^3].Target);
        Assert.Equal(QuestStepKind.Give, q.Steps[^2].Kind);
        Assert.Equal(q.Steps[1].Expect.Item, q.Steps[^2].Item);
        Assert.Equal(q.Steps[^2].Expect.Reply, q.Steps[^1].Expect.Reply);
        Assert.Equal(QuestStepKind.Confirm, q.Steps[^1].Kind);
        Assert.True(q.Steps[^1].Answer);
    }

    [Theory]
    [InlineData(49, false)]
    [InlineData(50, true)]
    [InlineData(150, true)]
    [InlineData(151, false)]
    public void Only_the_explicit_window_schedules_the_full_trip(int level, bool runs)
    {
        var q = QuestCatalog.Get("menhir-research");
        var settings = AutopilotSettingsFile.Parse(AutopilotSettingsFile.SprintText(),
            null, AutopilotSettingsFile.QuestKeys()).Settings;
        Assert.Equal(AutopilotQuestUse.Command, settings.Quests["golden-chest"]);
        var input = new TrophyQuestInput(null, [q], new QuestTimers("Test"), DateTimeOffset.UnixEpoch, _ => 0,
            level, true, 0xA9B40019, GroundCatalog.All, TravelRoutes.Default);
        Assert.Null(AutopilotScenario.ScheduleMenhir(input, AutopilotSettingsFile.First()).Quests[0].Ladder);
        var scheduled = AutopilotScenario.ScheduleMenhir(input, settings);
        bool Due(TrophyQuestInput state) => AutopilotQuestRule.LadderCalls(state, new Dictionary<string, string>(), beforeOut: true).Any(c => c.Runs);
        Assert.Equal(runs, Due(scheduled));
        input.Timers.Complete(q, input.Now, QuestTimers.HowItem);
        Assert.False(Due(scheduled));
        Assert.Equal(runs, Due(scheduled with { Now = input.Now.AddHours(20).AddSeconds(1) }));
    }

    [Fact]
    public void Each_opening_needs_the_exact_new_key_and_expected_charge()
    {
        Assert.Equal(0u, QuestRun.NewRewardKey([7], [7]));
        Assert.Equal(0u, QuestRun.NewRewardKey([7], [7, 8, 9]));
        var newKey = QuestRun.NewRewardKey([7], [7, 8]);
        Assert.Equal(8u, newKey);
        Assert.True(QuestRun.CanSpendReward(newKey, 8, 2, 1));
        Assert.True(QuestRun.CanSpendReward(newKey, 8, 1, 2));
        Assert.False(QuestRun.CanSpendReward(newKey, 7, 1, 2));
        Assert.False(QuestRun.CanSpendReward(newKey, 8, 1, 1));
        Assert.False(QuestRun.CanSpendReward(newKey, 8, 0, 2));
        Assert.False(QuestRun.CanSpendReward(0, 0, 2, 1));
    }

    [RequiresPinnedWorldSqlFact]
    [Trait("Tier", "Exhaustive")]
    public void Menhir_fields_stone_and_two_use_reward_match_the_world()
    {
        var q = QuestCatalog.Get("menhir-research");
        using var zip = File.OpenRead(RequiresPinnedWorldSqlFactAttribute.Find()!);
        var tables = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>
        {
            ["landblock_instance"] = r => r.L("weenie_Class_Id") is 9460 or 42519 or >= 80200 and <= 80219,
            ["weenie_properties_emote"] = r => r.L("object_Id") is WritFacts.AgentWcid or >= 80200 and <= 80219,
            ["weenie_properties_emote_action"] = r => r.L("emote_Id") is 47566 or 60626 or 60630 or 60639 or 60642 or 60653 ||
                r.L("type") == 106 && r.S("message") == "MenhirResearchRingsComplete",
            ["weenie_properties_string"] = r => r.L("object_Id") is 9460 or 39287,
            ["weenie_properties_generator"] = r => r.L("object_Id") == 9460,
            ["treasure_death"] = r => r.L("treasure_Type") == 349,
            ["weenie_properties_int"] = r => r.L("object_Id") is 39287 or >= 80200 and <= 80219,
            ["quest"] = r => r.S("name") == "MehirResearchComplete0310"
        });
        var actions = tables["weenie_properties_emote_action"].View().ToLookup(r => r.L("emote_Id"));
        var emotes = tables["weenie_properties_emote"].View().ToLookup(r => r.L("object_Id"));
        var ints = tables["weenie_properties_int"].View().ToLookup(r => r.L("object_Id"));
        var sites = tables["landblock_instance"].View().ToLookup(r => r.L("obj_Cell_Id"));
        foreach (var step in q.Steps.Where(s => s.Place?.Point != null))
        {
            var place = step.Place!;
            var obj = Assert.Single(sites[place.Cell]);
            Assert.Equal(obj.F("origin_X"), place.Point!.Value.X, 0.001);
            Assert.Equal(obj.F("origin_Y"), place.Point.Value.Y, 0.001);
            Assert.Equal(obj.F("origin_Z"), place.Point.Value.Z, 0.001);
            if (step.Kind == QuestStepKind.Use)
            {
                Assert.Equal(step.Target!.Wcid, (uint)obj.L("weenie_Class_Id"));
                var bit = Assert.Single(emotes[obj.L("weenie_Class_Id")].SelectMany(e => actions[e.L("id")]), r => r.L("type") == 106);
                Assert.Equal(1L << (int)(step.Target.Wcid!.Value - 80200), bit.L("amount"));
                Assert.Contains(ints[obj.L("weenie_Class_Id")], r => r.L("type") == 291 && r.L("value") == 3);
            }
            else
                Assert.Equal(q.Giver!.Wcid, (uint)obj.L("weenie_Class_Id"));
        }

        Assert.Equal(q.Level!.Min, (int)Assert.Single(actions[60626], r => r.L("type") == 36).L("min"));
        Assert.Equal(q.Steps[1].Expect.Item!.Wcid, (uint)Assert.Single(actions[60639], r => r.L("type") == 3).L("weenie_Class_Id"));
        Assert.Equal(q.Steps[^1].Expect.Reply, Assert.Single(actions[60630]).S("test_String"));
        Assert.Equal(q.Done.Item!.Wcid, (uint)Assert.Single(actions[60642], r => r.L("type") == 3).L("weenie_Class_Id"));
        Assert.Contains(actions[60642], r => r.S("message") == q.Done.Reply);
        var xp = Assert.Single(actions[60642], r => r.L("type") == 49);
        Assert.Equal(q.Experience!.Percent!.Value, xp.F("percent"), 5);
        Assert.Equal(q.Experience.Max, xp.L("max_64"));
        Assert.Contains(ints[q.Done.Item.Wcid!.Value], r => r.L("type") == 92 && r.L("value") == 2);
        var quest = Assert.Single(tables["quest"].View());
        Assert.Contains(actions[60653], r => r.S("message") == quest.S("name"));
        Assert.Equal(q.TimerSeconds, (int)quest.L("min_Delta"));

        var chest = QuestCatalog.Get("golden-chest");
        Assert.Equal(AutopilotQuestUse.Command, AutopilotSettingsFile.QuestDefaults().Single(x => x.Key == chest.Key).Value);
        Assert.Equal(q.Done.Item, chest.Steps[1].Item);
        Assert.Equal(0, chest.TimerSeconds);
        var monty = Assert.Single(sites[chest.Start.Cell]);
        Assert.Equal(chest.Steps[1].Target!.Wcid, (uint)monty.L("weenie_Class_Id"));
        var strings = tables["weenie_properties_string"].View().ToLookup(r => r.L("object_Id"));
        var code = Assert.Single(strings[39287], r => r.L("type") == 13).S("value");
        Assert.Equal(code, Assert.Single(strings[9460], r => r.L("type") == 12).S("value"));
        var rolls = tables["weenie_properties_generator"].View().ToList();
        Assert.Equal(349, Assert.Single(rolls, r => r.L("where_Create") == 72).L("weenie_Class_Id"));
        Assert.Contains(rolls, r => r.L("weenie_Class_Id") == 38456);
        Assert.Contains(rolls, r => r.L("weenie_Class_Id") == 30260);
        Assert.Contains(rolls, r => r.L("weenie_Class_Id") == KnowledgeGemHandIn.GemWcid);
        var exchange = Assert.Single(emotes[WritFacts.AgentWcid], r => r.L("category") == 6 &&
            r.L("weenie_Class_Id") == KnowledgeGemHandIn.GemWcid);
        var payment = actions[exchange.L("id")];
        Assert.Equal(KnowledgeGemHandIn.Reply, Assert.Single(payment, r => r.L("type") == 10).S("message"));
        Assert.Equal(50_000_000, Assert.Single(payment, r => r.L("type") == 2).L("amount_64"));
        var treasure = Assert.Single(tables["treasure_death"].View());
        Assert.Equal(6, treasure.L("tier"));
        Assert.Equal(10, treasure.L("magic_Item_Min_Amount"));
        Assert.Equal(15, treasure.L("magic_Item_Max_Amount"));
    }
}
