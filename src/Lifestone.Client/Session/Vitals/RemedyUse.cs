using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Vitals;

/// <summary>A kit or a drink in his hands, as the panel tells it.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Vital">What it gives back: <see cref="Remedies.Health"/> or <see cref="Remedies.Stamina"/>.</param>
/// <param name="Level">That vital when he began to use it.</param>
/// <param name="Max">Its maximum.</param>
public readonly record struct RemedyUse(string Name, int Vital, uint Level, uint Max)
{
    private static readonly ConditionalWeakTable<GameState, Cell> PerSession = [];

    /// <summary>What is in use now, whoever asked for it (<see cref="FieldHeal"/>); null with nothing.</summary>
    public static RemedyUse? Now(GameState state) => PerSession.TryGetValue(state, out var cell) ? cell.Use : null;

    internal static void Note(GameState state, RemedyUse? use) => PerSession.GetOrCreateValue(state).Use = use;

    private sealed class Cell
    {
        public RemedyUse? Use { get; set; }
    }
}
