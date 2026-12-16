namespace Lifestone.Client.Session.Autopilot;

/// <summary>The <c>leave_without_mana</c> setting of her settings file: whether the leave with no payable heal keeps its mana condition (<see cref="SurvivalRule"/>).</summary>
public enum LeaveWithoutManaMode : byte
{
    /// <summary>Today's rule: she leaves only with her mana under the ladder's leave line.</summary>
    Off,

    /// <summary>Today's rule acts; where the new rule would answer otherwise, one line names both answers.</summary>
    Report,

    /// <summary>The new rule acts: low health and no payable heal leave whatever her mana.</summary>
    On,
}
