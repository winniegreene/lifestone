using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// M6 14 the Atlan wand made runnable (the owner, 2026-11-16): the one roll's skill is data on its step and is trained and raised by a pure plan before the roll (ACE's chance, <see cref="RecipeChance"/>, <see cref="RecipeSkillPlan"/>); a
/// crafted chain cut after its hunt or its combines starts after what she holds (<see cref="QuestResume"/>); a stone already held skips its walk; a lost roll keeps the errand callable; the errand's station is sized for its hunt; the
/// credit order takes the job's skill (D136). What these do not prove: the live server's answers to the train and the raises, the walks and the fights; those are the lead's live run.
/// </summary>
public sealed class AtlanWandReadyTests
{
    private const uint Mote = 6353, Bar = 6329, QualityIngot = 6331, Glyph = 19410, Infused = 46141, Wand = 46122, Stone = 6320, StonedWand = 46128;

    private static Quest File => QuestCatalog.Get("atlan-wand");

    private static Func<uint, int> Held(params (uint Wcid, int Count)[] items) => w => items.Where(i => i.Wcid == w).Sum(i => i.Count);

    [Fact]
    public void The_roll_is_alchemy_against_150_on_its_step_and_aces_logistic()
    {
        var bars = File.Steps.Single(s => s.Kind == QuestStepKind.Combine && s.Item!.Wcid == Bar);
        Assert.Equal((38u, 150u), (bars.RecipeSkill!.Value, bars.RecipeDifficulty!.Value));
        Assert.All(File.Steps.Where(s => s.Index != bars.Index), s => Assert.Null(s.RecipeSkill)); // the other five recipes have no roll
        Assert.Equal(0.5, RecipeChance.Of(150, 150), 9);
        Assert.Equal(0.4551, RecipeChance.Of(144, 150), 4); // her trained Alchemy on her buffed Coordination 145 and Focus 288 (AtlanAlchemyDatTests)
        Assert.Equal(0.2479, RecipeChance.Of(113, 150), 4); // on her base 105 and 233
        Assert.Equal(249u, RecipeChance.SkillFor(150, 0.95));
        Assert.Equal(224u, RecipeChance.SkillFor(150, 0.90));
    }

    [Fact]
    public void The_skill_plan_trains_then_raises_to_the_plan_chance_and_rolls_when_the_experience_runs_out()
    {
        uint[] list = [0, 10, 30, 60, 100];
        Assert.Equal(RecipeSkillMoveKind.Train, RecipeSkillPlan.Next(false, 9, 6, 0, 0, list, 0, 150, 0.95).Kind); // her 9 credits, Alchemy's 6
        Assert.Equal(RecipeSkillMoveKind.Untrained, RecipeSkillPlan.Next(false, 4, 6, 0, 0, list, 0, 150, 0.95).Kind);
        var raise = RecipeSkillPlan.Next(true, 3, 6, 144, 1, list, 1_000, 150, 0.95);
        Assert.Equal((RecipeSkillMoveKind.Raise, 20L), (raise.Kind, raise.Price)); // rank 1 -> 2: 30 - 10
        var short_ = RecipeSkillPlan.Next(true, 3, 6, 144, 1, list, 19, 150, 0.95);
        Assert.Equal(RecipeSkillMoveKind.Roll, short_.Kind);
        Assert.Contains("TODO(m6-roll-under-plan)", short_.Why, StringComparison.Ordinal);
        Assert.Equal(RecipeSkillMoveKind.Roll, RecipeSkillPlan.Next(true, 3, 6, 249, 1, list, 0, 150, 0.95).Kind);
        Assert.Equal(RecipeSkillMoveKind.Roll, RecipeSkillPlan.Next(true, 3, 6, 144, 4, list, 1_000_000, 150, 0.95).Kind); // the last rank
    }

    [Theory]
    [InlineData(0, 0)] // nothing: the file's start
    [InlineData(1, 5)] // 16 motes: the recall after the hunt
    [InlineData(2, 9)] // two bars: the roll
    [InlineData(3, 10)] // the Quality Ingot: back to the village and up the tower
    [InlineData(4, 19)] // the ingot and a glyph: the apply on the roof
    [InlineData(5, 20)] // the Superb Infused Pyreal Ingot: the give
    [InlineData(6, 21)] // the Atlan Wand: the recall down from the roof
    [InlineData(7, 0)] // a stone alone (the stone's own errand): no forging is skipped
    [InlineData(8, 24)] // the wand and a stone: the apply
    [InlineData(9, 25)] // the stoned wand: the wear
    public void A_cut_chain_starts_after_what_she_holds(int held, int step)
    {
        (uint, int)[][] cases =
        [
            [],
            [(Mote, 16)],
            [(Bar, 2)],
            [(QualityIngot, 1)],
            [(QualityIngot, 1), (Glyph, 1)],
            [(Infused, 1)],
            [(Wand, 1)],
            [(Stone, 1)],
            [(Wand, 1), (Stone, 1)],
            [(StonedWand, 1)],
        ];
        Assert.Equal(step, QuestResume.From(File, Held(cases[held])).Step);
    }

