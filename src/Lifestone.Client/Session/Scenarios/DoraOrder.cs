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
        // The source's creation order: a climber is created in the buff bot's order unless its settings file has the bot off (Get-ClimbCommands, tools/lib/Climb.psm1). A build of her own has no bot.
        var creation = CreationOf(dats, role, buffBot: copy?.CreatedWithBuffBot ?? false);
        build = copy is not null ? DoraCopy.BuildOf(copy, role) : build ?? DoraBuild.DefaultFor(policy);
        var xp = XpTableData.Load(dats);
        // A hop starts her on its ground with no town on the way, so her supplies are that ground's lines: another ground's lines leave one of its own under its trip line, and the top-up sends her to town at once.
        var ground = hop ?? DoraBuild.GroundFor(xp, ladder, build, level, creation);
        var plan = copy is not null
            ? DoraCopy.Plan(copy, creation, AttributeCredits(dats), ground.Key, role)
            : DoraBuild.Plan(xp, ladder, build, level, creation, AttributeCredits(dats), ground, ScrivenerCatalog.Default, SpellTableData.Load(dats).Spells);
        return new DoraOrder(policy, creation, DoraBuild.Intent(HeadlessCharacter.RetailSkillClasses(dats), creation, build, character, policy), plan, ground);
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
