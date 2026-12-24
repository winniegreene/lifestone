using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Fighter;

/// <summary>One blow of the character's, as the server told of it.</summary>
/// <param name="Creature">The guid of the creature it was at, or 0 when it is not known.</param>
/// <param name="Name">The name the server's notice gave.</param>
/// <param name="Damage">What it took; 0 when the creature evaded it.</param>
/// <param name="Landed">False when the creature evaded it.</param>
/// <param name="At">The session's time.</param>
public readonly record struct Blow(uint Creature, string Name, uint Damage, bool Landed, double At);

/// <summary>
/// The character's blows, landed and evaded, one log a session. The server's notice of a blow holds the creature's name and no id (<c>GameEventAttackerNotification</c> @95ef426d), so a blow is the target's the server holds for
/// him, when the name is that one's (<see cref="TargetOf"/>). Every reader that takes a blow off a creature's health asks here (docs/hazzard.md, "How he stays alive"). The blow that kills comes with no notice
/// (<c>Player.DamageTarget</c>, Player_Combat.cs:157).
/// </summary>
public sealed class BlowLog
{
    /// <summary>The blows held at most. The readers read each frame or each pick, so none is lost to them.</summary>
    public const int Capacity = 256;

    private static readonly ConditionalWeakTable<GameState, BlowLog> PerSession = [];

    private readonly IGameSessionView _session;
    private readonly Blow[] _blows = new Blow[Capacity];

    private BlowLog(IGameSessionView session)
    {
        _session = session;
        _ = session.Events.Subscribe<CombatEvent>(OnCombat);
    }

    /// <summary>The blows heard since the log was made.</summary>
    public long Total { get; private set; }

    /// <summary>The log of <paramref name="session"/>, made and listening on first use.</summary>
    public static BlowLog Of(IGameSessionView session)
    {
        if (!PerSession.TryGetValue(session.State, out var log))
        {
            PerSession.Add(session.State, log = new BlowLog(session));
        }

        return log;
    }

    /// <summary>The log of the session <paramref name="state"/> belongs to, or null when none was made: no blow was heard.</summary>
    public static BlowLog? Of(GameState state) => PerSession.TryGetValue(state, out var log) ? log : null;

    /// <summary>The blow number <paramref name="index"/> of <see cref="Total"/>, or null when it is past or no longer held.</summary>
    public Blow? this[long index] => index >= Math.Max(0, Total - Capacity) && index < Total ? _blows[index % Capacity] : null;

    /// <summary>The creature a blow of his was at: the target the server holds for him, when <paramref name="name"/> is its name, else 0.</summary>
    public static uint TargetOf(IGameSessionView session, string name)
    {
        var held = SwingHold.Of(session).Target;
        return held != 0 && session.State.Objects.TryGet(held, out var creature) && string.Equals(creature.Name, name, StringComparison.Ordinal) ? held : 0;
    }

    private void OnCombat(in CombatEvent e)
    {
        if (e.Kind is CombatEventKind.AttackLanded or CombatEventKind.AttackEvaded)
        {
            _blows[Total % Capacity] = new Blow(TargetOf(_session, e.Who), e.Who, e.Damage, e.Kind == CombatEventKind.AttackLanded, _session.Clock.Now);
            Total++;
        }
    }
}
