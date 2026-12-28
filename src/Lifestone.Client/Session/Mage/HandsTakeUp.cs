using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// Between two fights a better weapon or shield of the packs goes into the hands (<see cref="RoleHands.BetterInPack"/>; docs/hazzard.md, "What his hands hold"). A hunt's loot and a quest's leg take it up by this one step.
/// </summary>
internal sealed class HandsTakeUp(Action<string> info, Action<string> warn)
{
    private readonly HashSet<uint> _leftInPack = []; // by an exchange: tried once each
    private GearCandidate? _piece;

    /// <summary>The exchange under way, or null. Nothing cuts it, for in the middle of it a hand is empty; it bounds itself (<see cref="HandsRun.MaxSeconds"/>).</summary>
    public HandsRun? Run { get; private set; }

    /// <summary>Begins an exchange when the packs hold a better piece and nothing attacks him, and steps the one under way. True while it runs.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock, in seconds.</param>
    /// <param name="ground">The name of the ground the piece is better on, for the player.</param>
    /// <param name="attacked">Whether a creature attacks him now.</param>
    public bool Step(IGameSessionView session, double clock, string ground, Func<bool> attacked)
    {
        var state = session.State;
        if (Run is null)
        {
            if (RoleHands.BetterInPack(state) is not { } better || _leftInPack.Contains(better.Guid) || attacked())
            {
                return false;
            }

            info(string.Create(CultureInfo.InvariantCulture, $"loot: hands: they hold {RoleHands.Names(state)} and choose '{better.Name}' 0x{better.Guid:X8}: it goes into the hand now, with nothing attacking"));
            _leftInPack.Add(better.Guid);
            (Run, _piece) = (new HandsRun(), better);
        }

        var status = Run.Step(session, clock);
        if (status == HandsStatus.Running)
        {
            return true;
        }

        var line = $"loot: hands: {(status == HandsStatus.Failed ? "not filled" : "filled")}: {Run.Why}";
        if (RoleHands.InHand(state, _piece!.Guid))
        {
            info(line);
            _leftInPack.Remove(_piece.Guid);
            ArmourSetMemory.For(state).Say(AutopilotPlain.FoundWeaponTaken(_piece.Name, ground));
        }
        else
        {
            warn(line);
        }

        (Run, _piece) = (null, null);
        return false;
    }
}
