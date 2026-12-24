using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// The stamina of a role that casts nothing in the field, in a fight: a stamina kit or a stamina drink of the pack (<see cref="FieldHeal"/>) before it is gone, and where it does not last until the creature falls
/// (<see cref="StaminaNeed"/>). docs/hazzard.md, "How he stays alive".
/// </summary>
/// <param name="log">The fight's log.</param>
/// <param name="category">Its category.</param>
internal sealed class FieldStamina(ILogSink log, string category)
{
    /// <summary>The least a swing takes (<see cref="SwingMath.Stamina"/>).</summary>
    private const int LeastSwingCost = 1;

    private readonly FieldHeal _pack = new(log, category, Remedies.Stamina);
    private AttacksOnHim _attacks = new();
    private long _heardBefore = -1;

    /// <summary>Forgets the attacks of the last fight.</summary>
    public void BeginFight() => (_attacks, _heardBefore) = (new AttacksOnHim(), -1);

    /// <summary>One frame of the fight with <paramref name="target"/>. True while a kit or a drink is in his hands.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="target">The creature he fights.</param>
    /// <param name="swing">What <see cref="SwingChoice"/> says of it, or null before it was asked: then only the last of his stamina calls for a drink.</param>
    /// <param name="heard">The attacks on him the session heard so far, hits and evades alike.</param>
    public bool Step(IGameSessionView session, double clock, uint target, SwingAnswer? swing, long heard)
    {
        ArgumentNullException.ThrowIfNull(session);
        _heardBefore = _heardBefore < 0 ? heard : _heardBefore;
        var attacks = _attacks.PerSecond(clock, (int)Math.Min(heard - _heardBefore, int.MaxValue));
        if (_pack.Pending)
        {
            return _pack.Step(session, clock, default, "stamina");
        }

        _pack.Learn(session, clock);
        if ((swing is null && attacks <= 0) || !session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax))
        {
            return false;
        }

        var gift = _pack.Gift(session, stamina, staminaMax, out var seconds);
        var left = session.State.Objects.TryGet(target, out var it) && it.Health is { } share ? Math.Clamp(share, 0, 1) : 1;
        var input = new StaminaNeedInput(stamina, staminaMax, swing?.Choice?.Stamina ?? LeastSwingCost, swing?.Choice?.Clock.Seconds ?? 0, swing?.Kill is { } kill ? kill.Swings * left : double.NaN, attacks, gift, seconds);
        return StaminaNeed.Decide(in input) != StaminaCall.Enough && _pack.Step(session, clock, default, "stamina");
    }
}
