using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// A weapon or shield of the packs that the role's hands choose over the one they hold goes into the hand in the middle of a hunt: between two fights, before a ground's first, and with a creature on him that nothing in his hand hurts
/// (<see cref="RoleHands.BetterInPack"/>, <see cref="RoleHands.InPackAgainst"/>). A piece that stayed in the pack is tried once.
/// </summary>
/// <param name="log">The log.</param>
/// <param name="category">Its category.</param>
internal sealed class WeaponExchange(ILogSink log, string category)
{
    private readonly HashSet<uint> _stayed = [];
    private HandsRun? _run;
    private GearCandidate? _piece;
    private string _word = string.Empty;
    private string _sentence = string.Empty;

    public bool Runs => _run is not null;

    /// <summary>Begins it, and is false when <paramref name="piece"/> is null or was tried before.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="piece">What goes into the hand.</param>
    /// <param name="word">The first words of its log lines.</param>
    /// <param name="when">Why now, for the log.</param>
    /// <param name="sentence">What the player reads once it is in the hand.</param>
    /// <param name="against">The creature class it is chosen for, or 0: the creatures of the ground.</param>
    public bool Begin(GameState state, GearCandidate? piece, string word, string when, string sentence, uint against = 0)
    {
        if (piece is null || !_stayed.Add(piece.Guid))
        {
            return false;
        }

        log.Info(category, $"{word}: they hold {RoleHands.Names(state)} and choose '{piece.Name}' 0x{piece.Guid:X8}: it goes into the hand now, {when}");
        (_run, _piece, _word, _sentence) = (new HandsRun(against), piece, word, sentence);
        return true;
    }

    /// <summary>One step of it, true while it runs. Nothing may cut it: in the middle of it a hand is empty.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The session clock.</param>
    public bool Step(IGameSessionView session, double now)
    {
        if (_run is not { } run)
        {
            return false;
        }

        var status = run.Step(session, now);
        if (status == HandsStatus.Running)
        {
            return true;
        }

        var line = $"{_word}: {(status == HandsStatus.Failed ? "not filled" : "filled")}: {run.Why}";
        if (RoleHands.InHand(session.State, _piece!.Guid))
        {
            log.Info(category, line);
            _stayed.Remove(_piece.Guid);
            ArmourSetMemory.For(session.State).Say(_sentence);
        }
        else
        {
            log.Warn(category, line);
        }

        (_run, _piece) = (null, null);
        return false;
    }
}
