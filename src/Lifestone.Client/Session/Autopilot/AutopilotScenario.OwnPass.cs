using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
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

    private (HandsMove Move, bool Resting) _handsSaid;

    /// <summary>
    /// Each frame, for a role that swings: the panel says what a swap for its own buffs does with the weapon and the shield, whichever station runs the pass. With the caster in the hand, peace is the pass's wait for mana
    /// (<see cref="BuffCycle"/>).
    /// </summary>
    private void NoteHands(IGameSessionView session)
    {
        if (session.State.Policy.Role.CastsInTheField)
        {
            return;
        }

        var aside = HandsAside.Of(session.State);
        var said = (aside.Move, aside.Move == HandsMove.Aside && session.State.Self.Qualities.CombatMode == CombatModes.NonCombat);
        if (said == _handsSaid)
        {
            return;
        }

        _handsSaid = said;
        if (aside.InWords(session.State) is { } hands && AutopilotPlain.Hands(said.Move, hands, said.Item2, SwapQuiet.Blocks(session, session.Clock.Now) is not null) is { } plain)
        {
            Plain = plain;
            if (plain.Story is { } line)
            {
                _story.Add(_clock, line);
            }
        }
    }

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

    /// <summary>
    /// <paramref name="fight"/> when it keeps the buff lines up itself, or null. It does so with casts between its kills, so only for a role that casts in the field. A role that swings puts its weapon away for a pass, so its fight stops
    /// for one instead, where nothing can reach it (<see cref="SwapQuiet"/>).
    /// </summary>
    private static IBuffRefreshFight? KeepsItsLines(IGameSessionView session, IStoppableFight? fight) => session.State.Policy.Role.CastsInTheField ? fight as IBuffRefreshFight : null;

    /// <summary>Why the fight is not stopped for a buff pass now, or null: a hostile in reach, and for a role that swings whatever keeps a caster out of its hands. Its pass asks the same before the hands are emptied.</summary>
    private string? PassWaits(IGameSessionView session) =>
        !session.State.Policy.Role.CastsInTheField ? SwapQuiet.Blocks(session, session.Clock.Now) : HostileInReach(out var what) ? what : null;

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
