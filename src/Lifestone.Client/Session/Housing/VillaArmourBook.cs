using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Housing;

/// <summary>
/// The appraisals of the armour pieces in the villa's chests, one book a session: a chest's items are read only with it open, and the wardrobe weighs a set by each piece's appraisal, so the storage trip records each piece it
/// moves into a chest (read before the move) and each wearable it finds unrecorded in an open chest (appraised there). <see cref="Pieces"/> answers only for a piece the chest's memory still lists
/// (<see cref="VillaChestMemory"/>), so a piece taken out by hand or by another trip drops out. docs/session.md section 117, "The armour in the chests".
/// </summary>
public sealed class VillaArmourBook
{
    private static readonly ConditionalWeakTable<GameState, VillaArmourBook> PerSession = new();
    private readonly Dictionary<uint, (uint Chest, GearCandidate Piece)> _pieces = [];

    /// <summary>The book of the session behind <paramref name="state"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static VillaArmourBook For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>True when the book holds a record of <paramref name="guid"/>.</summary>
    /// <param name="guid">The item.</param>
    public bool Knows(uint guid) => _pieces.ContainsKey(guid);

    /// <summary>Records <paramref name="piece"/> as stored in <paramref name="chest"/>.</summary>
    /// <param name="chest">The chest's guid.</param>
    /// <param name="piece">The piece with its appraisal.</param>
    public void Stored(uint chest, GearCandidate piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        _pieces[piece.Guid] = (chest, piece);
    }

    /// <summary>Forgets <paramref name="guid"/> (taken out of its chest).</summary>
    /// <param name="guid">The item.</param>
    public bool Took(uint guid) => _pieces.Remove(guid);

    /// <summary>Empties the book (a test).</summary>
    public void Clear() => _pieces.Clear();

    /// <summary>The recorded pieces that <paramref name="memory"/> still lists in their chest, with the chest.</summary>
    /// <param name="memory">What the chests held as this session last saw them.</param>
    public IReadOnlyList<(uint Chest, GearCandidate Piece)> Pieces(VillaChestMemory memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        return [.. _pieces.Values.Where(p => memory.Holding(p.Chest).Any(t => t.Guid == p.Piece.Guid)).OrderBy(p => p.Piece.Guid)];
    }
}
