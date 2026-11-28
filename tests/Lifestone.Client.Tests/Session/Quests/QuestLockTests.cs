using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The quest engine's lock pieces, pure: the lockpick table and its choice and tries, the server's answer to a pick (ACE <c>UnlockerHelper</c>'s lines and errors, <c>WorldObjects/Lock.cs</c>), the skill need's verdict before an
/// order leaves home, the deadlines, the file fields, and the owner's ruling that the default climb never trains or raises Lockpick. What these prove is named on each test.
/// </summary>
public sealed class QuestLockTests
{
    private static readonly QuestSkillNeed Need = new(MageTemplate.Lockpick, "Lockpick", 200, "test");

    /// <summary>A trained-class xp list whose rank n costs n x 1,000 in all (rank n's total is 1,000 x n).</summary>
    private static readonly IReadOnlyList<uint> Linear = [.. Enumerable.Range(0, 301).Select(n => (uint)(n * 1_000))];

    [Fact]
    public void The_lockpick_table_is_the_world_databases_seven_picks()
    {
        Assert.Equal([511u, 513u, 545u, 512u, 514u, 515u, 516u], Lockpicks.All.Select(p => p.Wcid));
        Assert.Equal((-10, 20), (Lockpicks.Of(511)!.Bonus, Lockpicks.Of(511)!.Uses));
        Assert.Equal((20, 50), (Lockpicks.Of(516)!.Bonus, Lockpicks.Of(516)!.Uses));
        Assert.Contains("SELECT", Lockpicks.Source, StringComparison.Ordinal);
        Assert.Null(Lockpicks.Of(12345));
    }

    [Fact]
    public void She_picks_with_the_highest_bonus_spending_the_worn_pick_first_and_the_tries_follow_the_chance_bounded_by_her_uses()
    {
        HeldPick[] held = [new(1, 513, 20), new(2, 516, 50), new(3, 516, 4), new(4, 511, 20), new(5, 514, 0)];
        Assert.Equal(new HeldPick(3, 516, 4), Lockpicks.Choose(held));
        Assert.Equal(new HeldPick(1, 513, 20), Lockpicks.Choose([new(1, 513, 20), new(4, 511, 20)]));
        Assert.Null(Lockpicks.Choose([new(5, 514, 0), new(6, 9999, 10)])); // no use left; not a pick

        // ACE SkillCheck.GetSkillChance: 1 - 1/(1 + e^(0.03 (s - d))); the pick's bonus is added (the float is 1 on every pick).
        Assert.Equal(0.5, Lockpicks.Chance(130, 20, 150), 9);
        Assert.Equal(0u, Lockpicks.Effective(5, -10));
        Assert.Equal(1, Lockpicks.Tries(0.995, 50));
        Assert.Equal(7, Lockpicks.Tries(0.5, 50)); // 1 - 0.5^7 = 0.992, the first at or over 0.99
        Assert.Equal(3, Lockpicks.Tries(0.5, 3)); // never more than the uses held
        Assert.Equal(0, Lockpicks.Tries(0, 50));
    }

    [Fact]
    public void The_servers_answer_to_a_pick_is_read_from_its_line_or_its_error()
    {
        // ACE ConsumeUnlocker's lines (Lock.cs), followed by the uses left; the errors UseUnlocker sends (WeenieError.cs).
        Assert.Equal(UnlockOutcome.Opened, UnlockRead.Of(0, ["You have successfully picked the lock!  It is now unlocked.\n Your lockpicks have 49 uses left."]));
        Assert.Equal(UnlockOutcome.Failed, UnlockRead.Of(0, ["You have failed to pick the lock.  It is still locked.  Your lockpicks have 48 uses left."]));
        Assert.Equal(UnlockOutcome.Failed, UnlockRead.Of(0, ["You have failed to pick the lock.  It is still locked.  Your lockpicks are used up."]));
        Assert.Equal(UnlockOutcome.Untrained, UnlockRead.Of(0x04B4, []));
        Assert.Equal(UnlockOutcome.AlreadyUnlocked, UnlockRead.Of(0x04AF, []));
        Assert.Equal(UnlockOutcome.Open, UnlockRead.Of(0x04B1, []));
        Assert.Equal(UnlockOutcome.CannotPick, UnlockRead.Of(0x04B0, []));
        Assert.Equal(UnlockOutcome.None, UnlockRead.Of(0, ["You feel a chill."]));
        Assert.True(UnlockRead.Through(UnlockOutcome.AlreadyUnlocked));
        Assert.False(UnlockRead.Through(UnlockOutcome.Failed));
    }

    [Fact]
    public void An_order_short_of_credits_or_experience_is_refused_whole_by_name_and_one_that_fits_trains_then_raises()
    {
        // Untrained, 3 credits, the table's trained cost 4 (a stand-in number: the dats' cost is pinned by MageTemplateDatTests).
        var credits = QuestSkillPlan.Judge(Need, false, 3, 4, 120, 0, 0, Linear, 10_000_000, "Lady Aerfalle");
        Assert.Equal(("skill:credits-short", "Needs 4 skill credits for Lockpick; she has 3."), (credits.Refusal, credits.Sentence));

        // Base 120 once trained: 80 ranks to 200 cost 80,000; 79,999 is short.
        var xp = QuestSkillPlan.Judge(Need, false, 4, 4, 120, 0, 0, Linear, 79_999, "Lady Aerfalle");
        Assert.Equal("skill:experience-short", xp.Refusal);
        Assert.Equal("Raising Lockpick to 200 for Lady Aerfalle costs 80,000 experience; she has 79,999 to spend.", xp.Sentence);

        var fits = QuestSkillPlan.Judge(Need, false, 4, 4, 120, 0, 0, Linear, 80_000, "Lady Aerfalle");
        Assert.Equal((null, 4, 0, 80, 80_000L), (fits.Refusal, fits.TrainCredits, fits.RanksFrom, fits.RanksTo, fits.XpCost));
        Assert.Equal("Training Lockpick for Lady Aerfalle (4 credits).", fits.Sentence);

        // Trained at rank 10 with 10,500 spent and base 190: 10 ranks more to rank 20 (20,000 in all).
        var trained = QuestSkillPlan.Judge(Need, true, 0, 4, 190, 10, 10_500, Linear, 9_500, "Lady Aerfalle");
        Assert.Equal((null, 0, 10, 20, 9_500L), (trained.Refusal, trained.TrainCredits, trained.RanksFrom, trained.RanksTo, trained.XpCost));
        var met = QuestSkillPlan.Judge(Need, true, 0, 4, 200, 10, 10_000, Linear, 0, "Lady Aerfalle");
        Assert.Equal((null, 0L), (met.Refusal, met.XpCost));

        var cap = QuestSkillPlan.Judge(Need with { AtLeast = 500 }, true, 0, 4, 190, 10, 10_000, Linear, long.MaxValue, "Lady Aerfalle");
        Assert.Equal("skill:rank-cap", cap.Refusal);
    }

    [Fact]
    public void A_deadline_holds_when_its_last_step_ends_in_time_and_passes_by_name_when_it_does_not()
    {
        var d = new QuestDeadlines();
        d.Add(new QuestDeadline("deadline:passed", "steps 1-3", 100, 3));
        d.Add(new QuestDeadline("lever:window-passed", "the gate", 50, 2));
        Assert.Null(d.Passed(50));
        Assert.Null(d.End(2, 49)); // the lever's next step ended in time: closed
        Assert.Single(d.Open);
        Assert.Equal("deadline:passed", d.Passed(100.5)?.Name);
        Assert.Equal("deadline:passed", d.End(3, 101)?.Name); // ended late

        var lever = new QuestDeadlines();
        lever.Add(new QuestDeadline("lever:window-passed", "the gate", 50, 2));
        Assert.Equal("lever:window-passed", lever.Passed(50.25)?.Name);
    }

    [Fact]
    public void The_default_climb_never_trains_or_raises_Lockpick()
    {
        // The owner's ruling: Lockpick is trained and raised only at the start of an ordered quest that names it.
        var odd = new MageTemplate.ClimberCreationPlan(4, [], [new(MageTemplate.Lockpick, HeadlessCharacter.TrainedSkill, 4, 4), new(MageTemplate.CreatureEnchantment, HeadlessCharacter.TrainedSkill, 8, 4)])
            with { Last = [new(MageTemplate.Lockpick, 4)] };
        Assert.Equal([new CreditLine(MageTemplate.CreatureEnchantment, 8)], SkillCreditPlan.OrderOf(odd, _ => true));
        Assert.False(SkillFloor.Raises(MageTemplate.Lockpick)); // the every-skill floor, the one rule that raises any trained skill
        Assert.True(SkillFloor.Raises(MageTemplate.Jump));
        Assert.DoesNotContain(MageTemplate.Lockpick, MageTemplate.ClimberSpendSkills);
        Assert.False(MageTemplate.OnClimberList(MageStatKind.Skill, MageTemplate.Lockpick));
        Assert.Equal([MageTemplate.Lockpick], MageTemplate.OrderedQuestOnly);
    }

    [Fact]
    public void The_new_moves_read_plain()
    {
        string[] lines =
        [
            AutopilotPlain.TrainsSkillFor("Lockpick", "Lady Aerfalle", 4),
            AutopilotPlain.RaisesSkillFor("Lockpick", 300, "Lady Aerfalle"),
            AutopilotPlain.SkillCreditsShort("Lockpick", 4, 3),
            AutopilotPlain.SkillExperienceShort("Lockpick", 300, "Lady Aerfalle", 1_000_000, 840_723),
            AutopilotPlain.SkillOutOfReach("Lockpick", 999, "Lady Aerfalle"),
            AutopilotPlain.PicksLock("Foundry door", 49),
            AutopilotPlain.LeverOpensDoor("Sluice gate", 60),
            AutopilotPlain.OutOfTime("Lady Aerfalle"),
        ];
        Assert.All(lines, l => Assert.True(AutopilotPlain.Jargon(l) is null, $"jargon '{AutopilotPlain.Jargon(l)}' in: {l}"));
        Assert.Equal("Picking the lock on the Foundry door (49 lockpick uses left).", lines[5]);
        Assert.Equal("Picking the lock on the Foundry door (1 lockpick use left).", AutopilotPlain.PicksLock("Foundry door", 1));
    }

    /// <summary>A quest file with every new field: the skill need, a timed part, a lever with its door, and an unlock.</summary>
    private static JsonObject File() => JsonNode.Parse("""
        {
          "key": "lock-test", "name": "Lock Test", "giver": null,
          "start": { "cell": "0xA9B40019", "point": null, "name": "Holtburg" },
          "needs_skill": { "skill": "Lockpick", "at_least": 300, "source": "test" },
          "timed_part": { "from_step": 1, "to_step": 2, "seconds": 5400, "source": "test" },
          "steps": [
            { "kind": "use", "what": "the lever", "place": null, "target": { "wcid": 7000, "name": "Lever" }, "item": null,
              "expect": { "reply": null, "stamp": null, "item": null }, "source": "test", "todo": null,
              "opens": { "door": { "wcid": 7001, "name": "Gate" }, "seconds": 60, "source": "test" } },
            { "kind": "go", "what": "through the gate", "place": { "cell": "0x01160101", "point": [1, 2, 3], "name": "behind the gate" }, "target": null, "item": null,
              "expect": { "reply": null, "stamp": null, "item": null }, "source": "test", "todo": null },
            { "kind": "unlock", "what": "the Foundry door", "place": { "cell": "0x0116019F", "point": [4, 5, 6], "name": "the door" }, "target": { "wcid": 7002, "name": "Foundry door" }, "item": null,
              "expect": { "reply": null, "stamp": null, "item": null }, "source": "test", "todo": null }
          ],
          "done": { "stamp": null, "reply": "Thank you", "item": null },
          "timer_seconds": null,
          "sources": ["test"]
        }
        """)!.AsObject();

    private static QuestFileException Refused(JsonNode file) => Assert.Throws<QuestFileException>(() => QuestCatalog.Parse("lock-test.json", file.ToJsonString()));

    [Fact]
    public void The_catalog_loads_the_new_fields_and_refuses_malformed_ones_by_name()
    {
        var quest = QuestCatalog.Parse("lock-test.json", File().ToJsonString());
        Assert.Equal(new QuestSkillNeed(23, "Lockpick", 300, "test"), quest.NeedsSkill);
        Assert.Equal(new QuestTimedPart(1, 2, 5400, "test"), quest.TimedPart);
        Assert.Equal(new QuestOpens(new QuestThing(7001, "Gate"), 60, "test"), quest.Steps[0].Opens);
        Assert.Equal((QuestStepKind.Unlock, 7002u), (quest.Steps[2].Kind, quest.Steps[2].Target!.Wcid!.Value));
        Assert.Contains(511u, QuestResume.Uses(quest)); // a pick bought for the quest is kept from the sale
        Assert.Contains(516u, QuestResume.Uses(quest));
        var back = QuestCatalog.Parse("lock-test.json", Lifestone.Client.Session.Autopilot.Instructions.ErrandCompiler.Json(quest)); // the errand writer keeps the new fields
        Assert.Equal((quest.NeedsSkill, quest.TimedPart, quest.Steps[0].Opens, quest.Steps[2].Kind), (back.NeedsSkill, back.TimedPart, back.Steps[0].Opens, back.Steps[2].Kind));

        var f = File();
        f["needs_skill"]!["skill"] = "Lock Picking";
        Assert.Equal("$.needs_skill.skill", Refused(f).JsonPath);
        f = File();
        f["needs_skill"]!["at_least"] = 0;
        Assert.Equal("$.needs_skill.at_least", Refused(f).JsonPath);
        f = File();
        f["timed_part"]!["to_step"] = 0;
        Assert.Equal("$.timed_part.to_step", Refused(f).JsonPath);
        f = File();
        f["timed_part"]!["seconds"] = -1;
        Assert.Equal("$.timed_part.seconds", Refused(f).JsonPath);
        f = File();
        f["steps"]![1]!["opens"] = new JsonObject { ["door"] = new JsonObject { ["wcid"] = 7001, ["name"] = "Gate" }, ["seconds"] = 60, ["source"] = "test" };
        Assert.Equal("$.steps[1].opens", Refused(f).JsonPath); // a go has no door to open
        f = File();
        f["steps"]![0]!["opens"]!["seconds"] = 0;
        Assert.Equal("$.steps[0].opens.seconds", Refused(f).JsonPath);
        f = File();
        f["steps"]![2]!["item"] = new JsonObject { ["wcid"] = 516, ["name"] = "Peerless Lockpick" };
        Assert.Equal("$.steps[2].item", Refused(f).JsonPath);
        f = File();
        f["steps"]![2]!["target"] = null;
        Assert.Equal("$.steps[2].target", Refused(f).JsonPath);
        f = File();
        f["steps"]!.AsArray().RemoveAt(2);
        f["steps"]!.AsArray().RemoveAt(1);
        f.Remove("timed_part");
        Assert.Equal("$.steps[0].opens", Refused(f).JsonPath); // the lever is the last step: nothing goes through its door
    }
}
