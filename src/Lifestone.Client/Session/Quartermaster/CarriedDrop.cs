using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>
/// The drop of the pieces a discard order names that she carries, where she stands, one piece at a time and stepped by the caller each frame (docs/session.md section 117, "Retrieve and discard"). For each piece, check,
/// act, check: held, not pinned, its weenie not kept, appraised and not attuned (ACE refuses the drop of an attuned piece, Player_Inventory.cs:1389-1393 @95ef426d); a worn piece is taken off first
/// (<see cref="Wardrobe.SendTakeOff"/>); then the drop, and the check after reads her packs. A piece that fails is named by its token and left in her packs, and the next piece goes on.
/// </summary>
public sealed class CarriedDrop
{
    /// <summary>The wait for a piece's appraisal before its drop, as the town trip's discard drop waits (Lifestone's own: an IdentifyObject is answered in one round trip, Player.cs:252 @95ef426d).</summary>
    public const double AppraisalSeconds = 3;

    /// <summary>The wait for a worn piece to leave the worn set (Lifestone's own: an unwield is answered in one round trip, Player_Inventory.cs HandleActionPutItemInContainer @95ef426d).</summary>
    public const double TakeOffSeconds = 3;

    /// <summary>The wait for a dropped piece to leave her packs, as the town trip's discard drop waits.</summary>
    public const double DropSeconds = 2;

    /// <summary>The longest wait for an act's own answer before its wait above starts (Lifestone's own: above every inventory action's own bound in <c>ActionPolicy</c>, which ends each handle).</summary>
    public const double AnswerSeconds = 30;

    private enum Phase
    {
        Check,
        Appraising,
        TakingOff,
        Dropping,
    }

    private readonly IReadOnlyList<(uint Guid, string Name)> _pieces;
    private readonly Action<string> _log;
    private readonly List<(uint Guid, string Name)> _gone = [];
    private readonly List<(uint Guid, string Name, string Token)> _left = [];
    private int _next;
    private Phase _phase;
    private ActionHandle? _handle; // the act in flight: a later act queues behind it, so each wait starts at its answer
    private double _wait;
    private double _until;
    private double _answerUntil;

    /// <summary>Creates the drop.</summary>
    /// <param name="pieces">The pieces she carries, in the order's order.</param>
    /// <param name="log">Each check and act, in words.</param>
    public CarriedDrop(IReadOnlyList<(uint Guid, string Name)> pieces, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(log);
        _pieces = pieces;
        _log = log;
    }

    /// <summary>The pieces dropped and gone from her packs, in order.</summary>
    public IReadOnlyList<(uint Guid, string Name)> Gone => _gone;

    /// <summary>The pieces left in her packs, each with the token of why.</summary>
    public IReadOnlyList<(uint Guid, string Name, string Token)> Left => _left;

    /// <summary>True once every piece has been dropped or left.</summary>
    public bool Done => _next >= _pieces.Count;

