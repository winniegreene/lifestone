using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Repository;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// Dora's build in the role of the settings file she plays by (docs/session.md section 219), on the retail tables: her own build, and a character file's, for a war mage and for a swordsman. Nothing here needs a backend.
/// </summary>
public sealed class DoraRoleDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly int[] Levels = [1, 6, 12, 20, 30, 40, 60, 89, 126];

    private XpTableData Xp => XpTableData.Load(fixture.Dats);

    private uint AttributeCredits => CharGenData.Load(fixture.Dats).GetHeritage(HeadlessCharacter.Heritage).AttributeCredits;

    /// <summary>
    /// A war mage's build is the one recorded before a build had a role: every raise, skill, spell, grant and piece of clothing, and what she is created with, for the first file of the live test character and for a climber's.
    /// </summary>
    [RequiresDatsFact]
    public void A_war_mages_build_is_the_one_recorded_before_a_build_had_a_role()
    {
        const string Recorded = "724ac3f1449c4214ef543cf585697a46a0916e1522bbb64bcee897eacb45639a";
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var creation = ClimberCreateScenario.PlanFromDats(fixture.Dats, buffBot: false);
        var classes = HeadlessCharacter.RetailSkillClasses(fixture.Dats);
        var text = new StringBuilder();
        foreach (var build in new[] { DoraBuild.Default, DoraBuild.DefaultFor(Policies.Climber()) })
        {
            var intent = DoraBuild.Intent(classes, creation, build);
            text.Append(CultureInfo.InvariantCulture, $"{intent with { SkillAdvancementClasses = [] }} [{string.Join(',', intent.SkillAdvancementClasses)}]\n");
            foreach (var level in Levels)
            {
                var ground = DoraBuild.GroundFor(Xp, LadderLoader.WarMage, build, level, creation);
                var plan = DoraBuild.Plan(Xp, LadderLoader.WarMage, build, level, creation, AttributeCredits, ground, ScrivenerCatalog.Default, spells);
                text.Append(CultureInfo.InvariantCulture, $"{plan.Describe()} | caster {plan.CasterWcid} | {string.Join("; ", plan.Items)} | {string.Join("; ", plan.Outfit)} | {string.Join(' ', plan.Spells)}\n");
            }
        }

        output.WriteLine($"{text.ToString().Count(c => c == '\n')} lines, {text.Length} characters");
        var read = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        Assert.True(read == Recorded, $"a war mage's build moved: {read} (recorded {Recorded}). The text read now:\n{text}");
    }

    /// <summary>A swordsman's own build: his creation, his credits, his ladder's ground, his growth, and a kit with the caster in the pack, no line that only casts burn and no recall he cannot cast.</summary>
    [RequiresDatsTheory]
    [InlineData(6, "holtburg-redoubt", new uint[0])]
    [InlineData(12, "tusker-cave", new[] { FighterTemplate.LifeMagic })]
    [InlineData(30, "tusker-abode", new[] { FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment })]
    [InlineData(40, "tusker-barracks", new[] { FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment })]
    public void A_swordsmans_build_is_his_roles(int level, string ground, uint[] trained)
    {
        var role = CharacterRole.Fighter;
        var order = DoraOrder.Of(fixture.Dats, Policies.Swordsman(), level);
        output.WriteLine(order.Plan.Describe());
        Assert.All(role.SpecializedAtCreation, id => Assert.Equal(HeadlessCharacter.SpecializedSkill, order.Intent.SkillAdvancementClasses[(int)id]));
        Assert.All(role.TrainedAtCreation, id => Assert.Equal(HeadlessCharacter.TrainedSkill, order.Intent.SkillAdvancementClasses[(int)id]));
        Assert.Equal((100u, 10u, 100u, 10u, 100u, 10u), (order.Intent.Strength, order.Intent.Endurance, order.Intent.Coordination, order.Intent.Quickness, order.Intent.Focus, order.Intent.Self));
        Assert.Equal(ground, order.Ground.Key);
        Assert.Equal(trained, order.Plan.Train.Select(t => t.Skill));
        uint[] his = [.. MageTemplate.CreationTrained, .. order.Creation.Paid.Select(p => p.Skill), .. trained];
        Assert.All(order.Plan.Raises, r => Assert.True(r.Kind != MageStatKind.Skill || his.Contains(r.Id), $"{r.Name} is no skill of his"));
        Assert.Contains(order.Plan.Raises, r => r.Kind == MageStatKind.Skill && r.Id == FighterTemplate.HeavyWeapons && r.Ranks > 0);

        Assert.Equal(0u, order.Plan.CasterWcid);
        Assert.All(order.Plan.Items, i => Assert.False(LogisticsCounters.IsNotCast(i.Wcid, role, level), i.What));
        var foci = ScrivenerCatalog.Default.Foci.ToDictionary(f => f.Wcid, f => GearCasts.SkillOf(f.School));
        Assert.Equal(trained.Append(FighterTemplate.ItemEnchantment).Order(), order.Plan.Items.Where(i => foci.ContainsKey(i.Wcid)).Select(i => foci[i.Wcid]).Order());
        Assert.Equal([33597u, 33601u, 33607u, 33606u, 33605u, 41513u], order.Plan.Outfit.Select(o => o.Wcid)); // quests/pathwarden.json: the armour block's five pieces and the chest's trinket
        Assert.DoesNotContain(order.Plan.Spells, ScrivenerLearnPlan.TravelLines.SelectMany(ScrivenerCatalog.Default.LineSpells).Select(s => s.SpellId).Contains);
    }

    /// <summary>A build raises each skill on the list of the class her creation gives it. A raise of another class would have her created again at every start (<see cref="DoraBuildSteps.Differs"/>).</summary>
    [RequiresDatsFact]
    public void Every_raise_of_a_build_is_of_the_class_she_is_created_with()
    {
        foreach (var (policy, level) in new[] { Policies.TestClimber(), Policies.Swordsman() }.SelectMany(p => Levels.Where(l => l >= 6).Select(l => (p, l))))
        {
            var order = DoraOrder.Of(fixture.Dats, policy, level);
            var other = order.Plan.Raises.Where(r => r.Kind == MageStatKind.Skill && r.Specialized != (order.Creation.ClassOf(r.Id) == HeadlessCharacter.SpecializedSkill)).Select(r => r.Name).ToArray();
            Assert.True(other.Length == 0, $"{policy.Role.Title} at {level}: {string.Join(", ", other)}");
        }
    }

    /// <summary>A hop is judged with the order, before login, for a build of her own and for a file's character; the verdict of a role that ties nothing says so in the word the launcher takes (<c>Get-DoraBindVerdict</c>).</summary>
    [RequiresDatsFact]
    public void A_swordsmans_hop_needs_no_tie_and_a_mages_file_is_refused_one()
    {
        var barracks = GroundCatalog.Get("tusker-barracks");
        var order = DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 40, hop: barracks);
        Assert.Same(barracks, order.Ground);
        var state = new GameState { Policy = Policies.Swordsman() };
        var scenario = new DoraBuildScenario(order.Plan, Xp, order.Intent, SpellTableData.Load(fixture.Dats).Spells, new BuffOptions(), order.Ground, NullLogSink.Instance, hop: barracks);
        Assert.Contains($" tied={DoraBuild.TiedOnFoot} ptied=no hop=tusker-barracks ", scenario.VerdictFields(state), StringComparison.Ordinal);
        state.Policy = Policies.TestClimber();
        Assert.Contains(" tied=no ptied=no hop=tusker-barracks ", scenario.VerdictFields(state), StringComparison.Ordinal);

        var mage = new DoraCopySheet("A mage", 0x50000001, 40, 0, 0, 0);
        Assert.StartsWith("TODO(dora-copy-tie)", Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, Policies.TestClimber(), 40, copy: mage, hop: barracks)).Message, StringComparison.Ordinal);
        var temple = GroundCatalog.Get("tusker-temple-fort-tethana"); // no way home on foot is known from it
        Assert.Same(temple, DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 40, hop: temple).Ground);
    }

    /// <summary>The play keys her launcher puts in a swordsman's settings file (<c>Set-DoraPlayKeys</c>, tools/lib/Dora.psm1) leave him his own creation; a mage's file gets her template's.</summary>
    [RequiresDatsTheory]
    [InlineData("Autopilot-Hazzard.ini", "Strength 100, Endurance 10, Coordination 100, Quickness 10, Focus 100, Self 10")]
    [InlineData("Autopilot-Qwinnie.ini", "Strength 10, Endurance 100, Coordination 10, Quickness 10, Focus 100, Self 100")]
    public void The_play_keys_her_launcher_sets_keep_the_creation_of_the_files_kind(string file, string attributes)
    {
        var folder = Directory.CreateTempSubdirectory("lifestone-dora-").FullName;
        try
        {
            var path = Path.Combine(folder, "Autopilot-Dora.ini");
            File.Copy(RepositoryFiles.PathOf("tools", "templates", file), path);
            var set = DoraScriptTests.Pwsh("-Command", $"Import-Module '{RepositoryFiles.PathOf("tools", "lib", "Dora.psm1")}' -Force -DisableNameChecking; (Set-DoraPlayKeys -Path '{path}' -Template '{RepositoryFiles.PathOf("tools", "templates", "Autopilot-Dora.ini")}').Lines");
            Assert.True(set.ExitCode == 0, set.Output);
            var policy = CharacterPolicy.Of(AutopilotSettingsFile.Parse(File.ReadAllText(path)).Settings);
            Assert.Equal((false, false), (policy.CheatFree, policy.BanksWithBuffBot));
            Assert.Contains($"creation: {attributes};", DoraOrder.Of(fixture.Dats, policy, 20).Lines(fixture.Dats)[1], StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>What a role's build is refused for, by name, before anything is sent.</summary>
    [RequiresDatsFact]
    public void A_build_file_of_another_kind_and_a_level_off_the_ladder_are_refused_by_name()
    {
        var his = DoraBuild.DefaultFor(Policies.Swordsman());
        Assert.Contains("the two must name one kind", Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, Policies.Climber(), 20, his)).Message, StringComparison.Ordinal);
        Assert.Contains("the two must name one kind", Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 20, DoraBuild.Default)).Message, StringComparison.Ordinal);
        var top = LadderLoader.For(CharacterRole.Fighter).TopLevel;
        Assert.Contains($"which covers 1 to {top}", Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, Policies.Swordsman(), top + 1)).Message, StringComparison.Ordinal);
        Assert.Contains("which covers 1 to", Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 0)).Message, StringComparison.Ordinal);
        Assert.All([Policies.Swordsman(), Policies.TestClimber()], p => Assert.StartsWith("level 5 with 10,248 experience cannot be built: every character leaves the Training Academy", Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, p, 5)).Message, StringComparison.Ordinal));
    }
}
