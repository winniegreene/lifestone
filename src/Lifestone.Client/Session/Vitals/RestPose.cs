using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Animation;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// The posture of a rest that waits for a bar outside the keeper (the fight's rest before a pull, the buff pass's wait, the door's recharge): it lies her down where <see cref="RestPolicy.PostureOf"/> says so,
/// checks the server's echo, and stands her up before the rest's next action (docs/session.md section 108). Check, act, check: the stance is synced to peace first (retail refuses Sleeping outside it,
/// <c>CMotionInterp::DoMotion</c> 11.6096 0x00529930), the echo must show the posture within <see cref="RestEcho.WaitSeconds"/>, and a missing echo, a lost posture or a fall of health stands her for the rest of this rest.
/// </summary>
/// <param name="log">The log.</param>
/// <param name="category">The log's category.</param>
/// <param name="prefix">The owner's log prefix, as <c>rest:</c>.</param>
public sealed class RestPose(ILogSink log, string category, string prefix)
{
    private enum Pending
    {
        None,
        Stance,
        Lie,
        Stand,
    }

    private Pending _pending;
    private ActionHandle? _handle;
    private ActionHandle? _press;
    private bool _stanceSynced;
    private bool _failed;
    private bool _echoed;
    private double _sentAt;
    private uint _health;

    /// <summary>True while the lie key has been taken and she has not stood up.</summary>
    public bool Down { get; private set; }

    /// <summary>The lie-downs this pose took.</summary>
    public int LieDowns { get; private set; }

    /// <summary>A new rest: a posture that failed in the last one may be tried again.</summary>
    public void Begin() => (_failed, _stanceSynced) = (false, false);

    /// <summary>One frame of the rest's wait: lies her down where the policy says so and <paramref name="quiet"/> holds. True while an action of its own is in flight (the caller waits).</summary>
    /// <param name="state">The read model.</param>
    /// <param name="actions">The Action API.</param>
    /// <param name="now">The session clock's time.</param>
    /// <param name="quiet">True when nothing that can attack her is in sight (the owner's rest's own read).</param>
    public bool Step(GameState state, IActionApi actions, double now, bool quiet)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(actions);
        if (Settle(now))
        {
            return true;
        }

        if (Down)
        {
            return Holds(state, actions, now);
        }

        if (_failed || !quiet || RestPolicy.PostureOf(state, RestPosture.Stand) != RestPosture.Lie || state.Self.Qualities.CombatMode is not (0 or CombatModes.NonCombat))
        {
            return false;
        }

        if (!_stanceSynced)
        {
            return Send(Pending.Stance, actions.Move.Command(CombatStances.NonCombat, true, ActionSource.Automation));
        }

        state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _health, out _);
        log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{prefix} lying down (0x{VitalsKeeper.LieCommand:X8}, the emote key pressed and released): check before: peace, the walker's stance synced, nothing in sight; under level {RestPolicy.LieDownUnderLevel} with no Mana Conversion (ACE: 3.0 lying against 1.0 standing for health and stamina)"));
        _press = actions.Move.Command(VitalsKeeper.LieCommand, true, ActionSource.Automation);
        return Send(Pending.Lie, actions.Move.Command(VitalsKeeper.LieCommand, false, ActionSource.Automation));
    }

    /// <summary>Before any other action of the rest: stands her up (the stop key). True while that is under way.</summary>
    /// <param name="actions">The Action API.</param>
    /// <param name="now">The session clock's time.</param>
    public bool StandFirst(IActionApi actions, double now)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (Settle(now))
        {
            return true;
        }

        if (!Down)
        {
            return false;
        }

        log.Info(category, $"{prefix} standing up (the stop key, Ready 0x41000003) before the next action");
        return Send(Pending.Stand, actions.Move.Command(MotionCommands.Ready, true, ActionSource.Automation));
    }

    private bool Send(Pending kind, ActionHandle handle)
    {
        (_pending, _handle) = (kind, handle);
        return true;
    }

    /// <summary>Reads the outcome of the action in flight; true while it has none.</summary>
    private bool Settle(double now)
    {
        if (_pending == Pending.None)
        {
            return false;
        }

        if (_handle?.Outcome is not { } outcome)
        {
            return true;
        }

        var kind = _pending;
        (_pending, _handle) = (Pending.None, null);
        switch (kind)
        {
            case Pending.Stance:
                _stanceSynced = outcome.Kind is ActionOutcomeKind.Local or ActionOutcomeKind.Confirmed or ActionOutcomeKind.Sent;
                if (!_stanceSynced)
                {
                    _failed = true;
                    log.Warn(category, $"{prefix} the walker's stance was not synced to peace ({outcome.Kind}: {outcome.Detail}); she rests on her feet");
                }

                break;
            case Pending.Lie:
                var press = _press?.Outcome;
                _press = null;
                if (outcome.Kind == ActionOutcomeKind.Local && press is { Kind: ActionOutcomeKind.Local })
                {
                    (Down, _echoed, _sentAt) = (true, false, now);
                    LieDowns++;
                }
                else
                {
                    _failed = true;
                    log.Warn(category, $"{prefix} the lie-down was not taken ({(press ?? outcome).Kind}: {(press ?? outcome).Detail}); she rests on her feet");
                }

                break;
            case Pending.Stand:
                Down = false;
                break;
        }

        return false;
    }

    /// <summary>The check after the key, every frame she lies: the echo, the posture still shown, no fall of health. False while it holds; else she stands (true while the stand is in flight).</summary>
    private bool Holds(GameState state, IActionApi actions, double now)
    {
        var shown = RestEcho.Shows(state, VitalsKeeper.LieCommand);
        string? why = null;
        if (!_echoed && shown)
        {
            _echoed = true;
            log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{prefix} check after: the server's motion shows the posture {RestEcho.Read(state)} {now - _sentAt:0.0} s after the key"));
        }
        else if (!_echoed && now - _sentAt >= RestEcho.WaitSeconds)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"failed=no-echo: the server's motion shows {RestEcho.Read(state)} after {now - _sentAt:0.0} s (TODO(m6-rest-lie-echo))");
        }
        else if (_echoed && !shown)
        {
            why = $"failed=posture-lost: the server's motion no longer shows the posture ({RestEcho.Read(state)})";
        }

        if (state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _))
        {
            if (health < _health)
            {
                why = string.Create(CultureInfo.InvariantCulture, $"the health fell from {_health} to {health} (M5 D88)");
            }

            _health = health;
        }

        if (why is null)
        {
            return false;
        }

        _failed = true;
        log.Warn(category, $"{prefix} check after: {why}; she stands and rests on her feet");
        return StandFirst(actions, now);
    }
}
