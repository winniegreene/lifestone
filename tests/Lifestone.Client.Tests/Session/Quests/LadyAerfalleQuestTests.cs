using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The Lady Aerfalle quest file (docs/session.md section 218): it loads strictly with its skill need, its deadline and its three proofs of done; its steps follow the route check's leg list that the same file carries (places,
/// targets and the world switches), so the route checked and the quest run cannot drift; it is on demand only; and its new sentences read plain. The values are the file's, read against the notes' SELECTs by
/// <c>LadyAerfalleQuestSqlTests</c>.
/// </summary>
public sealed partial class LadyAerfalleQuestTests
{
    private const string Key = "lady-aerfalle-easy";

    private static Quest Lady => QuestCatalog.Get(Key);

    private static JsonObject Route => JsonNode.Parse(QuestCatalog.ResourceText(Key + ".json")!)!["route"]!.AsObject();

    [Fact]
    public void The_file_loads_with_its_lockpick_need_its_keep_deadline_and_three_proofs_of_done()
    {
        var q = Lady;

        Assert.Equal(75, q.Steps.Count);
        Assert.Equal(new QuestSkillNeed(MageTemplate.Lockpick, "Lockpick", 319, q.NeedsSkill!.Source), q.NeedsSkill);
        Assert.Equal((45, 63, 5400.0), (q.TimedPart!.FromStep, q.TimedPart.ToStep, q.TimedPart.Seconds));
        Assert.Equal((7372u, 7369u), (q.Steps[45].Target!.Wcid!.Value, q.Steps[63].Target!.Wcid!.Value)); // the Watchman's death starts the Stopgap; the Apprentice must die before it stops AerfalleGen
        Assert.Equal(72000, q.TimerSeconds);
        Assert.Equal(new QuestLevel(40, null), q.Level);
        Assert.Equal((15_000_000L, QuestExperienceKind.Fixed), (q.Experience!.Amount!.Value, q.Experience.Kind));
        Assert.Equal(28045u, q.Done.Item!.Wcid);
        Assert.True(q.Done.RewardLine);
        Assert.Contains(QuestDone.Her, q.Done.Reply, StringComparison.Ordinal);
        Assert.Equal([28045u, 40913u], q.Carry!.Always);
        Assert.DoesNotContain(q.Steps, s => s.Kind == QuestStepKind.Wear); // the Pallium is the wardrobe's to wear, once her Arcane Lore lights it
        Assert.All(q.Steps.Where(s => s.Kind == QuestStepKind.Use && s.Opens is not null), s => Assert.Equal(60, s.Opens!.Seconds));
        Assert.Equal(5, q.Steps.Count(s => s.Kind == QuestStepKind.Use && s.Opens is not null));
        Assert.Equal(6, q.Steps.Count(s => s.Kind == QuestStepKind.Unlock));
        Assert.All(q.Steps.Where(s => s.Kind == QuestStepKind.Buy), s => Assert.True(s.Count > 0));
        Assert.Contains(q.Steps.TakeWhile(s => s.Kind != QuestStepKind.Unlock),
            s => s is { Kind: QuestStepKind.Buy, Target.Wcid: 2499u, Item.Wcid: 514u, Count: 3 }); // Geldeb's Excellent Lockpicks before the first lock
    }

    [Fact]
    public void A_lock_before_the_shop_still_needs_a_pick_from_home()
    {
        var door = Lady.Steps.First(s => s.Kind == QuestStepKind.Unlock);
        var earlierLock = Lady with { Steps = [door, .. Lady.Steps] };
        Assert.All(Lockpicks.All, pick => Assert.Contains(pick.Wcid, QuestResume.Uses(earlierLock)));
        Assert.All(Lockpicks.All, pick => Assert.DoesNotContain(pick.Wcid, QuestResume.Uses(Lady)));
    }

