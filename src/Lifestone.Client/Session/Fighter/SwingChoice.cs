using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using static System.FormattableString;

namespace Lifestone.Client.Session.Fighter;

/// <summary>One swing he can make at a creature, worked out.</summary>
/// <param name="Height">Where he aims.</param>
/// <param name="Power">How full the power bar is, 0 to 1. Without stamina ACE reads any bar as 0, and so does this.</param>
/// <param name="Motion">Its animation.</param>
/// <param name="Blow">What a strike of it does.</param>
/// <param name="Clock">Its seconds.</param>
/// <param name="Stamina">What it costs.</param>
public sealed record SwingOption(AttackHeight Height, float Power, SwingMotion Motion, SwingBlow Blow, SwingClock Clock, int Stamina)
{
    /// <summary>The mean health it takes, evades counted.</summary>
    public double Damage => Blow.Expected * Clock.Strikes.Count;

    /// <summary>The mean health it takes a second.</summary>
    public double DamagePerSecond => Damage / Clock.Seconds;
}

/// <summary>Which swing he takes at a creature.</summary>
/// <param name="Choice">The swing, or null when his side of it is not known.</param>
/// <param name="RunnerUp">Of the other swings, the one that takes the most a second.</param>
/// <param name="Kill">His mean kill with the choice and the stamina he has; null when what a strike meets is not known whole, or when the creature regains its health faster.</param>
/// <param name="Why">Why this swing, in one plain sentence.</param>
/// <param name="Unknown">What the figures do not know or leave out, each a named TODO; empty when they are whole.</param>
public sealed record SwingAnswer(SwingOption? Choice, SwingOption? RunnerUp, SwingKill? Kill, string Why, IReadOnlyList<string> Unknown)
{
    /// <summary>True when the swings' figures are the most they may do and not what they do: the creature may hold gear that stops blows, or nothing is known of its hide.</summary>
    public bool IsCeiling { get; init; }

    /// <summary>The mean health the choice takes a second, evades counted; null when that is a ceiling and no figure to rate a creature by.</summary>
    public double? DamagePerSecond => IsCeiling ? null : Choice?.DamagePerSecond;

    /// <summary>The mean stamina a kill costs.</summary>
    public double? KillStamina => Kill?.Stamina;

    /// <summary>What the choice takes of his stamina a second (<see cref="SwingMath.Drain"/>); null when his stamina is not known.</summary>
    public double? Drain { get; init; }

    /// <summary>Whether to appraise the weapon in his hand.</summary>
    public WeaponReading Reading { get; init; }
}

/// <summary>
/// Which swing he takes at a creature: the height and the power that take the most of its health a second, or a cheaper one that takes nearly as much. The rule and a worked example are in docs/hazzard.md, "How he fights".
/// An instance logs each choice and each thing not known once, and belongs to one thread.
/// </summary>
/// <param name="dats">The user's dats, for the animations.</param>
/// <param name="log">Where it says what it chose and what is not known.</param>
/// <param name="margin">See <see cref="Margin"/>.</param>
public sealed class SwingChoice(DatSet? dats, ILogSink log, double margin = SwingChoice.Margin)
{
    /// <summary>A swing that costs less stamina is taken when the best takes less than this many times what it takes a second.</summary>
    public const double Margin = 1.12;

    private const string LogCategory = "swing";

    private const uint Punch = 0x1; // ACE's AttackType.Punch

    /// <summary>
    /// The powers worth swinging at: the top of each of ACE's three stamina ranges, just under 0.33 and 0.66 and the whole bar (<c>Player_Melee.GetPowerRange</c>). The first is also just under the bar at which a sword that does
    /// both slashes instead of thrusting. Inside a range more power is always more a second: the damage grows as power + 0.5 and the time as the animation + power, and no animation of his is under 0.5 s.
    /// </summary>
    private static readonly float[] Powers = [0.32f, 0.65f, 1f];

    /// <summary>In the order a tie is settled, which is the simulator's.</summary>
    private static readonly AttackHeight[] Heights = [AttackHeight.High, AttackHeight.Medium, AttackHeight.Low];

    private readonly SwingMotions? _motions = SwingMotions.For(dats);
    private readonly HashSet<string> _said = [];

    /// <summary>His swing now at a creature of class <paramref name="wcid"/>. One the bestiary does not hold is swung at as bare skin (<see cref="SwingTarget.Bare"/>), and the answer says so.</summary>
    public SwingAnswer At(GameState state, SkillTableData? skills, uint wcid)
    {
        var read = SwingSheetLive.Of(state, skills);
        var him = read.Sheet;
        var unknown = new List<string>(read.Unknown);
        if (_motions is null)
        {
            unknown.Add("TODO(swing-no-dats): the dats are not loaded: no swing's length is known");
        }

        var answer = him is null || _motions is null
            ? new SwingAnswer(null, null, null, "No swing can be chosen yet: the weapon in hand, the skill with it or the animations are not known.", [])
            : Of(him, SwingTarget.Of(wcid, skills, unknown), _motions, margin, read.Stamina);
        answer = answer with { Unknown = [.. unknown, .. answer.Unknown], Reading = read.Reading };
        foreach (var todo in answer.Unknown.Where(_said.Add))
        {
            log.Warn(LogCategory, todo);
        }

        if (answer is { Choice: { } c } && _said.Add(string.Create(CultureInfo.InvariantCulture, $"{wcid} {him!.Weapon.Name} {c.Height} {c.Power}")))
        {
            log.Info(LogCategory, $"class {wcid}: {Line(answer)}: {answer.Why}");
        }

        return answer;
    }

