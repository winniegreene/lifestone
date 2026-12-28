using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>What the experience spend has warned of this session: a gap that stands at every level-up is a warning once, not at each.</summary>
public sealed class SpendNotes
{
    private static readonly ConditionalWeakTable<GameState, SpendNotes> PerSession = new();
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);

    /// <summary>The notes of the session behind <paramref name="state"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static SpendNotes For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>True the first time <paramref name="what"/> is asked about.</summary>
    /// <param name="what">What would be said.</param>
    public bool First(string what) => _said.Add(what);
}
