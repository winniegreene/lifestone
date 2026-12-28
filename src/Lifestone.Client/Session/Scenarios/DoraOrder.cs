using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// What Dora is built from (docs/session.md section 219), worked out from the dats alone. Her role is the one of the settings file she plays by (<c>plays_as</c>), and her ladder, her creation, her credits, her growth, her ground
/// and her first items are asked of it here.
/// </summary>
/// <param name="Policy">How she plays, from her settings file.</param>
/// <param name="Creation">What her creation's credits buy.</param>
/// <param name="Intent">What she is created with.</param>
/// <param name="Plan">The build.</param>
/// <param name="Ground">The ground whose lines are her supplies and whose home town is her bind.</param>
public sealed record DoraOrder(CharacterPolicy Policy, MageTemplate.ClimberCreationPlan Creation, CharacterCreateIntent Intent, DoraBuildPlan Plan, HuntingGround Ground)
{
    /// <summary>What the file does not answer of its worn pieces, a named TODO each (<see cref="DoraItemCheck.Check"/>).</summary>
    public IReadOnlyList<string> Open { get; init; } = [];

    /// <summary>The build of <paramref name="policy"/>'s role at <paramref name="level"/>. Throws an <see cref="ArgumentException"/> by name for one that cannot be made, before anything is sent.</summary>
    /// <param name="dats">The opened dats.</param>
    /// <param name="policy">How she plays, from her settings file.</param>
    /// <param name="level">Her level.</param>
    /// <param name="build">The build file, or null for the role's own starting attributes (<see cref="DoraBuild.DefaultFor"/>).</param>
    /// <param name="copy">The sheet of a character file, or null for a build of her own.</param>
    /// <param name="hop">The ground she is placed at, or null.</param>
    /// <param name="character">The new character's name.</param>
    public static DoraOrder Of(DatSet dats, CharacterPolicy policy, int level, CharacterBuild? build = null, DoraCopySheet? copy = null, HuntingGround? hop = null, string character = TestAccounts.DoraCharacter)
    {
        ArgumentNullException.ThrowIfNull(dats);
        ArgumentNullException.ThrowIfNull(policy);
        var c = CultureInfo.InvariantCulture;
        var role = policy.Role;
        if (build is not null && build.Role != role)
        {
            throw new ArgumentException($"the build '{build.Name}' is {build.Role.Title}'s, and the settings file's {AutopilotSettingsFile.PlaysAsKey} is {role.Title}'s: the two must name one kind");
        }

        if (copy is not null && copy.Level != level)
        {
            throw new ArgumentException(string.Create(c, $"{copy.Name}'s sheet is level {copy.Level}, and the level asked is {level}"));
        }

        var ladder = LadderFor(role, level);
        if (hop is not null && DoraBuild.HopFault(hop, role, copy is not null) is { } stranded)
        {
            throw new ArgumentException(stranded);
        }

        // The source's creation order: a climber is created in the buff bot's order unless its settings file has the bot off (Get-ClimbCommands, tools/lib/Climb.psm1). A build of her own has no bot.
        var creation = CreationOf(dats, role, buffBot: copy?.CreatedWithBuffBot ?? false);
        build = copy is not null ? DoraCopy.BuildOf(copy, role) : build ?? DoraBuild.DefaultFor(policy);
        var xp = XpTableData.Load(dats);
        // A hop starts her on its ground with no town on the way, so her supplies are that ground's lines: another ground's lines leave one of its own under its trip line, and the top-up sends her to town at once.
        var ground = hop ?? DoraBuild.GroundFor(xp, ladder, build, level, creation);
        var charGen = CharGenData.Load(dats);
        var skills = SkillTableData.Load(dats);
        var plan = copy is not null
            ? DoraCopy.Plan(copy, creation, AttributeCredits(dats), ground.Key, role, id => charGen.GetSkillTrainedCost(id, HeadlessCharacter.Heritage, skills))
            : DoraBuild.Plan(xp, ladder, build, level, creation, AttributeCredits(dats), ground, ScrivenerCatalog.Default, SpellTableData.Load(dats).Spells);
        if (DoraBuild.AcademyFault(xp, level, plan.TotalXp) is { } early)
        {
            throw new ArgumentException(early);
        }

        return new DoraOrder(policy, creation, DoraBuild.Intent(HeadlessCharacter.RetailSkillClasses(dats), creation, build, character, policy), plan, ground)
        {
            Open = copy is null ? [] : DoraItemCheck.Check(copy, skills),
        };
    }

