using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// The stamina of a role that casts nothing in the field, in a fight: a stamina kit or a stamina drink of the pack (<see cref="FieldHeal"/>) before the last of it is gone (<see cref="StaminaNeed"/>). docs/hazzard.md, "How he
/// stays alive".
/// </summary>
/// <param name="log">The fight's log.</param>
/// <param name="category">Its category.</param>
internal sealed class FieldStamina(ILogSink log, string category)
{
    /// <summary>The least a swing takes (<see cref="SwingMath.Stamina"/>).</summary>
    private const int LeastSwingCost = 1;

    private readonly FieldHeal _pack = new(log, category, Remedies.Stamina);
    private bool _casts; // the spell's move runs
    private bool _spellNext; // it goes once the server holds no swing of his
    private AttacksOnHim _attacks = new(), _landed = new();
    private (long Attacks, long Landed) _before = (-1, 0);

    /// <summary>True while a kit, a drink or the caster of the spell is in his hands.</summary>
    public bool Pending => _pack.Pending || _casts;

    /// <summary>Forgets the attacks of the last fight.</summary>
    public void BeginFight() => (_attacks, _landed, _before, _spellNext) = (new AttacksOnHim(), new AttacksOnHim(), (-1, 0), false);

    /// <summary>Asks the server for one more thing of the pack that it has not described yet (<see cref="FieldHeal.Learn"/>).</summary>
    public void Learn(IGameSessionView session, double clock) => _pack.Learn(session, clock);

    /// <summary>True when the fight with <paramref name="target"/> calls for a kit or a drink. Asked each frame, as it counts the attacks on him.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="target">The creature he fights, or 0.</param>
    /// <param name="swing">What <see cref="SwingChoice"/> says of it, or null before it was asked: then only an attack on him calls for a drink.</param>
    public bool Wanted(IGameSessionView session, double clock, uint target, SwingAnswer? swing)
    {
        ArgumentNullException.ThrowIfNull(session);
        var board = ThreatBoard.For(session);
        var heard = board.Hits + board.Evades;
        _before = _before.Attacks < 0 ? (heard, board.Hits) : _before;
        var attacks = _attacks.PerSecond(clock, (int)Math.Min(heard - _before.Attacks, int.MaxValue));
        var landed = _landed.PerSecond(clock, (int)Math.Min(board.Hits - _before.Landed, int.MaxValue));
        if ((swing is null && attacks <= 0) || !session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax))
        {
            return false;
        }

        if (_spellNext && SecondWind.Of(session.State).Called(clock))
        {
            return true;
        }

        _spellNext = false;
        var left = session.State.Objects.TryGet(target, out var it) && it.Health is { } share ? Math.Clamp(share, 0, 1) : 1;
        var swings = swing?.Kill is { } kill ? kill.Swings * left : double.NaN;
        var taken = attacks > 0 ? SwingDefence.StaminaTaken(attacks, landed / attacks, SwingDefence.Spared(session.State.Self.Qualities, missile: false)) : 0;
        var input = new StaminaNeedInput(stamina, staminaMax, swing?.Choice?.Stamina ?? LeastSwingCost, swing?.Choice?.Clock.Seconds ?? 0, swings, taken, _pack.SecondsToGive(session, stamina, staminaMax));
        return StaminaNeed.Decide(in input) != StaminaCall.Enough;
    }

    /// <summary>The kit or the drink he would use now, or null with none. Nothing is sent.</summary>
    public Remedy? Choice(IGameSessionView session, double clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        return !_pack.Aside(clock) && session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax) ? _pack.Look(session, stamina, staminaMax, default).Use : null;
    }

    /// <summary>
    /// Uses it, and reads what it did. True while it is in his hands. With nothing in the pack the spell goes where the race calls for it (<see cref="SecondWind.Call"/>). It needs both his hands, so a swing the server still holds is
    /// ended first.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="run">The run of swings that is on, or null.</param>
    public bool Use(IGameSessionView session, double clock, SwingRun? run)
    {
        ArgumentNullException.ThrowIfNull(session);
        var wind = SecondWind.Of(session.State);
        if (_casts)
        {
            return _casts = wind.Step(session, clock);
        }

        if (StaminaWays.Choose(onHim: true, spell: wind.Called(clock), rest: false, drink: _pack.Pending || Choice(session, clock) is not null) != StaminaWay.Spell)
        {
            _ = _pack.Step(session, clock, default, "stamina");
            return _pack.Pending;
        }

        if (run is { ServerHolds: true } or { State: not (SwingState.Idle or SwingState.Ended) })
        {
            _spellNext = true;
            run.Stop("his stamina is gone, and the spell that gives it back needs his hands", clock);
            return false;
        }

        (_spellNext, _casts) = (false, wind.BeginInFight(session, clock));
        return _casts;
    }

    /// <summary>One frame of the fight, for a caller with nothing of its own to do before a kit or a drink. True while one is in his hands.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="target">The creature he fights.</param>
    /// <param name="swing">See <see cref="Wanted"/>.</param>
    /// <param name="run">The run of swings that is on, or null.</param>
    public bool Step(IGameSessionView session, double clock, uint target, SwingAnswer? swing, SwingRun? run = null)
    {
        if (!Pending)
        {
            Learn(session, clock);
            if (!Wanted(session, clock, target, swing))
            {
                return false;
            }
        }

        return Use(session, clock, run);
    }
}
