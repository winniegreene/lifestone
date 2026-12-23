using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// What the war mage's three characters get from their settings files, recorded before a second kind of climber existed: the policy, the creation, the skill credits, the experience plan, the buff lines and the start refusals.
/// Each subject is one SHA-256 of a plain text, so no dat table is copied here; a row that fails prints the text it read. A change meant for another kind of character leaves every row as it is.
/// </summary>
public sealed class ClimberRecordDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>The first and last levels of the ladder's bands, and the levels the skill order turns on.</summary>
    private static readonly int[] Levels = [2, 5, 9, 10, 15, 16, 20, 25, 30, 32, 39, 40, 50, 60, 80, 100, 126];

    private static AutopilotSettings SettingsOf(string character) => character switch
    {
        "Winnie" => AutopilotSettingsFile.FirstClimber(),
        "Qwinnie" => AutopilotSettingsFile.Sprint(),
        "Dora" => AutopilotSettingsFile.FirstTestClimber(),
        _ => throw new ArgumentOutOfRangeException(nameof(character), character, "not one of the recorded characters"),
    };

    [RequiresDatsTheory]
    [InlineData("Winnie", "policy", "67ae23cae6339ff31ef4e3f0671b54ee3426243418fb1d93ebfa8a069d905764")]
    [InlineData("Winnie", "creation", "9af1c8ba2d486d9cfed3b44c9a19dedb2068018abef534a9b0271b1929e21b7a")]
    [InlineData("Winnie", "credits", "3cf8d7abc889d2cd5fd8233d07c5333f086330964c849dd12e9915c67da2d4db")]
    [InlineData("Winnie", "spend", "c1239c55f3b654afe858a6a24f7edad940f52697a670a6298ac9c5b896a2a62e")]
    [InlineData("Winnie", "buffs", "bd7441208de16ea09e4aa3f3286c9715347345ec67c274f5f569225b60071711")]
    [InlineData("Winnie", "refusals", "c008cedea3e5b8cec050a5ef464ad148fa5a27a791931f47656bfce7a0172cb5")]
    [InlineData("Qwinnie", "policy", "325d6e2ac8076361d38a9aadd5197f1460d1e20de88b2e3b1a3c7358de62867e")]
    [InlineData("Qwinnie", "creation", "832a17b16246de745764439af4d9cbbda3785a567cfcc046d8264a5af23d3917")]
    [InlineData("Qwinnie", "credits", "3cf8d7abc889d2cd5fd8233d07c5333f086330964c849dd12e9915c67da2d4db")]
    [InlineData("Qwinnie", "spend", "884e00c64a754efd706e73144475a26979541d73e249e5d000771f659c39cfd8")]
    [InlineData("Qwinnie", "buffs", "bd7441208de16ea09e4aa3f3286c9715347345ec67c274f5f569225b60071711")]
    [InlineData("Qwinnie", "refusals", "a6e294c1b3c8c192b312717f2e892b394a3f73a520a49d6a52783596609d1849")]
    [InlineData("Dora", "policy", "103acf4738332433d5e8ff256f597bb33aabcc9354aa48d0b814ea3f9df53cc9")]
    [InlineData("Dora", "creation", "225b83f2b947782bcb7a238936cb80908aa5bf7cc2c52cac23ba0e542d6931a9")]
    [InlineData("Dora", "credits", "3cf8d7abc889d2cd5fd8233d07c5333f086330964c849dd12e9915c67da2d4db")]
    [InlineData("Dora", "spend", "884e00c64a754efd706e73144475a26979541d73e249e5d000771f659c39cfd8")]
    [InlineData("Dora", "buffs", "bd7441208de16ea09e4aa3f3286c9715347345ec67c274f5f569225b60071711")]
    [InlineData("Dora", "refusals", "84c5b9273f6809320cbbada1b74294d5dad0e17a374db6b4a71def880fc6fb1a")]
    public void A_war_mage_plays_as_she_was_recorded(string character, string subject, string sha256)
    {
        var settings = SettingsOf(character);
        var policy = CharacterPolicy.Of(settings);
        var text = subject switch
        {
            "policy" => Policy(policy),
            "creation" => Creation(character, policy),
            "credits" => Credits(),
            "spend" => Spend(policy),
            "buffs" => Buffs(character, policy),
            "refusals" => Refusals(character, settings),
            _ => throw new ArgumentOutOfRangeException(nameof(subject), subject, "not a recorded subject"),
        };
        var read = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        Assert.True(read == sha256, $"{character}'s {subject} moved: {read} (recorded {sha256}). The text read now:\n{text}");
    }

    private static string Line(FormattableString line) => line.ToString(CultureInfo.InvariantCulture) + "\n";

    private static string Policy(CharacterPolicy p) =>
        Line($"endurance for coordination {p.EnduranceForCoordination}; look {ClimberLooks.WordOf(p.Look)}")
        + Line($"mana by sum {p.ManaBySum}; war ladder {p.WarLadder}; starter foci {p.StarterFoci}; buffs by play {p.BuffsByPlay}; supplies scrolls {p.SuppliesScrolls}; scenario mage {p.ScenarioMage}")
        + Line($"cheat-free {p.CheatFree}; banks {p.BanksWithBuffBot}; the climbers' keep-aside {ReferenceEquals(p.KeepAsideDefault, KeepAsideRule.ClimberDefault)}");

    private string Creation(string character, CharacterPolicy policy)
    {
        var classes = HeadlessCharacter.RetailSkillClasses(fixture.Dats);
        var text = new StringBuilder();
        foreach (var bot in new[] { true, false })
        {
            var plan = ClimberCreateScenario.PlanFromDats(fixture.Dats, bot);
            text.Append(Line($"bot {bot}: {MageTemplate.ClimberOrderLine(bot)}"));
            text.Append(Line($"credits {plan.Credits}, left {plan.Left}; paid {string.Join("; ", plan.Paid)}; unpaid {string.Join("; ", plan.Unpaid)}; last {string.Join("; ", plan.Last ?? [])}"));
            text.Append(string.Concat(plan.LoudLines.Select(l => l + "\n")));
            var intent = MageTemplate.ClimberCreationIntent(character, classes, plan, policy);
            text.Append(Line($"{intent.Name}: heritage {intent.Heritage}, gender {intent.Gender}, start {intent.StartArea}, class {intent.ClassId}, template {intent.TemplateOption}; {intent.Appearance}"));
            text.Append(Line($"{intent.Strength}/{intent.Endurance}/{intent.Coordination}/{intent.Quickness}/{intent.Focus}/{intent.Self}; skills {string.Join(',', intent.SkillAdvancementClasses)}"));
            var screens = ClimberChargenPlan.From(character, classes, plan, policy);
            text.Append(Line($"screens: heritage {screens.Heritage}, gender {screens.Gender}, start {screens.StartArea}; {string.Join('/', screens.Attributes)}; {string.Join(',', screens.Skills)}; {string.Join("; ", screens.RaiseOrder)}"));
            var check = MageTemplate.ClimberCheck(policy, new Lifestone.Client.Session.Contracts.PlayerQualities(), plan);
            text.Append(Line($"check: {string.Join("; ", check.Checks.Select(c => $"{c.Label} = {c.Expected}"))}"));
        }

        return text.ToString();
    }

    private string Credits()
    {
        var table = XpTableData.Load(fixture.Dats);
        var text = new StringBuilder();
        foreach (var (bot, alchemy) in new[] { (true, false), (true, true), (false, false), (false, true) })
        {
            var plan = ClimberCreateScenario.PlanFromDats(fixture.Dats, bot);
            var order = SkillCreditPlan.OrderOf(plan, alchemy ? id => id == MageTemplate.Alchemy : null);
            var schedule = SkillCreditPlan.Schedule(table, order, plan.Left, 126);
            text.Append(Line($"bot {bot}, alchemy needed {alchemy}: {string.Join("; ", order)}: {string.Join("; ", schedule.Select(s => $"{MageTemplate.SkillName(s.Skill)} at {s.Level}, {s.CreditsLeft} left"))}"));
        }

        return text.ToString();
    }

    private string Spend(CharacterPolicy policy)
    {
        var table = XpTableData.Load(fixture.Dats);
        var build = DoraBuild.DefaultFor(policy);
        var text = new StringBuilder();
        foreach (var bot in new[] { true, false })
        {
            var creation = ClimberCreateScenario.PlanFromDats(fixture.Dats, bot);
            foreach (var level in Levels)
            {
                var grown = BuildGrowth.Grow(table, LadderLoader.WarMage, build, level, creation, strengthWant: 139, static (_, _) => true);
                text.Append(Line($"bot {bot}, level {level}: {grown.TotalXp} earned, {grown.Plan.Spent} spent, {grown.Credits} credits, trained {string.Join(',', grown.Trained)}, war {SpellPlan.ProjectedWarBase(table, level)}: {string.Join("; ", grown.Plan.Targets)}"));
            }
        }

        return text.ToString();
    }

    private static string Buffs(string character, CharacterPolicy policy)
    {
        var profile = BuffProfiles.For(character, policy);
        Assert.Same(BuffProfiles.Climber, profile);
        Assert.NotNull(profile);
        var text = new StringBuilder();
        foreach (var line in profile.Lines)
        {
            text.Append(Line($"{line.Name} ({line.DatRoot}), {line.School}, {line.Role}, by play {line.ByPlay}: {string.Join("; ", line.Spells)}"));
        }

        text.Append(Line($"order {string.Join(", ", profile.BuffOrder.Select(l => l.Name))}"));
        text.Append(Line($"learn {string.Join(',', profile.SpellsToLearn)}; mana {profile.ManaTransferLine.Name}; stamina {profile.StaminaRestoreLine.Name}; ahead {profile.TransfersAhead}"));
        return text.ToString();
    }

    private static string Refusals(string character, AutopilotSettings settings)
    {
        var file = AutopilotSettingsFile.FileName(character);
        var job = new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = character };
        var own = job.WithSettings(Live(settings, file));
        var other = job.WithSettings(Live(new AutopilotSettings(), file));
        return Line($"plays {AutopilotHostLogic.RequiredCharacter(own)}; another name: {AutopilotHostLogic.StartRefusal(own, "Someone Else")}")
            + Line($"her file: {AutopilotHostLogic.PolicyRefusal(own) ?? "starts"}")
            + Line($"a file with no word: {AutopilotHostLogic.PolicyRefusal(other) ?? "starts"}")
            + Line($"no file: {AutopilotHostLogic.PolicyRefusal(job) ?? "starts"}")
            + Line($"the den job: {AutopilotHostLogic.PolicyRefusal(new AutopilotOptions()) ?? "starts"}");
    }

    private static AutopilotSettingsLive Live(AutopilotSettings settings, string file)
    {
        var rules = AutopilotGroundRules.Of(file, settings);
        return new AutopilotSettingsLive(file, () => null, _ => { }, new HashSet<string>(), _ => rules, rules);
    }
}