    /// <summary>
    /// The hunt and the no-roll combines are made in their chain's equivalents, the count the hunt and the station's "done already" read (<see cref="QuestCombineChain"/>: a link item <c>i</c> up is worth <c>2^i</c> motes), so a
    /// pack that holds the motes as slivers, nuggets and bars starts at the first combine still needed, at home, with no trip to the caves. The live case: cache/m6/sprint/run18/step3-levelup.log 22:08:44 UTC, 18 equivalents held
    /// (2 motes, 2 slivers, 1 nugget, 1 bar) and the run started at step 0. Home is Holtburg's landblock, the recall's own arrival (atlan-wand.json step 5).
    /// </summary>
    [Fact]
    public void A_hunt_held_as_its_chains_equivalents_starts_at_the_first_combine_still_needed()
    {
        const uint Sliver = 6355, Nugget = 6354, Home = 0xA9B4;
        (string Case, (uint, int)[] Held, uint? Here, int Step)[] table =
        [
            ("18 in mixed forms: the slivers' step is done already, the nuggets' is the first still needed", [(Mote, 2), (Sliver, 2), (Nugget, 1), (Bar, 1)], Home, 7),
            ("16 motes at home: the recall home is passed, the first combine", [(Mote, 16)], Home, 6),
            ("16 motes, where she stands not known: the recall after the hunt", [(Mote, 16)], null, 5),
            ("10 equivalents: the hunt's own trip", [(Mote, 4), (Sliver, 1), (Nugget, 1)], Home, 0),
            ("the Quality Ingot: past the combines", [(QualityIngot, 1)], Home, 10),
        ];
        foreach (var row in table)
        {
            var point = QuestResume.From(File, Held(row.Held), row.Here);
            Assert.True(point.Step == row.Step, $"{row.Case}: step {point.Step}: {point.Why}");
        }
    }

    [Fact]
    public void Fifteen_motes_are_not_a_hunt_done()
    {
        Assert.Equal(0, QuestResume.From(File, Held((Mote, 15))).Step);
        Assert.Equal(0, QuestResume.From(File, Held((Bar, 1))).Step); // one bar: the roll needs two
    }

    [Fact]
    public void A_lost_roll_keeps_the_errand_callable_and_any_other_failure_does_not()
    {
        Assert.True(AutopilotScenario.RecipeRollLost("combine:failed-roll"));
        Assert.True(AutopilotScenario.RecipeRollLost("apply:failed-roll"));
        Assert.False(AutopilotScenario.RecipeRollLost("combine:untrained"));
        Assert.False(AutopilotScenario.RecipeRollLost(null));
    }

    [Fact]
    public void The_errands_station_is_sized_for_its_hunt_and_a_turn_in_keeps_its_own()
    {
        Assert.Equal(AutopilotScenario.QuestTripSeconds + QuestStation.FightExpectedSeconds, AutopilotScenario.QuestSeconds("atlan-wand"));
        Assert.Equal(AutopilotScenario.QuestTripSeconds, AutopilotScenario.QuestSeconds("minor-smoldering-stone"));
        var trophy = QuestCatalog.All.First(q => q.Ladder is null && q.Steps.Any(s => s.Kind == QuestStepKind.HuntUntil));
        Assert.Equal(AutopilotScenario.QuestTripSeconds, AutopilotScenario.QuestSeconds(trophy.Key));
    }

    [Fact]
    public void The_credit_order_takes_alchemy_only_on_the_jobs_need()
    {
        var plan = MageTemplate.PlanClimberCreation(52, id => id == MageTemplate.WarMagic ? 14 : id == MageTemplate.LifeMagic ? 12 : id == MageTemplate.Alchemy ? 6 : 8, id => id == MageTemplate.WarMagic ? 28 : 20, buffBot: true);
        Assert.DoesNotContain(SkillCreditPlan.OrderOf(plan), l => l.Skill == MageTemplate.Alchemy);
        var need = JobBolt.Skills([File]);
        Assert.Equal(new CreditLine(MageTemplate.Alchemy, 6), SkillCreditPlan.OrderOf(plan, need.Contains)[^1]);
    }

