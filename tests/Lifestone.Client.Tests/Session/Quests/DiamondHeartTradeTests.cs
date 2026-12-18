using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The Diamond Heart trade (docs/session.md section 222): the file loads and its steps resolve, and a quest's <c>supply</c> line gates its hunt for every quest: the errand is wanted while she holds under the line, refused
/// by name at or over it, and called whatever she holds when a hunted item is held to its count. Pure: no game, no draw.
/// </summary>
public sealed class DiamondHeartTradeTests
{
    private const string Key = "diamond-heart-trade";
    private const uint Scarab = 7299; // Diamond Scarab
    private const uint Heart = 7338; // Diamond Heart
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyDictionary<string, string> NoFailures = new Dictionary<string, string>(StringComparer.Ordinal);

    private static uint Holtburg => GroundCatalog.Get("tusker-burrow").Home.LifestoneCell;

    private static LadderErrandCall Call(Quest quest, int scarabs, int hearts = 0, QuestTimers? timers = null, int level = 80) =>
        Assert.Single(AutopilotQuestRule.LadderCalls(
            new TrophyQuestInput(null, [quest], timers ?? new QuestTimers("Qwinnie"), Now, w => w == Scarab ? scarabs : w == Heart ? hearts : 0, level, true, Holtburg, GroundCatalog.All, TravelRoutes.Default),
            NoFailures));

    /// <summary>The same quest with its hunt on a hand-profiled ground, so the supply line is judged apart from the generated ground a test run does not load.</summary>
    private static Quest OnCatalogGround(Quest quest) => quest with
    {
        Steps = [.. quest.Steps.Select(s => s.Kind == QuestStepKind.HuntUntil ? s with { Ground = "tusker-armory", GroundFrom = null } : s)],
    };

    [Fact]
    public void The_trade_loads_and_each_step_names_what_it_acts_on()
    {
        var quest = QuestCatalog.Get(Key);

        Assert.Equal(24216u, quest.Giver?.Wcid); // the Black Hill Trophy Smith
        Assert.Equal([QuestStepKind.HuntUntil, QuestStepKind.Recall, QuestStepKind.Go, QuestStepKind.Give], quest.Steps.Select(s => s.Kind));
        var hunt = quest.Steps[0];
        Assert.Equal((Heart, 1, 4216u), (hunt.Item?.Wcid, hunt.Count, hunt.Target?.Wcid));
        Assert.Equal(("auto-upper-empyrean-lightning-cistern-5273", GeneratedGrounds.AutoGroundFrom), (hunt.Ground, hunt.GroundFrom));
        Assert.True(GeneratedGrounds.IsDungeonKey(hunt.Ground!));
        Assert.Equal(1635u, quest.Steps[1].Spell); // Lifestone Recall
        Assert.Equal("black-hill", TravelRoutes.Default.PlaceAt((ushort)(quest.Steps[2].Place!.Cell >> 16))?.Key); // the smith's landblock 0x4031
        Assert.Equal((Heart, Scarab, "A heart of diamond."), (quest.Steps[3].Item?.Wcid, quest.Steps[3].Expect.Item?.Wcid, quest.Steps[3].Expect.Reply));
        Assert.Equal((0, false, 80), (quest.TimerSeconds, quest.Ladder?.Once, quest.Ladder?.FromLevel));
        Assert.Equal((Scarab, 50), (quest.Supply?.Wcid, quest.Supply?.Under));
        Assert.Equal(5000L, quest.Experience?.Amount);
    }

    /// <summary>The owner, 2026-12-18: the Diamond Scarab is earned, so her settings file's <c>diamond_scarab_keep</c> (0 for now) is the line, not the file's 50.</summary>
    [Fact]
    public void Her_settings_files_diamond_count_is_the_line_and_the_default_of_none_wants_no_hunt()
    {
        var quests = new[] { OnCatalogGround(QuestCatalog.Get(Key)) };

        var none = AutopilotQuestRule.WithHerCounts(quests, ScarabFigures.Defaults);
        var some = AutopilotQuestRule.WithHerCounts(quests, ScarabFigures.Defaults with { DiamondKeep = 80 });

        Assert.Equal((0, 80), (Assert.Single(none).Supply!.Under, Assert.Single(some).Supply!.Under));
        Assert.Same(quests, AutopilotQuestRule.WithHerCounts(quests, ScarabFigures.Defaults with { DiamondKeep = 50 })); // the file's own line: nothing is made again
        Assert.Equal((false, AutopilotQuestRule.SupplyHeldRefusal), (Call(none[0], scarabs: 0).Runs, Call(none[0], scarabs: 0).Refusal)); // none held and none wanted
        Assert.True(Call(some[0], scarabs: 79).Runs); // under her line: the hunt is wanted
        Assert.True(Call(none[0], scarabs: 0, hearts: 1).Runs); // a heart held is turned in whatever the line
    }