    [Fact]
    public void The_need_is_the_routes_effective_lockpick_less_the_pick_she_buys()
    {
        var bought = Assert.Single(Lady.Steps, s => s.Kind == QuestStepKind.Buy && Lockpicks.Of(s.Item!.Wcid!.Value) is not null);
        var pick = Lockpicks.Of(bought.Item!.Wcid!.Value)!;

        var current = Lady.NeedsSkill!.AtLeast;
        Assert.Equal(329u, current + (uint)pick.Bonus);
        Assert.Equal(105, bought.Count!.Value * pick.Uses);
        uint[] doors = [242, 402, 322, 242, 402, 322];
        Assert.Equal(doors.Length, Lady.Steps.Count(s => s.Kind == QuestStepKind.Unlock));
        int Budget(uint skill) => doors.Sum(d => Lockpicks.Tries(Lockpicks.Chance(skill, pick.Bonus, d), 1000));
        Assert.Equal(104, Budget(current));
        Assert.Equal(106, Budget(current - 1));
        Assert.Equal((int)current, new RouteLockpick((int)current, pick.Bonus, 44, 0.01).Needs(402));
    }

    [Fact]
    public void A_worn_pick_or_another_grade_does_not_replace_one_of_the_three_full_picks()
    {
        var pick = Lockpicks.Of(514)!;
        HeldPick[] held = [new(1, 514, 35), new(2, 514, 1), new(3, 514, 34), new(4, 515, 50)];
        Assert.Equal(1, Lockpicks.FullCount(pick, held));
        Assert.Equal(3, Lockpicks.FullCount(pick, [.. held, new(5, 514, 35), new(6, 514, 35)]));
    }

