using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests;

/// <summary>
/// The policies a test gives the character it builds, each made the way the game makes one: from the settings file the character plays by (<see cref="CharacterPolicy.Of"/>). No test names a character to get climber behaviour:
/// the name decides nothing, so a test that wants a climber lays one of these on its state (<c>GameState.Policy</c>) or hands it to the code that takes one.
/// </summary>
public static class Policies
{
    /// <summary>The policy of a file with these lines (a <c>[Settings]</c> section is added): <c>plays_as = climber</c>, for one.</summary>
    /// <param name="lines">The file's <c>[Settings]</c> lines, one key = value to a line.</param>
    public static CharacterPolicy Of(params string[] lines) => CharacterPolicy.Of(AutopilotSettingsFile.Parse("[Settings]\n" + string.Join("\n", lines) + "\n").Settings);

    /// <summary>A climber that plays the war mage's ladder, cheat-free and banking with the buff bot: the first file of the ladder's own character (<see cref="AutopilotSettingsFile.FirstClimber"/>).</summary>
    public static CharacterPolicy Climber() => CharacterPolicy.Of(AutopilotSettingsFile.FirstClimber());

    /// <summary>The climber with the sprint's creation (Endurance and Coordination swapped, her look): the sprint's file (<see cref="AutopilotSettingsFile.Sprint"/>).</summary>
    public static CharacterPolicy ModelClimber() => CharacterPolicy.Of(AutopilotSettingsFile.Sprint());

    /// <summary>The live test character: a climber with the cheat-free guards off, no buff bot bank and the swapped creation (<see cref="AutopilotSettingsFile.FirstTestClimber"/>).</summary>
    public static CharacterPolicy TestClimber() => CharacterPolicy.Of(AutopilotSettingsFile.FirstTestClimber());

    /// <summary>The swordsman: a climber with a sword and a shield, cheat-free, who never banks with the buff bot (<see cref="AutopilotSettingsFile.FirstSwordsman"/>).</summary>
    public static CharacterPolicy Swordsman(bool ownBuffs = true, int? healingKits = null)
    {
        var file = AutopilotSettingsFile.FirstSwordsman();
        (file.OwnBuffs, file.HealingKitsToCarry) = (ownBuffs, healingKits);
        return CharacterPolicy.Of(file);
    }
}