    [Fact]
    public void The_file_carries_no_todo_left()
    {
        Assert.All(File.Steps, s => Assert.Null(s.Todo));
        Assert.DoesNotContain(File.Sources, s => s.Contains("TODO(", StringComparison.Ordinal));
        Assert.All(QuestCatalog.Get("minor-smoldering-stone").Steps, s => Assert.Null(s.Todo));
    }

    /// <summary>
    /// The walk to the stone is not made when she holds one (the stone's own errand ran first): the go says held and the pick-up says held, nothing sent. The wand's file is done by the wand, so the stone is an input here;
    /// a file done by the stone itself fetches one more (M6 sprint, <c>m6-villa-held-stone</c>: <c>QuestStationHeldStoneTests</c>).
    /// </summary>
    [Fact]
    public void A_stone_held_skips_the_walk_to_it()
    {
        var go = File.Steps.Single(s => s.Kind == QuestStepKind.Go && s.Target?.Wcid == Stone);
        var pick = File.Steps.Single(s => s.Kind == QuestStepKind.PickUp);
        var quest = QuestRig.Quest("test-stone", File.Done, null, go with { Index = 0 }, pick with { Index = 1 });
        var rig = new QuestRig();
        rig.PackItem(0x80000801, Stone, "Minor Smoldering Stone");

        var (_, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null));

        Assert.Contains(rig.Lines("go:"), l => l.Contains("is held already and the next step picks it up: no walk", StringComparison.Ordinal));
        Assert.Contains(rig.Lines("pick-up:"), l => l.Contains("is held already", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("pick-up:", StringComparison.Ordinal));
        Assert.NotEqual(ScenarioStatus.Running, status);
    }

    /// <summary>
    /// Live 2026-11-29 22:32:26 UTC (cache/m6/sprint/run-fresh-m6/one-window.log): a take resumed at the give (the Superb Infused Pyreal Ingot held) while she stood at Holtburg's lifestone 0xA9B40019, and the give found no golem in view.
    /// The give needs her where the go steps 10 to 17 lead (the street, the door, the spiral, the roof by Silencia), so from Holtburg they are walked first; on the roof by the last go's point they are not.
    /// </summary>
    [Fact]
    public void A_resume_at_the_give_walks_the_tower_first_unless_she_stands_on_the_roof()
    {
        var roof = File.Steps[17].Place!;
        var away = QuestResume.From(File, Held((Infused, 1)), 0xA9B4, _ => false);
        Assert.Equal((20, (10, 17)), (away.Step, away.WalkFirst));
        Assert.Contains("they are walked first", away.Why, StringComparison.Ordinal);
        Assert.Equal((10, 17), QuestResume.From(File, Held((Infused, 1))).WalkFirst); // where she stands unknown: walked
        var there = QuestResume.From(File, Held((Infused, 1)), 0x90D0, p => p == roof);
        Assert.Equal((20, ((int, int)?)null), (there.Step, there.WalkFirst));
        Assert.Null(QuestResume.From(File, Held((Wand, 1), (Stone, 1)), 0xA9B4, _ => false).WalkFirst); // the apply on the wand needs no place
    }