    /// <summary>One frame: false once every piece has been dropped or left.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The caller's clock, in seconds.</param>
    public bool Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        while (!Done)
        {
            var (guid, name) = _pieces[_next];
            var inventory = session.State.Self.Inventory;
            switch (_phase)
            {
                case Phase.Check:
                    if (CheckBefore(session, guid) is { } token)
                    {
                        Leave(guid, name, token);
                        continue;
                    }

                    if (!session.TryGetAppraisal(guid, out _))
                    {
                        _log(Text($"'{name}' 0x{guid:X8}: no appraisal yet, and ACE refuses the drop of an attuned piece, which only the appraisal reads: it is appraised first"));
                        Begin(Phase.Appraising, session.Actions.Identify(guid, ActionSource.Automation), AppraisalSeconds, now);
                        return true;
                    }

                    Begin(Phase.Appraising, null, 0, now);
                    continue;
                case Phase.Appraising:
                    if (!session.TryGetAppraisal(guid, out var appraisal))
                    {
                        if (Waiting(now))
                        {
                            return true;
                        }

                        Leave(guid, name, StorageOrderRule.Unappraised, Text($"its appraisal did not come within {AppraisalSeconds:0} s"));
                        continue;
                    }

                    if (GearScore.Attuned(appraisal))
                    {
                        Leave(guid, name, StorageOrderRule.Attuned, "it is attuned: ACE refuses its drop (Player_Inventory.cs:1389-1393 @95ef426d)");
                        continue;
                    }

                    if (inventory.TryGetEquipped(guid, out _))
                    {
                        var off = Wardrobe.SendTakeOff(session, new WieldBlocker(guid, name));
                        _log(Text($"'{name}' 0x{guid:X8} is worn: it comes off first ({off.Summary})"));
                        Begin(Phase.TakingOff, off, TakeOffSeconds, now);
                        return true;
                    }

                    return Drop(session, guid, name, now);
                case Phase.TakingOff:
                    if (inventory.TryGetEquipped(guid, out _))
                    {
                        if (Waiting(now))
                        {
                            return true;
                        }

                        Leave(guid, name, StorageOrderRule.TakeOffRefused, Text($"still worn {TakeOffSeconds:0} s after the take-off's answer ({Outcome()})"));
                        continue;
                    }

                    return Drop(session, guid, name, now);
                default:
                    if (inventory.Contains(guid) || Waiting(now, holdOnly: true))
                    {
                        if (Waiting(now))
                        {
                            return true;
                        }

                        Leave(guid, name, StorageOrderRule.DropRefused, Text($"still in her packs {DropSeconds:0} s after the drop's answer ({Outcome()})"));
                        continue;
                    }

                    _log(Text($"'{name}' 0x{guid:X8}: check after: gone from her packs"));
                    _gone.Add((guid, name));
                    Advance();
                    continue;
            }
        }

        return false;
    }

    /// <summary>The check before, read again right before the drop: held, not pinned, its weenie not kept; the token that leaves the piece, or null.</summary>
    private static string? CheckBefore(IGameSessionView session, uint guid)
    {
        var state = session.State;
        if (!state.Self.Inventory.Contains(guid))
        {
            return StorageOrderRule.NotHeld;
        }

        if (Wardrobe.For(state).IsPinned(guid))
        {
            return StorageOrderRule.Pinned;
        }

        return state.Objects.TryGet(guid, out var o) && OrderKeeps.For(state).ReasonOf(o.Weenie.WeenieClassId) is not null ? StorageOrderRule.Kept : null;
    }

    /// <summary>The act: the check before once more (a pin or a keep may have come since), then the drop.</summary>
    private bool Drop(IGameSessionView session, uint guid, string name, double now)
    {
        if (CheckBefore(session, guid) is { } token)
        {
            Leave(guid, name, token);
            return true;
        }

        var drop = session.Actions.Drop(guid, ActionSource.Automation);
        _log(Text($"'{name}' 0x{guid:X8}: dropped where she stands ({drop.Summary})"));
        Begin(Phase.Dropping, drop, DropSeconds, now);
        return true;
    }

    private void Begin(Phase phase, ActionHandle? handle, double wait, double now) =>
        (_phase, _handle, _wait, _until, _answerUntil) = (phase, handle, wait, double.NaN, now + AnswerSeconds);

    /// <summary>
    /// True while the act waits: for its own answer (at most <see cref="AnswerSeconds"/>), then for its wait from the answer. With <paramref name="holdOnly"/>, true only while the answer is owed: the next piece's act is never
    /// sent behind one in flight.
    /// </summary>
    private bool Waiting(double now, bool holdOnly = false)
    {
        if (_handle is { Outcome: null } && now < _answerUntil)
        {
            return true;
        }

        if (holdOnly)
        {
            return false;
        }

        if (double.IsNaN(_until))
        {
            _until = now + _wait;
        }

        return now < _until;
    }

    private string Outcome() => _handle?.Outcome is { } o ? o.Kind.ToString() + (o.Detail is { } d ? ": " + d : string.Empty) : "no answer";

    private void Leave(uint guid, string name, string token, string? why = null)
    {
        var words = why ?? token switch
        {
            StorageOrderRule.NotHeld => "it is no longer in her packs",
            StorageOrderRule.Pinned => Text($"it is pinned: the unpin goes first (/unpin 0x{guid:X8})"),
            StorageOrderRule.Kept => "its kind is kept by the owner: the unkeep goes first",
            _ => token,
        };
        _log(Text($"'{name}' 0x{guid:X8}: not dropped: {token}: {words}"));
        _left.Add((guid, name, token));
        Advance();
    }

    private void Advance()
    {
        _next++;
        _phase = Phase.Check;
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