    /// <summary>His swing at <paramref name="it"/>, by the figures alone; without <paramref name="his"/> stamina, as if he had it to spare.</summary>
    public static SwingAnswer Of(SwingSheet him, SwingTarget it, SwingMotions motions, double margin = Margin, SwingStamina? his = null)
    {
        ArgumentNullException.ThrowIfNull(him);
        ArgumentNullException.ThrowIfNull(it);
        var options = Options(him, it, motions, spent: his is { Now: 0 });
        if (options.Count == 0)
        {
            return new(null, null, null, "There is no way to swing what is in hand.", [$"TODO(swing-no-animation): the dats hold no swing of attack type 0x{him.Weapon.AttackType:X} in {CombatStances.Name(him.Stance)}"]);
        }

        var best = options.MaxBy(o => o.DamagePerSecond)!;
        var cheaper = options.Where(o => o.Stamina < best.Stamina && best.DamagePerSecond < margin * o.DamagePerSecond).OrderBy(o => o.Stamina).ThenByDescending(o => o.DamagePerSecond).FirstOrDefault();
        var choice = cheaper ?? best;
        var next = options.Where(o => !ReferenceEquals(o, choice)).MaxBy(o => o.DamagePerSecond);
        var kill = it.IsWhole ? SwingMath.Kill(him, it, choice, his is null ? null : Option(him, it, motions, choice.Height, 0), his) : null;
        return new(choice, next, kill, WhyOf(it, choice, next, best) + (choice.Power <= 0 ? " He has no stamina for a harder one." : kill?.Tires >= 0.5 ? " He runs out of stamina before it falls." : string.Empty), [])
        {
            IsCeiling = !it.IsWhole,
            Drain = his is null ? null : SwingMath.Drain(choice.Stamina, choice.Clock, his),
        };
    }

    /// <summary>Every swing the choice is made between, worked out; <paramref name="spent"/>: he is out of stamina.</summary>
    public static IReadOnlyList<SwingOption> Options(SwingSheet him, SwingTarget it, SwingMotions motions, bool spent = false)
    {
        ArgumentNullException.ThrowIfNull(him);
        ArgumentNullException.ThrowIfNull(motions);
        return [.. from height in Heights from power in spent ? [0f] : Powers let option = Option(him, it, motions, height, power) where option is not null select option];
    }

    private static SwingOption? Option(SwingSheet him, SwingTarget it, SwingMotions motions, AttackHeight height, float power) => motions.Of(him.Stance, height, him.Weapon.AttackType, power) is { } motion
        ? new SwingOption(height, power, motion, SwingMath.Blow(him, it, motion.AttackType, height, power), SwingMath.Clock(motion, him.AnimationSpeed, power), SwingMath.Stamina(power, him.Burden, him.StaminaShare))
        : null;

    /// <summary>The choice and the runner-up in figures, for the log.</summary>
    public static string Line(SwingAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        static string Of(SwingOption? o) => o is null ? "none" : string.Create(CultureInfo.InvariantCulture,
            $"{o.Height} {o.Power:0.00} {o.Blow.Element} lands {o.Blow.Lands:0.0%} for {o.Blow.Mean:0.0} (to {o.Blow.Top}, critical {o.Blow.CriticalTop}), {o.Clock.Seconds:0.000} s, {o.DamagePerSecond:0.00} a second, {o.Stamina} stamina");
        var kill = answer.Kill is { } k ? string.Create(CultureInfo.InvariantCulture, $"a kill {k.Swings:0.0} swings, {k.Seconds:0.0} s, {k.Stamina:0.0} stamina{(k.Tires > 0 ? Invariant($", out of it in {k.Tires:0.0%}") : string.Empty)}") : "a kill not known";
        var drain = answer.Drain is { } d ? string.Create(CultureInfo.InvariantCulture, $"; {d:+0.00;-0.00;0.00} stamina a second") : string.Empty;
        return $"{(answer.IsCeiling ? "at most " : string.Empty)}{Of(answer.Choice)}{drain}; {kill}; next {Of(answer.RunnerUp)}";
    }

    private static string WhyOf(SwingTarget it, SwingOption choice, SwingOption? next, SwingOption best)
    {
        var (taken, does) = (Phrase(choice), choice.DamagePerSecond);
        var why = it.IsBare ? Invariant($"Nothing is known of the {it.Name}'s hide: a {taken} does the most to bare skin.")
            : best.DamagePerSecond <= 0 ? Invariant($"No swing hurts the {it.Name}.")
            : !ReferenceEquals(choice, best) ? Invariant($"A {taken} spares stamina on the {it.Name}: a {Phrase(best)} takes only {(best.DamagePerSecond / does) - 1:0%} more a second, for {best.Stamina} stamina instead of {choice.Stamina}.")
            : next is null ? Invariant($"A {taken} is the one swing there is: {does:0.0} health a second from the {it.Name}.")
            : next.DamagePerSecond > does * 0.999 ? Invariant($"A {taken} takes {does:0.0} health a second from the {it.Name}, and nothing takes more: a {Phrase(next)} does as much.")
            : Invariant($"A {taken} takes the most from the {it.Name}: {does:0.0} health a second, against {next.DamagePerSecond:0.0} for a {Phrase(next)}.");
        return it.IsBare || it.IsWhole ? why : why[..^1] + ", as long as it wears and carries nothing that stops a blow.";
    }

    private static string Phrase(SwingOption o)
    {
        var power = o.Power <= 0 ? "weak" : o.Power <= Powers[0] ? "light" : o.Power <= Powers[1] ? "medium" : "full";
        var height = o.Height switch { AttackHeight.High => "high", AttackHeight.Low => "low", _ => "at the middle" };
        var swing = SwingMath.IsThrust(o.Motion.AttackType) ? "thrust" : (o.Motion.AttackType & Punch) != 0 ? "punch" : "slash";
        return $"{power} {swing} aimed {height}";
    }
}
