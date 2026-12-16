using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>
/// Each piece's <see cref="OutfitVector"/>, weighed as she loots it (on the thinking thread) and kept by guid for the outfit search's pool (docs/rating.md, "The outfit search"). An entry holds while the piece, its
/// appraisal and the skills it was read on (<see cref="StampOf"/>) are the same; any change weighs the piece again. Thread-safe.
/// </summary>
public sealed class OutfitWeighing
{
    /// <summary>The skill ids a stamp reads: ACE's Skill enum, 1 Axe to 54 Summoning, with room.</summary>
    private const uint LastSkill = 60;

    /// <summary>The primary attributes, 1 Strength to 6 Self.</summary>
    private const uint LastAttribute = 6;

    private static readonly ConditionalWeakTable<GameState, OutfitWeighing> PerSession = new();
    private readonly ConcurrentDictionary<uint, (GearCandidate Piece, string Stamp, OutfitVector Vector)> _weighed = new();
    private int _kept;
    private int _weighedNow;

    /// <summary>The weighing of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static OutfitWeighing For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new OutfitWeighing());
    }

    /// <summary>The fast scores of the session's searches by sheet, kept from one visit to the next (<see cref="OutfitFastMemo"/>).</summary>
    public OutfitFastMemo Scores { get; } = new();

    /// <summary>The vectors <see cref="Vector"/> answered from what was weighed before.</summary>
    public int Kept => _kept;

    /// <summary>The vectors <see cref="Vector"/> weighed on the spot.</summary>
    public int WeighedNow => _weighedNow;

    /// <summary>
    /// The numbers a vector reads of her (<see cref="OutfitVector.Of"/>: the activation's lore, level, heritage and skill limits; the wield's skills): her level, heritage, every skill's current and base value and
    /// class, and every primary attribute. Two stamps alike read alike.
    /// </summary>
    /// <param name="skills">Her numbers.</param>
    public static string StampOf(IGearSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        var c = CultureInfo.InvariantCulture;
        var stamp = new StringBuilder();
        stamp.Append(c, $"{skills.Level}/{skills.Heritage}");
        for (var s = 1u; s <= LastSkill; s++)
        {
            stamp.Append(c, $";{skills.Current(s)},{skills.Base(s)},{skills.AdvancementClass(s)}");
        }

        for (var a = 1u; a <= LastAttribute; a++)
        {
            stamp.Append(c, $";{skills.Attribute(a)},{skills.CurrentAttribute(a)}");
        }

        return stamp.ToString();
    }

    /// <summary>The vector of <paramref name="piece"/> on <paramref name="skills"/>: the one weighed before when the piece, its appraisal and <paramref name="stamp"/> are the same, else weighed now and kept.</summary>
    /// <param name="piece">The piece, appraised.</param>
    /// <param name="skills">Her numbers.</param>
    /// <param name="stamp">Their <see cref="StampOf"/>.</param>
    public OutfitVector Vector(GearCandidate piece, IGearSkills skills, string stamp)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(stamp);
        if (_weighed.TryGetValue(piece.Guid, out var held) && held.Piece == piece && held.Stamp == stamp)
        {
            Interlocked.Increment(ref _kept);
            return held.Vector;
        }

        var vector = OutfitVector.Of(piece, skills);
        _weighed[piece.Guid] = (piece, stamp, vector);
        Interlocked.Increment(ref _weighedNow);
        return vector;
    }

    /// <summary>Weighs <paramref name="pieces"/> ahead of the search. The thinking thread's: the pieces and the skills are frozen by the caller.</summary>
    /// <param name="pieces">Appraised pieces she looted.</param>
    /// <param name="skills">Her numbers, frozen.</param>
    public void Weigh(IReadOnlyList<GearCandidate> pieces, IGearSkills skills)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        var stamp = StampOf(skills);
        foreach (var piece in pieces)
        {
            Vector(piece, skills, stamp);
        }
    }
}
