using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Motion;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// Her rest to recharge and her stamina's need: the one owner the keeper's pass and the survival layer's hold read (docs/session.md section 108; the rule is the owner's, docs/autopilot-rules.md, "Her rest
/// to recharge"). It holds under the vitals policy (the ladder's <c>vitals_policy.on</c> and her <see cref="CharacterPolicy.ManaBySum"/>); every other character keeps the keeper's options
/// (<c>--vitals-stamina-below</c>, <c>--vitals-stamina-until</c>, <c>--vitals-rest-posture</c>).
/// </summary>
/// <remarks>
/// <para><b>The rest.</b> Under level <see cref="LieDownUnderLevel"/> with Mana Conversion untrained she may rest, lying down; from that level, or with Mana Conversion trained, she rests for no bar her own means
/// cannot fill and goes on. Either way a rest goes only to the bar's need.</para>
/// <para><b>The stamina need.</b> A leg spends stamina only on a jump. ACE takes none for running or walking (no stamina change in <c>Player_Move.cs</c> or the motion interpreter @95ef426d), none for a cast but
/// Stamina to Mana's own source (<c>WorldObject_Magic.cs</c> 778, the press, which the mana order prices), and a jump's cost in <c>Player.HandleActionJump</c> (<c>Player.cs</c> 866-898):
/// <c>MovementSystem.JumpStaminaCost</c>, ceil((load + 0.5) x power x 8 + 2) for a non-player-killer. The client refuses a jump the stamina does not cover (<c>CACQualities::JumpStaminaCost</c>,
/// <see cref="QualitiesWeenie.TryGetJumpStaminaCost"/>). The need is one full-power jump at her load; the leg's own jumps are not read (<c>TODO(stamina-leg-jumps)</c>).</para>
/// </remarks>
public static class RestPolicy
{
    /// <summary>Under this level, with Mana Conversion untrained, she may lie down to recharge (the owner's ruling of 2026-11-24).</summary>
    public const int LieDownUnderLevel = 36;

    /// <summary>True when the policy is hers: the vitals policy is on and the character plays by it.</summary>
    /// <param name="state">The read model.</param>
    public static bool Applies(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return LadderLoader.WarMage.VitalsPolicy.On && CharacterPolicy.For(state.Self.Name).ManaBySum;
    }

    /// <summary>True when she may rest lying down: her level, read live, is under <see cref="LieDownUnderLevel"/> and Mana Conversion is not trained. False while either is unread.</summary>
    /// <param name="state">The read model.</param>
    public static bool MayLieDown(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var q = state.Self.Qualities;
        if (!q.IsKnown || !q.TryGetInt(PlayerQualities.LevelProperty, out var level))
        {
            return false;
        }

        var trained = q.TryGetSkill(MageTemplate.ManaConversion, out var skill) && skill.AdvancementClass >= SkillRules.TrainedClass;
        return level < LieDownUnderLevel && !trained;
    }

    /// <summary>The posture of a keeper's rest: under the policy lying down where <see cref="MayLieDown"/> holds, else standing; any other character keeps <paramref name="named"/>.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="named">The posture the keeper's options name.</param>
    public static RestPosture PostureOf(GameState state, RestPosture named) => !Applies(state) ? named : MayLieDown(state) ? RestPosture.Lie : RestPosture.Stand;

    /// <summary>The stamina one full-power jump costs her at her load now (<see cref="MovementSystem.JumpStaminaCost"/>; the load as the inventory page reads it, <see cref="LootContext.Of"/>).</summary>
    /// <param name="state">The read model.</param>
    public static uint StaminaNeed(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var load = LootContext.Of(state);
        return (uint)MovementSystem.JumpStaminaCost(1f, (float)EncumbranceSystem.Load(load.Capacity, load.Burden), playerKiller: false);
    }

    /// <summary>
    /// The survival layer's stamina line in percent of <paramref name="staminaMax"/>, or null when the policy is not hers (the ladder's lines stand). The need when something can fill it (she may lie down, her book
    /// holds Revitalize Self, or she holds a Stamina Potion); else 0: no hold, she goes on.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="staminaMax">Her maximum stamina.</param>
    /// <param name="scratch">A list the pack search may use.</param>
    public static double? HoldPercent(GameState state, uint staminaMax, List<uint> scratch)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!Applies(state) || staminaMax == 0)
        {
            return null;
        }

        var canFill = MayLieDown(state) || VitalsMeans.KnowsAny(state.Self.Spellbook, VitalsLine.RevitalizeSelf) || VitalsMeans.FindStaminaPotions(state, scratch, out _, out _);
        return canFill ? 100.0 * Math.Min(StaminaNeed(state), staminaMax) / staminaMax : 0;
    }

    /// <summary>The need's words for the log.</summary>
    /// <param name="need">The need in points.</param>
    /// <param name="lie">True when she may lie down.</param>
    public static string Words(uint need, bool lie) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"the next leg's need {need}, one full jump at her load (a run or a walk takes none; TODO(stamina-leg-jumps): the leg's own jumps are not read); {(lie ? $"under level {LieDownUnderLevel} with no Mana Conversion she may lie down to it" : $"level {LieDownUnderLevel} or over, or Mana Conversion trained: no rest for it")}");
}
