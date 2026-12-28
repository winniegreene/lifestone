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
/// (<c>--vitals-stamina-below</c>, <c>--vitals-stamina-until</c>) and rests standing.
/// </summary>
/// <remarks>
/// <para><b>The rest.</b> Under level <see cref="LieDownUnderLevel"/> with Mana Conversion untrained she may rest, lying down; from that level, or with Mana Conversion trained, she rests for no bar her own means
/// cannot fill and goes on. Either way a rest goes only to the bar's need.</para>
/// <para><b>The stamina need.</b> A leg spends stamina only on a jump. ACE takes none for running or walking (no stamina change in <c>Player_Move.cs</c> or the motion interpreter @95ef426d), none for a cast but
/// Stamina to Mana's own source (<c>WorldObject_Magic.cs</c> 778, the press, which the mana order prices), and a jump's cost in <c>Player.HandleActionJump</c> (<c>Player.cs</c> 866-898):
/// <c>MovementSystem.JumpStaminaCost</c>, ceil((load + 0.5) x power x 8 + 2) for a non-player-killer. The client refuses a jump the stamina does not cover (<c>CACQualities::JumpStaminaCost</c>,
/// <see cref="QualitiesWeenie.TryGetJumpStaminaCost"/>). The need is one full-power jump at her load, or the leg's own jumps when the station names them: each jump takes its own cost (<c>UpdateVitalDelta(Stamina, -staminaCost)</c> per <c>HandleActionJump</c>), so a leg of n full jumps needs n times one.</para>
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
        return LadderLoader.WarMage.VitalsPolicy.On && state.Policy.ManaBySum;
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

    /// <summary>The posture of a rest: <see cref="NoCaster"/>'s for a role that casts nothing in the field, else lying down under the policy where <see cref="MayLieDown"/> holds, else standing (every other character rests standing).</summary>
    /// <param name="state">The read model.</param>
    public static RestPosture PostureOf(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.CastsInTheField ? PostureFrom(Applies(state), MayLieDown(state)) : NoCaster;
    }

    /// <summary>The posture of a role that casts nothing in the field: rest is all that gives it its health and its stamina back for free.</summary>
    public const RestPosture NoCaster = RestPosture.Lie;

    /// <summary>The same from the facts: <paramref name="applies"/> is <see cref="Applies"/>, <paramref name="mayLieDown"/> is <see cref="MayLieDown"/>.</summary>
    /// <param name="applies">True when the policy is hers.</param>
    /// <param name="mayLieDown">True when she may lie down.</param>
    public static RestPosture PostureFrom(bool applies, bool mayLieDown) => applies && mayLieDown ? RestPosture.Lie : RestPosture.Stand;

    /// <summary>
    /// The most seconds a fight's rest in peace for stamina lasts. Lifestone's own bound: a measured 1.30 stamina a second at rest, so the mage's 275 come back from 0 in about 210 s; past the cap the rest ends, named,
    /// and the order decides again.
    /// </summary>
    public const double RestCapSeconds = 300;

    /// <summary>The longest one rest lasts for <paramref name="asker"/>, in seconds: the fight's <see cref="RestCapSeconds"/>; the keeper's option, or its default; the pull rest's <see cref="VitalsOptions.DefaultRestCapSeconds"/> (it stays under the autopilot's fight watchdog: a ground's longest respawn plus 600 s without a kill).</summary>
    /// <param name="asker">Who asks.</param>
    /// <param name="options">The keeper's options, or null for the default.</param>
    public static double CapSeconds(RestAsker asker, VitalsOptions? options) =>
        asker == RestAsker.Fight ? RestCapSeconds : options?.RestCapSeconds ?? VitalsOptions.DefaultRestCapSeconds;

    /// <summary>
    /// Whether a rest in progress ends. The fight's rest ends at a health fall (<see cref="RestEnd.Hit"/>, first), at the target, or at the cap (<c>seconds &gt;= cap</c>); the keeper's stands and goes on after a hit
    /// (<paramref name="postureDown"/> or not), and its cap is passed (<c>seconds &gt; cap</c>); the pull rest ends at the target or the cap (<c>seconds &gt;= cap</c>) and is cut by its own rule.
    /// </summary>
    /// <param name="asker">Who asks.</param>
    /// <param name="seconds">The seconds the rest has lasted.</param>
    /// <param name="stamina">Her stamina now.</param>
    /// <param name="target">The stamina the rest goes to.</param>
    /// <param name="healthAtStart">Her health when the rest began.</param>
    /// <param name="healthNow">Her health now, or null when unread.</param>
    /// <param name="postureDown">True while she lies or sits.</param>
    /// <param name="cap">The cap, as <see cref="CapSeconds"/> gave it.</param>
    public static RestEnd Ends(RestAsker asker, double seconds, uint stamina, uint target, uint healthAtStart, uint? healthNow, bool postureDown, double cap)
    {
        _ = postureDown;
        if (asker == RestAsker.Fight && healthNow is { } now && now < healthAtStart)
        {
            return RestEnd.Hit;
        }

        if (stamina >= target)
        {
            return RestEnd.Reached;
        }

        var over = asker == RestAsker.Keeper ? seconds > cap : seconds >= cap;
        return over ? RestEnd.Cap : RestEnd.Goes;
    }

    /// <summary>The stamina one full-power jump costs her at her load now (<see cref="MovementSystem.JumpStaminaCost"/>; the load as the inventory page reads it, <see cref="LootContext.Of"/>).</summary>
    /// <param name="state">The read model.</param>
    public static uint StaminaNeed(GameState state) => StaminaNeed(state, 1);

    /// <summary>The stamina a leg of <paramref name="jumps"/> full-power jumps costs her at her load now: <see cref="MovementSystem.JumpStaminaCost"/> once per jump, as <c>Player.HandleActionJump</c> (Player.cs 866-898) takes it; at least one jump.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="jumps">The jumps the leg holds.</param>
    public static uint StaminaNeed(GameState state, int jumps)
    {
        ArgumentNullException.ThrowIfNull(state);
        var load = LootContext.Of(state);
        var one = (uint)MovementSystem.JumpStaminaCost(1f, (float)EncumbranceSystem.Load(load.Capacity, load.Burden), playerKiller: false);
        return one * (uint)Math.Max(1, jumps);
    }

    /// <summary>
    /// The survival layer's stamina line in percent of <paramref name="staminaMax"/>, or null when the policy is not hers (the ladder's lines stand). The need when something can fill it (she may lie down, her book
    /// holds Revitalize Self, or she holds a Stamina Potion); else 0: no hold, she goes on.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="staminaMax">Her maximum stamina.</param>
    /// <param name="scratch">A list the pack search may use.</param>
    /// <param name="legJumps">The jumps of the next leg (<see cref="StaminaNeed(GameState, int)"/>).</param>
    public static double? HoldPercent(GameState state, uint staminaMax, List<uint> scratch, int legJumps = 1)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!Applies(state) || staminaMax == 0)
        {
            return null;
        }

        var canFill = MayLieDown(state) || VitalsMeans.KnowsAny(state.Self.Spellbook, VitalsLine.RevitalizeSelf) || VitalsMeans.FindStaminaPotions(state, scratch, out _, out _);
        return canFill ? 100.0 * Math.Min(StaminaNeed(state, legJumps), staminaMax) / staminaMax : 0;
    }

    /// <summary>The need's words for the log.</summary>
    /// <param name="need">The need in points.</param>
    /// <param name="lie">True when she may lie down.</param>
    /// <param name="jumps">The jumps the need covers.</param>
    public static string Words(uint need, bool lie, int jumps = 1) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"the next leg's need {need}, {(jumps <= 1 ? "one full jump" : $"{jumps} full jumps")} at her load (a run or a walk takes none); {(lie ? $"under level {LieDownUnderLevel} with no Mana Conversion she may lie down to it" : $"level {LieDownUnderLevel} or over, or Mana Conversion trained: no rest for it")}");
}