    [Fact]
    public void Every_goal_of_the_route_is_a_step_at_its_cell_with_its_target()
    {
        var q = Lady;
        foreach (var leg in Route["legs"]!.AsArray().Select(l => l!.AsObject()))
        {
            foreach (var goal in leg["goals"]?.AsArray() ?? [])
            {
                var cell = Cell(goal!["cell"]!.GetValue<string>());
                var wcid = FirstWcid(goal["name"]!.GetValue<string>());
                Assert.True(q.Steps.Any(s => s.Place?.Cell == cell && (s.Target?.Wcid == wcid || s.Item?.Wcid == wcid)), $"the route's goal {goal["name"]} at 0x{cell:X8} is no step of the quest");
            }

            if (leg["travel"]?["to"] is { } to && to["cell"] is { } toCell)
            {
                var cell = Cell(toCell.GetValue<string>());
                var point = Point(to["point"]!.AsArray());
                Assert.True(q.Steps.Any(s => s.Place is { Point: { } p } place && place.Cell >> 16 == cell >> 16 && System.Numerics.Vector3.Distance(p, point) < 1), $"the route's travel to {to["name"]} is no step of the quest");
            }

            if (leg["dungeon"] is { } dungeon)
            {
                var landblock = uint.Parse(dungeon.GetValue<string>(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                Assert.Contains(q.Steps, s => s.Place?.Cell >> 16 == landblock);
            }

            if (leg["end"]?["cell"] is { } end)
            {
                // Each way out the route proves is a portal the quest uses, or the quest recalls out of that dungeon instead (the Keep's exit lands in no quest place).
                var cell = Cell(end.GetValue<string>());
                var dungeonBlock = leg["dungeon"] is { } d ? uint.Parse(d.GetValue<string>(), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0;
                Assert.True(
                    q.Steps.Any(s => s.Kind == QuestStepKind.Use && s.Place?.Cell == cell)
                    || q.Steps.Any(s => s.Kind == QuestStepKind.Recall && q.Steps.Take(s.Index).LastOrDefault(b => b.Place is not null)?.Place!.Cell >> 16 == dungeonBlock),
                    $"the route's way out to 0x{cell:X8} is neither a use nor a recall of the quest");
            }
        }

        foreach (var summoned in Route["summoned"]!.AsArray())
        {
            Assert.Contains(q.Steps, s => s.Kind == QuestStepKind.Use && s.Target?.Wcid == summoned!["wcid"]!.GetValue<uint>());
        }
    }

    [Fact]
    public void The_world_switches_of_the_route_are_the_quests_gives_and_kills_in_the_same_order()
    {
        var q = Lady;
        var switches = new List<(uint Wcid, string Event)>();
        foreach (var leg in Route["legs"]!.AsArray().Select(l => l!.AsObject()))
        {
            foreach (var goal in leg["goals"]?.AsArray() ?? [])
            {
                switches.AddRange((goal!["starts"]?.AsArray() ?? []).Select(e => (FirstWcid(goal["name"]!.GetValue<string>()), e!.GetValue<string>())));
            }

            if (leg["starts"] is { } starts)
            {
                // a leg-wide switch is its fight's death: the first creature of its first fight's pack
                var creature = uint.Parse(leg["fights"]![0]!["pack"]!.GetValue<string>().Split('x')[0], CultureInfo.InvariantCulture);
                switches.AddRange(starts.AsArray().Select(e => (creature, e!.GetValue<string>())));
            }
        }

        // The step that throws each switch: a give to the NPC or a kill (a pick-up from the creature), and the switches come in the route's order.
        var at = switches.Select(sw => q.Steps.Single(s => s.Kind is QuestStepKind.Give or QuestStepKind.PickUp && s.Target?.Wcid == sw.Wcid).Index).ToList();
        Assert.Equal(at.Order().ToList(), at);
        Assert.Contains((7404u, "ForgeGolemGen"), switches);
        Assert.Contains((7405u, "EruptTenkarrdunBossGen"), switches);
        Assert.Contains((7373u, "EruptPortBossGen"), switches);
        Assert.Contains((7372u, "AerfalleKeepStopgapGen"), switches);
        Assert.Contains((40932u, "AerfalleGen"), switches);
        Assert.Equal(q.TimedPart!.FromStep, q.Steps.Single(s => s.Kind == QuestStepKind.PickUp && s.Target?.Wcid == 7372).Index); // the Stopgap's start is the deadline's
    }

    [Fact]
    public void She_runs_it_only_when_ordered_the_ladder_never_schedules_it()
    {
        Assert.Null(Lady.Ladder); // no band: no ladder errand
        Assert.DoesNotContain(Lady.Steps, s => s.Kind is QuestStepKind.HuntUntil or QuestStepKind.Kill); // no trophy or kill task for the ladder's turn-ins
        Assert.True(LadderQuestSelection.Parse(Key, QuestCatalog.All, out _)!.Names(Key)); // a selection may still name its key; climb.ps1 refuses it there by its needs_skill
        Assert.Equal(AutopilotScenario.QuestTripSeconds + 5400, AutopilotScenario.QuestSeconds(Key)); // the Keep's window is inside the station's budget
    }

    [Fact]
    public void A_done_reply_names_her_and_a_reward_line_needs_a_fixed_experience()
    {
        Assert.Equal("But the bold Qwinnie has driven back the apprentice", Lady.Done.ReplyFor("Qwinnie"));
        Assert.Equal(Lady.Done.Reply, Lady.Done.ReplyFor(null)); // no name read: the word stays and matches no line

        var text = QuestCatalog.ResourceText(Key + ".json")!;
        var noXp = Regex.Replace(text, "\"experience\": \\{[^}]*\\},", string.Empty);
        var e = Assert.Throws<QuestFileException>(() => QuestCatalog.Parse(Key + ".json", noXp));
        Assert.Equal("$.done.reward_line", e.JsonPath);
        var notBool = text.Replace("\"reward_line\": true", "\"reward_line\": \"yes\"", StringComparison.Ordinal);
        Assert.Equal("$.done.reward_line", Assert.Throws<QuestFileException>(() => QuestCatalog.Parse(Key + ".json", notBool)).JsonPath);
    }

    [Fact]
    public void Its_new_sentences_read_plain()
    {
        foreach (var line in new[] { AutopilotPlain.KeepsUntilLore("Aerfalle's Pallium", 275, 265), AutopilotPlain.LeavesInChest("Ashbane", "Lady of Aerlinthe's Chest"), Lady.Name }.Concat(Lady.Steps.Select(s => s.What)))
        {
            Assert.Null(AutopilotPlain.Jargon(line));
        }

        Assert.Equal("Keeping Aerfalle's Pallium in her pack for now: its magic needs Arcane Lore 275, and hers is 265. She puts it on once her lore gets there.", AutopilotPlain.KeepsUntilLore("Aerfalle's Pallium", 275, 265));
    }

    private static uint Cell(string hex) => uint.Parse(hex.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static System.Numerics.Vector3 Point(JsonArray p) => new(p[0]!.GetValue<float>(), p[1]!.GetValue<float>(), p[2]!.GetValue<float>());

    private static uint FirstWcid(string name) => uint.Parse(WcidPattern().Match(name).Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\d{3,5}")]
    private static partial Regex WcidPattern();
}
