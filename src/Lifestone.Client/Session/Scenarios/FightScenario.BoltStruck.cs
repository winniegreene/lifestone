using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-bolt-struck</c>): a bolt that has struck before its confirmation is read. At point-blank ACE's projectile collides as it enters the world
/// (<c>SpellProjectile.ProjectileImpact</c>, the <c>entering_world</c> path, SpellProjectile.cs 222-227 @95ef426d): its damage, resist or kill line goes to her session first, then the CreateObject at its launch speed, then the impact's
/// VectorUpdate with no velocity (237-238). So when the fight reads the confirmed bolt it reads 0.0 m/s, and its answer may already be in.
/// </summary>
/// <remarks>
/// <para><b>The finding.</b> Run 10 (2026-11-21, <c>cache/m6/sprint/run10/step3-levelup.log</c>) confirmed 21 bolts "at 0.0 m/s" with the target 1.9 to 3.5 m off; each create line carries 15 m/s
/// (07:44:43.837 <c>velocity="&lt;5.4648867, 13.601273, 3.1844013&gt;"</c>). The wait was the 10 s cap. At 08:36:23.172 "Armored Tusker resists your spell" came 17 ms before the create (08:36:23.189); the resist mark was taken at the
/// confirmation, after it, so the wait ran 8.70 s, the idle watch's 8 s warning at 08:36:31.224 between, until the emergency ended it. Runs 6, 9 and 11 hold the same shape at every <c>m6-fight-idle</c> line in the hit wait
/// (run 6 00:26:51, 04:08:27, 17:00:11, 17:37:48; run 9 22:19:01, 02:50:51; run 11 16:24:33: a resist 0 to 17 ms before the create) and once with no line at all (run 9 00:41:07.607: the bolt struck the world as it entered it and
/// was deleted 5 s later, ACE's self-destruct chain, 240-243).</para>
/// <para><b>The rules.</b> A bolt that reads under <see cref="MinProjectileSpeed"/> at the confirmation, whose create carried a speed, has struck: its wait is <see cref="HitWaitMarginSeconds"/> for its line, not the cap, and a
/// resist of its target since the cast was sent, which no cast in flight claimed, is its answer. A bolt whose create carried no speed either takes its spell's projectile speed (the war rows' weenie MaximumVelocity, the
/// in-flight ledger's own) as a named fallback, <c>TODO(m6-bolt-speed-unread)</c>, logged loudly; with no speed at all the cap stands, as before.</para>
/// </remarks>
public sealed partial class FightScenario
{
    private const int CreatedSpeedCap = 8;

    private readonly (uint Guid, float Speed)[] _createdSpeeds = new (uint, float)[CreatedSpeedCap];
    private int _createdSpeedNext;
    private bool _boltStruck;
    private uint _earlyResistTarget;
    private double _earlyResistAt = double.NaN;

    /// <summary>The confirmed bolts read as struck at their confirmation (m6-bolt-struck), for the tests and the verdict's reader.</summary>
    internal int BoltsStruckAtConfirm { get; private set; }

    /// <summary>The resists taken as a struck bolt's own answer though they came before its confirmation (m6-bolt-struck).</summary>
    internal int EarlyResistsTaken { get; private set; }

    /// <summary>A Missile object was created: its speed at the create, kept a moment for the hit wait (the impact's VectorUpdate may zero it before the confirmation is read).</summary>
    private void NoteCreatedSpeed(uint guid, float speed)
    {
        _createdSpeeds[_createdSpeedNext] = (guid, speed);
        _createdSpeedNext = (_createdSpeedNext + 1) % CreatedSpeedCap;
    }

    /// <summary>The speed projectile <paramref name="guid"/> carried in its CreateObject, or NaN when its create was not seen.</summary>
    private float CreatedSpeedOf(uint guid)
    {
        foreach (var (g, speed) in _createdSpeeds)
        {
            if (g == guid && g != 0)
            {
                return speed;
            }
        }

        return float.NaN;
    }

    /// <summary>A resist of the target no cast in flight claimed: kept for a bolt that struck before its confirmation (<see cref="TakeEarlyResist"/>).</summary>
    private void NoteEarlyResist(uint target, double at) => (_earlyResistTarget, _earlyResistAt) = (target, at);

    /// <summary>
    /// The hit wait of a confirmed bolt that reads under <see cref="MinProjectileSpeed"/> (<paramref name="speed"/>), or null when the cap's old path stands (no speed known at all). Logs its own line. Allocates the one line.
    /// </summary>
    private double? StruckWait(uint guid, uint spellId, float speed, double distance)
    {
        var launched = CreatedSpeedOf(guid);
        if (launched >= MinProjectileSpeed)
        {
            _boltStruck = true;
            BoltsStruckAtConfirm++;
            _log.Info(
                LogCategory,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"cast confirmed: projectile 0x{guid:X8} was launched at {launched:0.0} m/s and reads {speed:0.0} m/s at the confirmation, the target 0x{_target:X8} {distance:0.0} m from it: it has struck already (ACE's impact sends no velocity, SpellProjectile.cs 237-238, and at point-blank it strikes as it enters the world, 222-227, its line before its create): hit wait {HitWaitMarginSeconds:0.#} s, the margin for its line (m6-bolt-struck)"));
            return HitWaitMarginSeconds;
        }

        var table = InFlightOptionOf(spellId)?.Row.SpeedMetresPerSecond ?? double.NaN;
        if (table >= MinProjectileSpeed && !double.IsNaN(distance))
        {
            var wait = HitWaitFor(distance, (float)table);
            _log.Warn(
                LogCategory,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"cast confirmed: projectile 0x{guid:X8} reads {speed:0.0} m/s and its create carried {(float.IsNaN(launched) ? "nothing seen" : launched.ToString("0.0", CultureInfo.InvariantCulture) + " m/s")}: TODO(m6-bolt-speed-unread): the spell's projectile speed {table:0.#} m/s (its weenie's MaximumVelocity) stands in; the target {distance:0.0} m off: hit wait {wait:0.##} s"));
            return wait;
        }

        return null;
    }

    /// <summary>
    /// At the confirmation of a bolt that has struck (<see cref="StruckWait"/>): true when a resist of its target came since it was sent (<paramref name="sentAt"/>) and no cast in flight claimed it, so it is this bolt's answer. The ledger's
    /// cast at the target takes it as answered. Logged; allocates the one line.
    /// </summary>
    private bool TakeEarlyResist(double sentAt, double clock)
    {
        if (!_boltStruck || double.IsNaN(_earlyResistAt) || _earlyResistAt < sentAt || _earlyResistTarget != _target)
        {
            return false;
        }

        var before = clock - _earlyResistAt;
        _earlyResistAt = double.NaN;
        EarlyResistsTaken++;
        foreach (var cast in _flight.Casts)
        {
            if (cast.Active && cast.Target == _target && cast.Seen(_target) < ProjectilesAt(cast))
            {
                cast.NoteHit(_target); // the resisted projectile is in flight no more
                break;
            }
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"hit wait: the resist line came {before:0.00} s before the confirmation and the bolt has struck already: it is this bolt's answer (m6-bolt-struck)"));
        return true;
    }
}