    /// <summary>
    /// The station's side of <see cref="A_resume_at_the_give_walks_the_tower_first_unless_she_stands_on_the_roof"/>: a go, an apply and a give with the apply's product held and her 26 m from the go's point; the run walks the go, passes the
    /// apply (made by an earlier run) and gives.
    /// </summary>
    [Fact]
    public void A_resumed_give_with_her_elsewhere_walks_its_go_step_first_then_gives()
    {
        const uint Golem = 0x800043B9, GolemWcid = 6356, IngotGuid = 0x80000901, Made = 0x80000902;
        var golem = new QuestThing(GolemWcid, "Silencia's Magma Golem");
        var roof = new QuestPlace(QuestRig.HomeCell, new System.Numerics.Vector3(110, 10, 94), "the roof");
        var quest = QuestRig.Quest(
            "test-resume-walk",
            new QuestDone(null, null, new QuestThing(Wand, "Atlan Wand")),
            null,
            QuestRig.Step(0, QuestStepKind.Go, "to the roof", place: roof),
            QuestRig.Step(1, QuestStepKind.Apply, "the glyph on the ingot", target: new QuestThing(QualityIngot, "Quality Pyreal Ingot"), item: new QuestThing(Glyph, "Magic Glyph"), expect: new QuestExpect(null, null, new QuestThing(Infused, "Superb Infused Pyreal Ingot"))),
            QuestRig.Step(2, QuestStepKind.Give, "the ingot to the golem", target: golem, item: new QuestThing(Infused, "Superb Infused Pyreal Ingot"), expect: new QuestExpect(null, null, new QuestThing(Wand, "Atlan Wand"))));
        var rig = new QuestRig();
        rig.PackItem(IngotGuid, Infused, "Superb Infused Pyreal Ingot");
        rig.Npc(Golem, golem.Name, GolemWcid, QuestRig.HomeCell, new System.Numerics.Vector3(110.5f, 10, 94));
        rig.OnGive[Golem] = item =>
        {
            rig.Taken(item, Golem, golem.Name, "Superb Infused Pyreal Ingot");
            rig.PackItem(Made, Wand, "Atlan Wand");
        };

        var (_, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.Lines("quest")));
        Assert.Contains("step 2 (give) needs her where the go steps 0-0 lead (the roof (0xA9B40019)), and she is not there: they are walked first", Assert.Single(rig.Lines("quest: resume: the run starts at step 2 of 0-2")), StringComparison.Ordinal);
        Assert.Equal(roof.Point, rig.Travel.Requests[0].Destination.Location.Position.Local); // the go's walk comes first
        Assert.Contains(rig.Lines("quest_step: n=0 kind=go"), l => l.Contains("ok=yes", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("quest_step: n=1 "));
        Assert.Contains("give:" + IngotGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) + "@" + Golem.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), rig.Events);
    }

    /// <summary>
    /// Live 2026-11-29 14:19:32 UTC (cache/m6/sprint/run-fresh-m6/one-window.log): on the roof by Silencia (the go step 17 arrived at (58.15, 110.87) in 0x90D00015) the golem stood 5.1 m off, and the client's walk to it was planned on the
    /// outdoor tile, which has no layer at the roof (every node within 1.5 m of the golem is the tower's shell at z 282): <c>no-open-node-in-range</c>. Standing where the go step arrived, the give is sent with no client walk and ACE's move-to
    /// closes the gap (<c>Player.HandleActionGiveObjectRequest</c>'s <c>CreateMoveToChain</c>). With no go step before it in the run (a range that starts at the give), the client still walks.
    /// </summary>
    /// <param name="range">The steps run, or null for the whole file.</param>
    /// <param name="walks">Whether the client walks to the golem.</param>
    [Theory]
    [InlineData(null, false)]
    [InlineData("1-1", true)]
    public void On_the_roof_where_the_go_arrived_the_give_lets_the_server_walk_and_elsewhere_the_client_walks(string? range, bool walks)
    {
        const uint Golem = 0x800043B9, GolemWcid = 6356, IngotGuid = 0x80000901, Made = 0x80000902, RoofCell = 0x90D00015;
        var golem = new QuestThing(GolemWcid, "Silencia's Magma Golem");
        var roof = File.Steps[17] with { Index = 0 };
        var give = File.Steps[20] with { Index = 1 };
        var quest = QuestRig.Quest("test-roof-give", new QuestDone(null, null, new QuestThing(Wand, "Atlan Wand")), null, roof, give);
        var rig = new QuestRig();
        rig.Put(RoofCell, new System.Numerics.Vector3(58.15f, 110.87f, 297.2f));
        rig.PackItem(IngotGuid, Infused, "Superb Infused Pyreal Ingot");
        rig.Npc(Golem, golem.Name, GolemWcid, RoofCell, new System.Numerics.Vector3(62.20f, 107.70f, 297.21f));
        rig.OnGive[Golem] = item =>
        {
            rig.Taken(item, Golem, golem.Name, "Superb Infused Pyreal Ingot");
            rig.PackItem(Made, Wand, "Atlan Wand");
        };

        var (_, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null, range));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.Lines("quest")));
        Assert.Equal(walks, rig.Travel.Requests.Any(r => r.ObjectGuid == Golem));
        Assert.Equal(walks ? 0 : 1, rig.Lines("reach=server: Silencia's Magma Golem (0x800043B9) is 5.1 m away").Count);
        Assert.Contains("give:" + IngotGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) + "@" + Golem.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), rig.Events);
    }
}
