using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// Each ground's corpse rate survives a relaunch in the checkpoint (<see cref="AutopilotCheckpoint.CorpseRates"/>), as her measured use does: read at the start before the checkpoint's load, carried into the session's
/// <see cref="CycleLoad"/> (and into a reconnect's new read model at its next run), and written back with this session's reads over it. The loot table's floor prices a cycle's opening with it (docs/loot-table.md, "The rule").
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The rates read from the checkpoint at the start (corpses a second, by ground), or null.</summary>
    private Dictionary<string, double>? _corpseRates;

    /// <summary>Read at the start, before the checkpoint's load: the rates are the character's (<see cref="AutopilotCheckpoint.ReadCorpseRates"/>).</summary>
    private void RecallCorpseRates()
    {
        _corpseRates = AutopilotCheckpoint.ReadCorpseRates(_checkpoints!, _context.Character, _characterGuid, out var why);
        _log.Info(LogCategory, _corpseRates is null
            ? $"autopilot loot: no corpse rate is carried: {why}"
            : $"autopilot loot: the corpse rates carried from {why}: {string.Join(", ", _corpseRates.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => FormattableString.Invariant($"{r.Key} {r.Value * 3600:0} an hour")))}");
        CarryCorpseRates();
    }

    /// <summary>Carries the checkpoint's rates into the session's cycle load for the grounds it has not read itself (a reconnect's new read model gets them here too).</summary>
    private void CarryCorpseRates()
    {
        if (_corpseRates is { Count: > 0 } rates && _session is { } session && CycleLoad.For(session.State).Carry(rates) is var taken && taken > 0)
        {
            _log.Info(LogCategory, FormattableString.Invariant($"autopilot loot: {taken} corpse rate(s) of an earlier session carried into this session's load cycles"));
        }
    }

    /// <summary>The rates to write: the session's (its own reads over the carried ones), else the carried ones.</summary>
    private IReadOnlyDictionary<string, double>? CorpseRatesNow() =>
        _session is { } session && CycleLoad.For(session.State).Rates is { Count: > 0 } rates ? rates : _corpseRates;
}
