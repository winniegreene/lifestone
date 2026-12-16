using System.Globalization;

namespace Lifestone.Client.Session.Vitals;

/// <summary>What one asker does about a stamina need the mana order named.</summary>
public enum StaminaMove : byte
{
    /// <summary>Cast Revitalize Self at <see cref="StaminaChoice.Index"/>.</summary>
    Revitalize,

    /// <summary>Try Drain Stamina Other at the target first; the caller falls back to <see cref="Revitalize"/> when it cannot.</summary>
    DrainStamina,

    /// <summary>Rest in peace in <see cref="StaminaChoice.Posture"/> to <see cref="StaminaChoice.Target"/>, at most <see cref="StaminaChoice.CapSeconds"/>.</summary>
    Rest,

    /// <summary>Wait in the magic mode.</summary>
    WaitInMagic,

    /// <summary>Nothing for the stamina; the caller goes on.</summary>
    GoOn,
}

/// <summary>Who asks a rest question.</summary>
public enum RestAsker : byte
{
    /// <summary>The fight's mana order.</summary>
    Fight,

    /// <summary>The vitals keeper's pass.</summary>
    Keeper,

    /// <summary>The fight's rest between pulls.</summary>
    Pull,
}

/// <summary>How a rest in progress ends, or that it does not yet.</summary>
public enum RestEnd : byte
{
    /// <summary>It goes on.</summary>
    Goes,

    /// <summary>The stamina reached the target.</summary>
    Reached,

    /// <summary>The cap of seconds is up.</summary>
    Cap,

    /// <summary>A health fall ended it (something is hitting her).</summary>
    Hit,
}

/// <summary>
/// One question to <see cref="VitalsPolicy.StaminaStep(in StaminaAsk)"/>. <c>DrainWins</c> is the fight's own fact (its Drain Stamina Other is tried before Revitalize Self); the keeper passes false.
/// </summary>
/// <param name="Decision">The mana order's decision.</param>
/// <param name="Asker">Who asks.</param>
/// <param name="Stamina">Her stamina now.</param>
/// <param name="StaminaMax">Her maximum stamina.</param>
/// <param name="RevitalizePayable">How many Revitalize Self levels the mana pays for.</param>
/// <param name="DrainWins">True when the asker tries the drain before Revitalize Self.</param>
/// <param name="PolicyApplies">True when <see cref="RestPolicy.Applies"/> holds.</param>
/// <param name="MayLieDown">True when <see cref="RestPolicy.MayLieDown"/> holds.</param>
/// <param name="RestAside">True while the asker's own wait in the magic mode holds the rest off (an attacker is on her and nothing is castable).</param>
/// <param name="Options">The keeper's options, which hold its rest cap; null for the default.</param>
public readonly record struct StaminaAsk(
    ManaDecision Decision,
    RestAsker Asker,
    uint Stamina,
    uint StaminaMax,
    int RevitalizePayable,
    bool DrainWins,
    bool PolicyApplies,
    bool MayLieDown,
    bool RestAside,
    VitalsOptions? Options = null);

/// <summary>The step's answer.</summary>
/// <param name="Move">What to do.</param>
/// <param name="Index">The Revitalize Self level (<see cref="StaminaMove.Revitalize"/> and <see cref="StaminaMove.DrainStamina"/>).</param>
/// <param name="Posture">The posture of a rest.</param>
/// <param name="Target">The stamina a rest goes to.</param>
/// <param name="CapSeconds">The longest a rest lasts.</param>
/// <param name="Why">The reason, in words for the log.</param>
public readonly record struct StaminaChoice(StaminaMove Move, int Index, RestPosture Posture, uint Target, double CapSeconds, string Why);

public static partial class VitalsPolicy
{
    /// <summary>
    /// The one answer to a stamina need the mana order named, by the rules of docs/autopilot-rules.md (Her rest to recharge; docs/automation-engine.md section 8, PolicyRevitalize).
    /// A Revitalize step is cast, and under the vitals policy the fight does not re-pick the drain first. A rest step first casts Revitalize Self when the mana pays a level; then, under the policy,
    /// no rest from level 36 or with Mana Conversion trained, so she goes on, and under it she lies down, in the fight too. The rest's end by a hit, and its resumption at the lull, are the asker's:
    /// the pause after a hit is the threat board's quiet, not a fixed wait; only the asker's own wait under fire (<see cref="StaminaAsk.RestAside"/>) holds a rest off. The cap is <see cref="RestPolicy.CapSeconds"/>.
    /// </summary>
    /// <param name="a">The question.</param>
    public static StaminaChoice StaminaStep(in StaminaAsk a)
    {
        var cap = RestPolicy.CapSeconds(a.Asker, a.Options);
        var d = a.Decision;

        if (d.Step == ManaStep.Revitalize && a.Asker != RestAsker.Keeper)
        {
            return a.DrainWins && !a.PolicyApplies
                    ? new StaminaChoice(StaminaMove.DrainStamina, d.DanceIndex, RestPosture.Stand, d.StaminaTarget, 0, d.Reason)
                : new StaminaChoice(StaminaMove.Revitalize, d.DanceIndex, RestPosture.Stand, d.StaminaTarget, 0, a.DrainWins ? "the policy decides the fill: no drain re-pick; " + d.Reason : d.Reason);
        }

        if (d.Step == ManaStep.RestStamina)
        {
            if (a.RevitalizePayable > 0)
            {
                return new StaminaChoice(StaminaMove.Revitalize, a.RevitalizePayable - 1, RestPosture.Stand, d.StaminaTarget, 0, "the mana pays Revitalize Self, her stamina's own means, before any rest; " + d.Reason);
            }

            if (a.PolicyApplies && !a.MayLieDown)
            {
                return new StaminaChoice(StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0, string.Create(CultureInfo.InvariantCulture, $"from level {RestPolicy.LieDownUnderLevel}, or with Mana Conversion trained, she never rests to recharge"));
            }

            if (a.RestAside)
            {
                return new StaminaChoice(StaminaMove.WaitInMagic, -1, RestPosture.Stand, d.StaminaTarget, 0, d.Reason);
            }

            return new StaminaChoice(StaminaMove.Rest, -1, RestPolicy.PostureFrom(a.PolicyApplies, a.MayLieDown), d.StaminaTarget, cap, d.Reason);
        }

        return d.Step == ManaStep.Wait && a.Asker != RestAsker.Keeper
            ? new StaminaChoice(StaminaMove.WaitInMagic, -1, RestPosture.Stand, 0, 0, d.Reason)
            : new StaminaChoice(StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0, d.Reason);
    }
}
