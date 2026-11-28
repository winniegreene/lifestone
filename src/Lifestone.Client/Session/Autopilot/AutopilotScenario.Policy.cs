using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The run's read of the process's pins and keeps (<see cref="AutopilotOptions.Policy"/>) at its safe points (docs/instructions.md section 4, "Pins and keeps").</summary>
public sealed partial class AutopilotScenario
{
    private uint _policyGuid;
    private GameState? _policyState;

    /// <summary>The policy revision her last safe point read; 0 before the first read.</summary>
    public long PolicyRead { get; private set; }

    /// <summary>
    /// Reads the policy when its revision, her guid or the session's read model moved since the last read, and states the pins to the session's wardrobe and the keeps to its <see cref="OrderKeeps"/>. It is called at the head of
    /// the known state, before the start audit, and at the head of the fight's lull: a station under way keeps the set it started with. A policy of another character's guid states none. Whether anything is in force is the read
    /// model's, which outlives a run: an empty policy clears the pins and keeps an earlier run on the same session stated.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="where">The safe point, in words: <c>known state</c> or <c>lull</c>.</param>
    internal void ReadPolicy(IGameSessionView session, string where)
    {
        ArgumentNullException.ThrowIfNull(session);
        var policy = _options.Policy;
        var state = session.State;
        var self = state.Self.Guid;
        ExpirePins(session, policy);
        var revision = policy.Revision;
        if (revision == PolicyRead && self == _policyGuid && ReferenceEquals(state, _policyState))
        {
            return; // one compare a safe point: the sets are rebuilt only when one of the three moved
        }

        _policyGuid = self;
        _policyState = state;
        PolicyRead = revision;
        var data = policy.For(self);
        var pins = data?.Pins ?? [];
        var keeps = data?.Keeps ?? [];
        var discards = data?.Discards ?? [];
        var foreign = data is null && (policy.Pins.Count > 0 || policy.Keeps.Count > 0 || policy.Discards.Count > 0);
        var stating = pins.Count > 0 || keeps.Count > 0 || discards.Count > 0;
        var wardrobe = Wardrobe.For(state);
        var held = OrderKeeps.For(state);
        if (!stating && !foreign && wardrobe.Pins.Count == 0 && held.Count == 0 && held.Discards.Count == 0)
        {
            return; // nothing is in force in the session's read model, nor stated now: the run is today's, line for line
        }

        var reasons = keeps.ToDictionary(k => k.Wcid, KeepReason);
        wardrobe.StatePins(pins.Select(p => p.Guid).ToHashSet(), revision);
        held.State(reasons, revision);
        held.StateDiscards(discards.ToDictionary(d => d.Guid, DiscardReason));
        _log.Info(LogCategory, foreign
            ? string.Create(CultureInfo.InvariantCulture, $"autopilot policy: read at the {where}: none in force: the policy is 0x{policy.CharacterGuid:X8}'s, not hers (0x{self:X8}); revision {revision}")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"autopilot policy: read at the {where}: {pins.Count} pin(s), {keeps.Count} keep(s), revision {revision}{(stating ? ": pins " + (pins.Count == 0 ? "none" : string.Join(", ", pins.Select(p => string.Create(CultureInfo.InvariantCulture, $"0x{p.Guid:X8}")))) + "; keeps " + (keeps.Count == 0 ? "none" : string.Join("; ", reasons.Values)) : string.Empty)}{(discards.Count == 0 ? string.Empty : "; discards " + string.Join("; ", discards.Select(DiscardReason)))}"));
    }

    /// <summary>
    /// Ends the pin claims whose lifetime is over (docs/instructions.md section 16, "2026-11-26, pin lifetimes"), read with her live level and the session's clock, only while the policy is hers. Each pin that ends logs
    /// <c>pin-ended 0x&lt;guid&gt; '&lt;name&gt;': &lt;reason&gt;</c> and adds a line to the HUD's story; the runner saves the book at its next tick (<see cref="TakePinsExpired"/>).
    /// </summary>
    private void ExpirePins(IGameSessionView session, OrderPolicy policy)
    {
        var state = session.State;
        if (policy.Pins.Count == 0 || policy.For(state.Self.Guid) is null)
        {
            return;
        }

        var level = AutopilotHostLogic.LevelOf(session);
        var (ended, changed) = policy.Expire(level, session.Clock.Time.GetUtcNow());
        _pinsExpired |= changed;
        foreach (var end in ended)
        {
            var guid = end.Pin.Guid;
            var name = state.Objects.TryGet(guid, out var item) ? item.Name : null;
            var worn = state.Self.Inventory.Find(guid) is { Held: true, Kind: InventoryPlaceKind.Equipped };
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pin-ended 0x{guid:X8} '{name ?? "?"}': {end.Reason}; revision {policy.Revision}"));
            _story.Add(_clock, AutopilotPlain.PinEnded(name, worn, end.Last));
        }
    }

    private bool _pinsExpired;

    /// <summary>True once since the last call when a safe point ended pin claims by their lifetime: the runner saves the book.</summary>
    public bool TakePinsExpired()
    {
        var expired = _pinsExpired;
        _pinsExpired = false;
        return expired;
    }

    /// <summary>A discard's reason as the drop names it: <c>discard 0x&lt;guid&gt; '&lt;name&gt;' by &lt;ids&gt;</c>.</summary>
    private static string DiscardReason(PolicyDiscard discard) => string.Create(CultureInfo.InvariantCulture, $"discard 0x{discard.Guid:X8} '{discard.Name}' by {string.Join(", ", discard.By)}");

    /// <summary>A keep's reason as the sale names it: <c>keep &lt;wcid&gt; (&lt;have&gt;) by &lt;ids&gt;</c>.</summary>
    private static string KeepReason(PolicyKeep keep) => string.Create(CultureInfo.InvariantCulture, $"keep {keep.Wcid} ({keep.Have}) by {string.Join(", ", keep.By)}");
}
