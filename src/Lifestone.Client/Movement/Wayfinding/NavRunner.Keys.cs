using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// A locked door the walk holds the key of (docs/wayfinding.md, "Doors she holds the key of"): the key is Used on the door from the door's stop, the server says the lock is off, and the door step goes on with its own Use. The keys
/// come from the door feed (<see cref="INavDoorFeed.KeyTo"/>), which knows none but a quest's.
/// </summary>
public sealed partial class NavRunner
{
    /// <summary>The failure name of a door still locked after its key was Used on it twice.</summary>
    public const string KeyNoUnlockFailure = "door-key-no-unlock";

    private int _keyUses;
    private double _keyUsedAt;
    private ActionHandle? _keyHandle;

    /// <summary>Doors this run unlocked with a key. Report-only.</summary>
    public int DoorsUnlocked { get; private set; }

    private void ResetDoorKey()
    {
        _keyUses = 0;
        _keyUsedAt = 0;
        _keyHandle = null;
    }

    /// <summary>Whether the shut door of <paramref name="step"/> stops the walk: locked against her (<see cref="DoorCrossings.LockedAgainst"/>) and no key she holds fits it.</summary>
    private bool BarredBy(in DoorStep step, in NavDoor door) => DoorCrossings.LockedAgainst(step, door) && Doors?.KeyTo(door.Guid) is null;

    /// <summary>
    /// The lock of the door she stands at. ACE takes a key's Use only on a shut, locked door, and a door opened once shuts and locks again its reset interval later (<c>UnlockerHelper.UseUnlocker</c>, Lock.cs; <c>Door.Reset</c>,
    /// Door.cs @95ef426d), so each try reads the lock first. True while the step takes the frame.
    /// </summary>
    private bool StepDoorKey(in DoorStep step, in NavDoor door, double now)
    {
        if (!DoorCrossings.LockedAgainst(step, door))
        {
            if (_keyUses > 0)
            {
                DoorsUnlocked++;
                _log.Info(LogCategory, "the key took the lock off the door", new LogField("name", Options.Name), new LogField("door", Hex(step.Guid)), new LogField("waited_s", now - _keyUsedAt));
                ResetDoorKey();
            }

            return false;
        }

        ReleaseAll();
        _lastProgressTime = now;
        if (_keyHandle is { IsCompleted: true, Outcome: { Kind: ActionOutcomeKind.Refused or ActionOutcomeKind.DryRun or ActionOutcomeKind.Cancelled or ActionOutcomeKind.NotImplemented } refused })
        {
            End(NavRunState.Blocked, string.Create(CultureInfo.InvariantCulture, $"door-use-refused: the key's Use on door {Hex(step.Guid)} was {refused.Kind}: {refused.Detail}"), now);
            return true;
        }

        if (_keyUses > 0 && now - _keyUsedAt < Options.DoorOpenSeconds)
        {
            return true;
        }

        if (Doors!.KeyTo(step.Guid) is not { } key)
        {
            EndLocked(step, door, "stopped at", now);
            return true;
        }

        if (_keyUses >= 2)
        {
            End(NavRunState.Blocked, string.Create(CultureInfo.InvariantCulture, $"{KeyNoUnlockFailure}: door {Hex(step.Guid)} ({door.Name ?? "?"}) is still locked {Options.DoorOpenSeconds:F1} s after its key 0x{key:X8} was used on it twice"), now);
            return true;
        }

        _keyHandle = Doors.Unlock(step.Guid, key);
        _keyUses++;
        _keyUsedAt = now;
        _log.Info(LogCategory, _keyUses == 1 ? "stopped at a locked door: using its key" : "the door is still locked: using its key again", new LogField("name", Options.Name), new LogField("purpose", "door"), new LogField("door", Hex(step.Guid)), new LogField("key", Hex(key)));
        return true;
    }

    private static string Hex(uint guid) => "0x" + guid.ToString("X8", CultureInfo.InvariantCulture);
}