    /// <summary>The line on a hand-profiled ground: under it the errand runs; at or over it, refused by name; at or over it with a heart held, it runs to turn the heart in.</summary>
    [Theory]
    [InlineData(0, 0, true, null)]
    [InlineData(49, 0, true, null)]
    [InlineData(50, 0, false, AutopilotQuestRule.SupplyHeldRefusal)]
    [InlineData(400, 0, false, AutopilotQuestRule.SupplyHeldRefusal)]
    [InlineData(50, 1, true, null)]
    [InlineData(400, 2, true, null)]
    public void The_supply_line_gates_the_hunt_and_never_a_held_heart(int scarabs, int hearts, bool runs, string? refusal)
    {
        var call = Call(OnCatalogGround(QuestCatalog.Get(Key)), scarabs, hearts);

        Assert.Equal((runs, refusal), (call.Runs, call.Refusal));
        if (refusal is not null)
        {
            Assert.Contains($"{scarabs} Diamond Scarab (7299) in the pack, at or over the line 50, and nothing to turn in (0 of 1 Diamond Heart)", call.Why, StringComparison.Ordinal);
        }
    }

    /// <summary>The file as shipped, with no generated grounds loaded: under the line the hunt is wanted and refused for its missing ground by name; over it the line refuses first; a held heart needs no ground.</summary>
    [Theory]
    [InlineData(10, 0, false, AutopilotQuestRule.NoGroundRefusal)]
    [InlineData(50, 0, false, AutopilotQuestRule.SupplyHeldRefusal)]
    [InlineData(10, 1, true, null)]
    public void The_shipped_trade_without_its_generated_ground_is_refused_by_name_unless_a_heart_is_held(int scarabs, int hearts, bool runs, string? refusal)
    {
        var call = Call(QuestCatalog.Get(Key), scarabs, hearts);

        Assert.Equal((runs, refusal), (call.Runs, call.Refusal));
        if (refusal == AutopilotQuestRule.NoGroundRefusal)
        {
            Assert.Contains("auto-upper-empyrean-lightning-cistern-5273", call.Why, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// <see cref="QuestGroundCheck"/>: the shipped trade's missing generated ground is the one accepted case; a mistyped ground fails it, in a hand-profiled
    /// quest file, in a kill task, and as a generated ground on a quest that is no ladder errand.
    /// </summary>
    [Theory]
    [InlineData(Key, null, null, true)]
    [InlineData(Key, "tusker-armory", null, true)] // a profiled ground
    [InlineData("tusk-armored", "tusker-armroy", null, false)]
    [InlineData("tusker-guard-kill-task", "tusker-barrack", null, false)]
    [InlineData("blood-shreth-kill-task", "cave-of-alabre-0162", GeneratedGrounds.AutoGroundFrom, false)]
    public void A_ground_missing_from_the_profiles_passes_only_as_the_refused_generated_case(string key, string? ground, string? from, bool passes)
    {
        var quest = QuestCatalog.Get(key);
        if (ground is not null)
        {
            quest = quest with { Steps = [.. quest.Steps.Select(s => s.Ground is not null ? s with { Ground = ground, GroundFrom = from } : s)] };
        }

        var step = quest.Steps.First(s => s.Ground is not null);
        if (passes)
        {
            Assert.Equal(GroundCatalog.TryGet(step.Ground!), QuestGroundCheck.ProfileOrRefused(quest, step));
        }
        else
        {
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => QuestGroundCheck.ProfileOrRefused(quest, step));
        }
    }

    [Fact]
    public void A_zero_timer_is_due_again_as_soon_as_the_trade_is_done()
    {
        var quest = OnCatalogGround(QuestCatalog.Get(Key));
        var timers = new QuestTimers("Qwinnie");
        timers.Complete(quest, Now, QuestTimers.HowReply);

        Assert.Equal((true, null), (Call(quest, 10, timers: timers).Runs, Call(quest, 10, timers: timers).Refusal));
        Assert.Equal(Now, timers.NextDue(quest));
    }

    [Fact]
    public void A_quest_with_no_supply_is_not_gated_by_any_count()
    {
        var quest = OnCatalogGround(QuestCatalog.Get(Key)) with { Supply = null };

        Assert.Null(AutopilotQuestRule.SupplyHeld(quest, _ => 10_000));
        Assert.True(Call(quest, 10_000).Runs);
    }

    /// <summary>The loader refuses a supply it cannot gate (the line on the hunted item itself, a line of 0) and a negative timer, each by its JSON path.</summary>
    [Theory]
    [InlineData("supply.wcid", 7338, "$.supply")]
    [InlineData("supply.under", 0, "$.supply.under")]
    [InlineData("timer_seconds", -1, "$.timer_seconds")]
    public void The_loader_refuses_a_bad_supply_or_timer_by_path(string field, int value, string path)
    {
        var file = JsonNode.Parse(ErrandCompiler.Json(QuestCatalog.Get(Key)))!.AsObject();
        var parts = field.Split('.');
        var owner = parts.Length == 2 ? file[parts[0]]!.AsObject() : file;
        owner[parts[^1]] = value;

        var e = Assert.Throws<QuestFileException>(() => QuestCatalog.Parse(Key + ".json", file.ToJsonString()));
        Assert.Contains(path, e.Message, StringComparison.Ordinal);
    }
}
