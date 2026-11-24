using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Radar;

/// <summary>
/// The radar's and the selection's fellowship relations from the session's fellowship (retail-gap S08; <c>ClientFellowshipSystem::IsFellow</c> and <c>IsFellowshipLeader</c>): a decorator over whatever
/// relations were set before, to which the allegiance question is passed. The fellowship tab sets it when it is built and puts the wrapped relations back when it is disposed. Data only: the radar and
/// the selection indicator draw what they already draw for a fellow (their code is other slices').
/// </summary>
/// <param name="state">The session's read model.</param>
/// <param name="inner">The relations this one wraps (their <see cref="IsAllegianceMember"/> answers).</param>
public sealed class FellowshipRelations(GameState state, IRadarRelations inner) : IRadarRelations
{
    /// <summary>The relations this one wraps.</summary>
    public IRadarRelations Inner { get; } = inner ?? IRadarRelations.None;

    /// <inheritdoc/>
    public bool IsFellow(uint guid) => guid != 0 && state.Fellowship is { } f && f.IsFellow(guid);

    /// <inheritdoc/>
    public bool IsFellowshipLeader(uint guid) => guid != 0 && state.Fellowship is { } f && f.Leader == guid;

    /// <inheritdoc/>
    public bool IsAllegianceMember(uint guid) => Inner.IsAllegianceMember(guid);
}
