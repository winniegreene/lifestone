using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>What a climber's start was asked to do with its character.</summary>
public enum ClimberStartKind
{
    /// <summary>Make the character. One that lives is deleted first, unless its row keeps it (<see cref="JourneyPlan.KeepsLiving"/>).</summary>
    Create,

    /// <summary>Delete the living character of a row that keeps it, and make it again (<c>--climber-recreate</c>).</summary>
    Recreate,

    /// <summary>Enter the living character and play what is left of its first journey (<c>--climber-resume</c>).</summary>
    Resume,
}

/// <summary>
/// When a climber's start is refused (docs/hazzard.md, "Starting him"). One rule for every row of <see cref="JourneyPlans.Climbers"/> and for both hosts: the row's data says what it asks. The switches named are <c>tools\climb.ps1</c>'s.
/// </summary>
public static class ClimberStartRule
{
    /// <summary>Why the start is refused before anything is sent, or null.</summary>
    /// <param name="plan">The climber's row.</param>
    /// <param name="policy">What the character's settings file says.</param>
    /// <param name="start">What was asked.</param>
    public static string? Refusal(JourneyPlan plan, CharacterPolicy policy, ClimberStartKind start)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(policy);
        if (!plan.KeepsLiving && start != ClimberStartKind.Create)
        {
            return start == ClimberStartKind.Recreate
                ? $"-Recreate is not needed for {plan.Character}: every start deletes the living {plan.Character} and makes a new one"
                : $"-Resume is not for {plan.Character}: every start deletes the living {plan.Character} and makes a new one, and -SkipCreate goes on with the one that lives";
        }

        // By role and not by word: a file that names no role makes a war mage too, as the game's own first file does.
        return policy.Role == CharacterRole.Of(plan.PlaysAs)
            ? null
            : $"the settings file read for {plan.Character} does not say {AutopilotSettingsFile.PlaysAsKey} = {AutopilotSettingsFile.Word(plan.PlaysAs)}: {plan.Character} is neither deleted, made nor entered under it. Set that file aside, and tools/climb.ps1 writes it from tools/templates/{AutopilotSettingsFile.FileName(plan.Character)}, which says it";
    }

    /// <summary><see cref="Refusal"/> over the character's settings file as it stands, for a host that has not signed in yet. No file reads as a file that names no role.</summary>
    /// <param name="plan">The climber's row.</param>
    /// <param name="settingsFile">The file's text, or null when there is none.</param>
    /// <param name="start">What was asked.</param>
    public static string? RefusalBeforeSignIn(JourneyPlan plan, string? settingsFile, ClimberStartKind start) =>
        Refusal(plan, settingsFile is null ? CharacterPolicy.Other : CharacterPolicy.Of(AutopilotSettingsFile.Parse(settingsFile).Settings), start);

    /// <summary>What the game's window plays the first journey under: the character's own policy where its row says so (<see cref="JourneyPlan.FirstJourneyUnderPolicy"/>), else none.</summary>
    /// <param name="plan">The climber's row, or what is left of its journey.</param>
    /// <param name="policy">What the character's settings file says.</param>
    public static CharacterPolicy FirstJourneyPolicy(JourneyPlan plan, CharacterPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.FirstJourneyUnderPolicy ? policy : CharacterPolicy.Other;
    }

    /// <summary>Why the start is refused once the character list is known, before anything is selected, deleted, made or entered, or null.</summary>
    /// <param name="plan">The climber's row.</param>
    /// <param name="lives">The list has the character, and not as pending deletion.</param>
    /// <param name="start">What was asked.</param>
    public static string? RefusalAtTheList(JourneyPlan plan, bool lives, ClimberStartKind start)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return start switch
        {
            ClimberStartKind.Create when lives && plan.KeepsLiving => $"{plan.Character} lives, and a start does not delete {plan.Character}: -SkipCreate goes on with the level up job, -OneWindow -Resume finishes a first journey that was cut short, and -Recreate deletes {plan.Character} and makes a new one",
            ClimberStartKind.Resume when !lives => $"-Resume: no living {plan.Character} is on the account; a start without -Resume makes one",
            _ => null,
        };
    }
}
