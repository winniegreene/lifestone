using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The one owner of a buff pass, one a session (docs/automation-engine.md section 2, stage E4): every cycle that casts or reads her buffs is made here, over the session's armour memory
/// (<see cref="ArmourBuffLedger.For"/>), so no caller can build a cycle with a ledger of its own (a second ledger casts no known armour line). The reads of what stands and what is due that cast nothing (the
/// outer loop's, the death handler's) share one reading cycle a session (<see cref="Reading"/>), so the two read alike and no read builds a throwaway cycle.
/// </summary>
public sealed class BuffPasses
{
    private static readonly ConditionalWeakTable<GameState, BuffPasses> PerSession = new();
    private BuffCycle? _reading;

    internal void Retune(Autopilot.AutopilotTuning tuning) => _reading?.Retune(tuning);

    private BuffPasses()
    {
    }

    /// <summary>The buff passes of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static BuffPasses For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new BuffPasses());
    }

    /// <summary>A cycle that runs passes (a buff station, the fight's top-up or refresh, the re-buff driver), over the session's armour memory.</summary>
    /// <param name="session">The session.</param>
    /// <param name="spells">The spell table.</param>
    /// <param name="options">The pass's options.</param>
    /// <param name="log">Where the cycle logs.</param>
    /// <param name="store">Where the ledger's seconds are kept across a log-off, or null.</param>
    /// <param name="profile">The buff profile, or null: the character's own.</param>
    public static BuffCycle Pass(IGameSessionView session, IReadOnlyDictionary<uint, SpellInfo> spells, BuffOptions options, ILogSink log, IArmourLedgerStore? store = null, IBuffProfile? profile = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Make(session, spells, options, log, store, profile);
    }

    /// <summary>The session's one reading cycle, made on first use with <paramref name="options"/>: its reads (what stands, what is due, where a pass runs) cast nothing.</summary>
    /// <param name="session">The session.</param>
    /// <param name="spells">The spell table.</param>
    /// <param name="options">The options of the first reader.</param>
    /// <param name="log">Where the cycle logs.</param>
    public static BuffCycle Reading(IGameSessionView session, IReadOnlyDictionary<uint, SpellInfo> spells, BuffOptions options, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(session);
        var passes = For(session.State);
        return passes._reading ??= Make(session, spells, options, log, store: null, profile: null);
    }

    /// <summary>The mana that the lines of his own need (<see cref="BuffCycle.ManaOwed"/>); 0 before the session's reading cycle is made.</summary>
    internal double ManaOwed(double now, bool ahead) => _reading?.ManaOwed(now, ahead) ?? 0;

    /// <summary>True when the pack holds what a cast of <paramref name="info"/> needs, as the reading cycle counts it.</summary>
    internal bool HasComponents(GameState state, SpellInfo info) => _reading?.HasComponents(info) ?? (LevelFloor.HeldFor(state, info.School) is not { } held || !LevelFloor.ShortOf(held, info, out _));

    /// <summary>The one construction of a cycle, with the swap of the character's hands around its casts.</summary>
    private static BuffCycle Make(IGameSessionView session, IReadOnlyDictionary<uint, SpellInfo> spells, BuffOptions options, ILogSink log, IArmourLedgerStore? store, IBuffProfile? profile) =>
        new BuffCycle(session, spells, options, log, ArmourBuffLedger.For(session.State), store, profile) { Swap = CasterSwap.For(session.Actions, session.State, (profile as FighterProfile)?.Template, log) };
}
