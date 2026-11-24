using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>
/// The keeps in force for one session's read model, by weenie class: the sale's <c>order-protected</c> row reads them (docs/instructions.md section 4, "Pins and keeps"). One a read model, as <see cref="Wardrobe"/>; the run states
/// them at its safe points from the process's policy.
/// </summary>
public sealed class OrderKeeps
{
    private static readonly ConditionalWeakTable<GameState, OrderKeeps> PerSession = new();
    private IReadOnlyDictionary<uint, string> _reasons = new Dictionary<uint, string>();

    private OrderKeeps()
    {
    }

    /// <summary>The keeps of a session, made on first use, empty.</summary>
    /// <param name="state">The session's read model.</param>
    public static OrderKeeps For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new OrderKeeps());
    }

    /// <summary>The policy revision the keeps were stated from; 0 before the first statement.</summary>
    public long Revision { get; private set; }

    /// <summary>The weenie classes kept now.</summary>
    public int Count => _reasons.Count;

    /// <summary>Why the weenie is kept (<c>keep &lt;wcid&gt; (&lt;have&gt;) by &lt;ids&gt;</c>), or null when no keep stands for it.</summary>
    /// <param name="wcid">The weenie class id.</param>
    public string? ReasonOf(uint wcid) => _reasons.GetValueOrDefault(wcid);

    /// <summary>States the keeps in force, replacing the ones before; the set is copied.</summary>
    /// <param name="reasons">Each kept weenie class's reason.</param>
    /// <param name="revision">The policy revision they were read at.</param>
    internal void State(IReadOnlyDictionary<uint, string> reasons, long revision)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        _reasons = new Dictionary<uint, string>(reasons);
        Revision = revision;
    }

    /// <summary>The end of a discard dropped on the ground and gone from her packs.</summary>
    public const string Dropped = "dropped";

    private IReadOnlyDictionary<uint, string> _discards = new Dictionary<uint, string>();
    private readonly List<(uint Guid, string Outcome)> _discardEnds = [];

    /// <summary>
    /// The pieces on the discard list in force (docs/instructions.md section 4, "The discard list"), by guid, each with its reason (<c>discard 0x&lt;guid&gt; '&lt;name&gt;' by &lt;ids&gt;</c>): the next town trip drops them at home
    /// (<c>ResupplyRun.DropDiscards</c>).
    /// </summary>
    public IReadOnlyDictionary<uint, string> Discards => _discards;

    /// <summary>States the discards in force, replacing the ones before; the set is copied.</summary>
    /// <param name="discards">Each piece's reason, by guid.</param>
    internal void StateDiscards(IReadOnlyDictionary<uint, string> discards)
    {
        ArgumentNullException.ThrowIfNull(discards);
        _discards = new Dictionary<uint, string>(discards);
    }

    /// <summary>
    /// A discard the drop ended: <see cref="Dropped"/>, or the reason it is struck undropped (an attuned piece ACE refuses, one no longer held). It leaves the list in force at once, so the same trip never tries it again, and the
    /// run passes the end to the policy's owner (<see cref="TakeDiscardEnds"/>).
    /// </summary>
    /// <param name="guid">The piece.</param>
    /// <param name="outcome">Its end.</param>
    public void EndDiscard(uint guid, string outcome)
    {
        ArgumentException.ThrowIfNullOrEmpty(outcome);
        var rest = new Dictionary<uint, string>(_discards);
        rest.Remove(guid);
        _discards = rest;
        _discardEnds.Add((guid, outcome));
    }

    /// <summary>The discard ends since the last call, in order.</summary>
    internal IReadOnlyList<(uint Guid, string Outcome)> TakeDiscardEnds()
    {
        if (_discardEnds.Count == 0)
        {
            return [];
        }

        var ends = _discardEnds.ToList();
        _discardEnds.Clear();
        return ends;
    }
}
