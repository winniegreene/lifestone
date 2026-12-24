using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The buff pass of a character that casts none of its own (<see cref="CharacterPolicy.NoOwnBuffs"/>). A station that ends at once stands in its place wherever the outer loop begins a pass, so what follows a pass follows here,
/// with the buff bot's lines alone.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The log line's prefix.</summary>
    internal const string OwnPassPrefix = "buff: own pass: ";

    private int _ownPassSaidIn = -1; // the cycle the skip was last said in: a cycle has one visit home

    /// <summary><paramref name="words"/> of a sentence that promise the character's own pass, or nothing for a character whose pass is passed over.</summary>
    private string WithOwnPass(string words) => _session?.State.Policy.NoOwnBuffs is not null ? string.Empty : words;

    /// <summary>The station in place of <paramref name="spec"/> when it is a pass the character casts none of, or null: the factory makes the station.</summary>
    private SkippedPass? OwnPassSkipped(StationSpec spec)
    {
        if (spec.Kind != StationKinds.Buff || _session?.State.Policy.NoOwnBuffs is not { } why)
        {
            return null;
        }

        if (_ownPassSaidIn != _cycle)
        {
            _ownPassSaidIn = _cycle;
            _log.Info(LogCategory, $"{OwnPassPrefix}passed over: {why}: the buff bot's lines stand alone");
        }

        return new SkippedPass(spec.Name);
    }

    /// <summary>A pass that needs nothing, casts nothing and ends well at its first step.</summary>
    private sealed class SkippedPass(string name) : IStation, IStationRun
    {
        public string Name => name;

        public StationNeeds Needs => StationNeeds.None;

        public string Stage => "done";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => true;

        public IStationRun Start(JourneyContext context) => this;

        public ScenarioStatus Step(IGameSessionView session, double now) => ScenarioStatus.Succeeded;

        public string VerdictFields() => "pass=skipped";
    }
}