    /// <summary>
    /// The whole order in lines, for <c>--dora-plan</c>: what she is created with, the build, and for a file's character the sheet it ends with (each trained skill's base value over its ranks), its spells by name, what it wears and
    /// packs, its bind and its buffs.
    /// </summary>
    /// <param name="dats">The opened dats, for the names of the spells and the skills' formulas.</param>
    public IReadOnlyList<string> Lines(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var c = CultureInfo.InvariantCulture;
        var role = Policy.Role;
        string Created(uint cls) => string.Join(", ", Intent.SkillAdvancementClasses.Index().Where(s => s.Item == cls).Select(s => DoraCopy.SkillName((uint)s.Index)));
        var lines = new List<string>
        {
            string.Create(c, $"kind: {role.Title} ({AutopilotSettingsFile.PlaysAsKey} = {AutopilotSettingsFile.Word(Policy.PlaysAs)}), on the ladder '{role.LadderKey}'"),
            string.Create(c, $"creation: {Plan.Build.StartLine}; specialised {Created(HeadlessCharacter.SpecializedSkill)}; trained {Created(HeadlessCharacter.TrainedSkill)}; {Creation.Left} credits left"),
        };
        if (Plan.Copy is not { } copy)
        {
            lines.Add(Plan.Describe());
            return lines;
        }

        var q = DoraCopy.QualitiesOf(copy);
        var skills = SkillTableData.Load(dats);
        var spells = SpellTableData.Load(dats).Spells;
        string Skill(DoraCopyStat s) => string.Create(c, $"{DoraCopy.SkillName(s.Id)} {(skills.TryGetSkill(s.Id, out var row) && SkillRules.TryBase(q, s.Id, row.Formula, row.MinLevel, out var value) ? value : 0)} ({s.Ranks})");
        string Items(CharacterItemPlace place) => string.Join(", ", copy.Items.Where(i => i.Place == place).Select(i => string.Create(c, $"{(i.Stack > 1 ? i.Stack + " x " : string.Empty)}{i.Name} ({i.Wcid}{(i.Slot == 0 ? string.Empty : $" at 0x{i.Slot:X}")})")));
        lines.Add(string.Create(c, $"experience: level {copy.Level}, {copy.TotalXp:N0} earned, {copy.AvailableXp:N0} unspent; {copy.SkillCredits} skill credits; trains {(Plan.Train.Count == 0 ? "nothing" : string.Join(", ", Plan.Train.Select(t => $"{DoraCopy.SkillName(t.Skill)} ({t.Cost} credits)")))}{string.Concat(Plan.Gems.Select(g => $"; specialises {DoraCopy.SkillName(g.Skill)} by its warden's gem ({g.Cost} credits)"))}"));
        lines.Add("attributes (ranks): " + string.Join(", ", copy.Attributes.Select(a => string.Create(c, $"{DoraCopy.AttributeName(a.Id)} {a.Init + a.Ranks} ({a.Ranks})"))));
        lines.Add("vitals: " + string.Join(", ", copy.Vitals.Select(v => string.Create(c, $"{DoraCopy.VitalName(v.Id)} {v.Ranks} ranks"))));
        lines.Add("skills (ranks): " + string.Join(", ", copy.Skills.Where(s => s.Class >= HeadlessCharacter.TrainedSkill).Select(Skill)));
        lines.Add(string.Create(c, $"spells: {copy.Spells.Count}: {string.Join(", ", copy.Spells.Select(s => spells.TryGetValue(s, out var spell) ? spell.Name : s.ToString(c)))}"));
        lines.Add("worn: " + Items(CharacterItemPlace.Worn));
        lines.AddRange(Open);
        lines.Add("main pack: " + Items(CharacterItemPlace.Main));
        if (copy.Items.Any(i => i.Place == CharacterItemPlace.Pack))
        {
            lines.Add("side packs: " + Items(CharacterItemPlace.Pack));
        }

        lines.Add(string.Create(c, $"ground: '{Ground.Key}'; bound at the lifestone of {Ground.Home.Town}"));
        lines.Add("buffs: none from the build, whose character is as its file; in play " + (copy.CreatedWithBuffBot
            ? $"the buff bot's {Policy.BuffBotRound.Key} round, {(Policy.BanksWithBuffBot ? "and it banks with him" : "and it never banks with him")}"
            : "its own, with no buff bot"));
        return lines;
    }

    /// <summary>The ladder of <paramref name="role"/>; throws by name for a level it does not cover.</summary>
    internal static Ladder LadderFor(CharacterRole role, int level)
    {
        var ladder = LadderLoader.For(role);
        return level >= 1 && level <= ladder.TopLevel
            ? ladder
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"level {level} is outside {role.Title}'s ladder, which covers 1 to {ladder.TopLevel}"));
    }

    /// <summary>The creation of <paramref name="role"/>; throws by name when its credits do not buy what the role is created with.</summary>
    internal static MageTemplate.ClimberCreationPlan CreationOf(DatSet dats, CharacterRole role, bool buffBot)
    {
        var creation = ClimberCreateScenario.PlanOf(role, dats, buffBot);
        return role.CreationRefusal(creation) is { } wrong ? throw new ArgumentException(wrong) : creation;
    }

    /// <summary>The attribute credits of the heritage she is created with.</summary>
    internal static uint AttributeCredits(DatSet dats) => CharGenData.Load(dats).GetHeritage(HeadlessCharacter.Heritage).AttributeCredits;
}
