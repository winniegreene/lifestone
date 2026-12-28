using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// A copy of a character whose skill a warden's gem specialized (<see cref="DoraBuildPlan.Gems"/>): the file its plan takes, the steps it asks for, and the gem's use on the scripted server. The gem's question, and the class, the credits
/// and the gem after its answer, are ACE's (<c>SkillAlterationDevice.ActOnUse</c>, <c>Player.SpecializeSkill</c> @95ef426d).
/// </summary>
public sealed class DoraGemTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const uint Shield = FighterTemplate.Shield, GemGuid = 0x80009201, Trained = 2, Specialized = 3;
    private static readonly XpTableData Xp = StandInStatsTests.SyntheticTable();
    private static readonly GemLine Line = new(Shield, 2);
    private static readonly uint GemWcid = SpecializeSkills.Rows.Single(r => r.Skill == Shield).Gem.Wcid!.Value;

    /// <summary>A creation that trains Shield, in a role whose credits specialize it later.</summary>
    private static readonly MageTemplate.ClimberCreationPlan Creation = new(
        52, [new MageTemplate.ClimberPick(FighterTemplate.HeavyWeapons, Specialized, 12), new MageTemplate.ClimberPick(Shield, Trained, 2), new MageTemplate.ClimberPick(FighterTemplate.Healing, Trained, 6)], []) { ByGem = [Line] };

    /// <summary>A saved character of level 37: 360 experience is rank 8 of a specialized skill in the synthetic table.</summary>
    private static DoraCopySheet Source(uint shield, uint healing = Trained) => new("Source", 0x50000123, 37, 10_000_000, 5_000, 1)
    {
        Attributes = [.. CharacterBuild.AttributeNames.Select(a => new DoraCopyStat(a.Id, a.Id is MageTemplate.Strength or MageTemplate.Coordination or MageTemplate.Focus ? 100u : 10u, 0, 0))],
        Vitals = [new DoraCopyStat(MageTemplate.MaxHealth, 0, 0, 0), new DoraCopyStat(MageTemplate.MaxStamina, 0, 0, 0), new DoraCopyStat(MageTemplate.MaxMana, 0, 0, 0)],
        Skills = [new DoraCopyStat(FighterTemplate.HeavyWeapons, 10, 5, 150, Specialized), new DoraCopyStat(Shield, shield == Specialized ? 10u : 0, 8, 360, shield), new DoraCopyStat(FighterTemplate.Healing, 0, 5, 300, healing)],
    };

    private static DoraBuildPlan PlanOf(DoraCopySheet source, MageTemplate.ClimberCreationPlan? creation = null) => DoraCopy.Plan(source, creation ?? Creation, 330, "tusker-barracks", CharacterRole.Fighter);

    [Fact]
    public void A_file_whose_skill_the_roles_gem_specialized_is_built_by_that_gem_and_no_other_specialization_is()
    {
        var plan = PlanOf(Source(Specialized));
        Assert.Equal([Line], plan.Gems);
        Assert.True(plan.Raises.Single(r => r.Kind == MageStatKind.Skill && r.Id == Shield).Specialized); // its ranks are the specialized list's
        Assert.Contains("; Shield specialized 2 by its warden's gem; raises ", plan.Describe(), StringComparison.Ordinal);
        Assert.Empty(PlanOf(Source(Trained)).Gems);

        string Refused(DoraCopySheet source, MageTemplate.ClimberCreationPlan creation) => Assert.Throws<ArgumentException>(() => PlanOf(source, creation)).Message;
        Assert.Contains("Source has Shield specialised, and her creation does not specialise it (a specialisation is bought only at creation)", Refused(Source(Specialized), Creation with { ByGem = [] }), StringComparison.Ordinal);
        Assert.Contains("Source has Healing specialised, and her creation does not specialise it (a specialisation is bought only at creation, but Shield by a warden's gem)", Refused(Source(Specialized, healing: Specialized), Creation), StringComparison.Ordinal);
    }

    public static TheoryData<string, DoraStepKind, uint, uint, long> Steps() => new()
    {
        { "trained", DoraStepKind.Spawn, 0, GemWcid, 1 },
        { "gem held", DoraStepKind.UseGem, GemGuid, Shield, 0 },
        { "gem asked", DoraStepKind.AnswerGem, 0, Shield, 2 },
        { "specialized", DoraStepKind.Raise, 0, 0, 60 }, // to the source's 360
        { "one credit", DoraStepKind.Fault, 0, 0, 0 },
        { "untrained", DoraStepKind.Fault, 0, 0, 0 },
    };

    /// <summary>One gem, one use and one answer, and the raise after them: ACE counts the ranks of the experience spent again when the class changes.</summary>
    [Theory]
    [MemberData(nameof(Steps))]
    public void The_gem_is_made_used_and_answered_before_the_skill_is_raised(string state, DoraStepKind kind, uint item, uint id, long amount)
    {
        var plan = PlanOf(Source(Specialized));
        var her = Her(plan, state == "specialized" ? new DoraStat(7, 300, false, true) : new DoraStat(5, 300, state == "untrained")) with
        {
            Credits = state is "one credit" or "specialized" ? 1 : 3,
            Held = state is "gem held" or "gem asked" ? [new DoraHeld(GemGuid, GemWcid, 1, 0, 0)] : [],
            GemAsked = state == "gem asked" ? Shield : 0,
        };

        var step = DoraBuildSteps.Next(plan, Xp, her);

        Assert.True((kind, item, id, amount) == (step.Kind, step.Item, step.Id, step.Amount), $"{state}: {step}");
        if (kind == DoraStepKind.Fault)
        {
            Assert.Contains(state == "untrained" ? "it is untrained and she holds 3 at level 37" : "it is trained and she holds 1 at level 37", step.Label, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_skill_she_has_specialized_and_the_file_has_trained_means_another_copy()
    {
        var plan = PlanOf(Source(Trained));
        Assert.Null(DoraBuildSteps.Differs(plan, Her(plan, new DoraStat(5, 300, false))));
        Assert.Equal("she has Shield specialized, which the build has trained", DoraBuildSteps.Differs(plan, Her(plan, new DoraStat(5, 300, false, true))));
    }

    private static DoraSnapshot Her(DoraBuildPlan plan, DoraStat shield)
    {
        var stats = plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => new DoraStat(r.Ranks, plan.Spent![(r.Kind, r.Id)], false, r.Specialized));
        stats[(MageStatKind.Skill, Shield)] = shield;
        return new DoraSnapshot(37, plan.TotalXp, 5_000, 3, plan.Build.Start, stats, [], 0, []);
    }

    /// <summary>On the scripted server the gem is used once and its question answered yes once. A question or a class that does not come ends the build by the step it waits for, with nothing sent twice.</summary>
    [Theory]
    [InlineData("taken", 1, null)]
    [InlineData("no question", 0, "use Shield Gem of Enlightenment")]
    [InlineData("no class", 1, "answer yes: Shield specialized for 2 credits")]
    public void The_build_uses_the_gem_once_and_reads_her_class_before_it_goes_on(string server, int answers, string? waitsFor)
    {
        var rig = new QuestRig(32);
        var self = rig.Session.State.Self;
        byte sequence = 80;
        void Class(uint cls) => rig.R.Raw(AceWireWriters.PrivateUpdateSkill(++sequence, new AceSkill(Shield, 12, cls, 5_000, 0)));
        Class(Trained);
        rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, 2);
        rig.PackItem(GemGuid, GemWcid, "Shield Gem of Enlightenment");
        rig.OnUse[GemGuid] = () =>
        {
            if (server != "no question")
            {
                rig.Question(2, 77, "This action will specialize your Shield skill and cost 2 credits.");
            }
        };
        rig.OnConfirm = (_, _) =>
        {
            if (server == "taken")
            {
                Class(Specialized);
                rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, 0);
                rig.Removed(GemGuid);
            }
        };
        var start = CharacterBuild.AttributeNames.ToDictionary(a => a.Id, a => self.Qualities.TryGetAttribute(a.Id, out var held) ? held.Start : 0);
        var plan = new DoraBuildPlan(new CharacterBuild("a build", null, start), self.Qualities.Level, self.Qualities.TotalExperience, [new StatTarget(MageStatKind.Skill, Shield, "Shield", true, 12)], [], [], [], 0, "tusker-barracks")
        {
            Gems = [Line],
            Spells = [.. self.Spellbook.Spells.Keys],
        };
        var build = new DoraBuildScenario(plan, Xp, MageTemplate.ClimberCreationIntent(self.Name!, new uint[CharacterCreateIntent.RequiredSkillCount], Creation, Policies.Swordsman()), new Dictionary<uint, SpellInfo>(), new BuffOptions(), GroundCatalog.Get("tusker-barracks"), rig.R.H.Log);
        typeof(DoraBuildScenario).GetProperty(nameof(DoraBuildScenario.Stage))!.SetValue(build, "kit"); // the stages before it log in and create her

        var (_, status) = rig.Run(new Kit(build));

        var said = $"{build.Failure} [{string.Join(" | ", build.Sent)}] [{string.Join(" | ", rig.Events)}]";
        Assert.True(status == (waitsFor is null ? ScenarioStatus.Succeeded : ScenarioStatus.Failed), said);
        Assert.True((1, answers) == (rig.Events.Count(e => e == string.Create(CultureInfo.InvariantCulture, $"use:{GemGuid:X8}")), rig.Events.Count(e => e == "confirm:2:yes")), said);
        Assert.True(build.Sent.Count(s => s.Contains("Shield", StringComparison.Ordinal)) == 1 + answers, said);
        output.WriteLine(said);
        if (waitsFor is not null)
        {
            Assert.Contains($"still waiting after {DoraBuildScenario.SettleSeconds} s: the read model still asks: {waitsFor}", build.Failure, StringComparison.Ordinal);
        }
    }

    /// <summary>The build's kit stage as the rig's run: it ends when the build goes on to another stage.</summary>
    private sealed class Kit(DoraBuildScenario build) : IStationRun
    {
        public string Name => build.Name;

        public string Stage => build.Stage;

        public string? Failure => build.Failure;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => build.Failure is null;

        public string VerdictFields() => string.Empty;

        public ScenarioStatus Step(IGameSessionView session, double now) =>
            build.Step(session, now) is var status && status == ScenarioStatus.Running && build.Stage != "kit" ? ScenarioStatus.Succeeded : status;
    }
}
