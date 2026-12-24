using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What the panel says while a role that casts nothing in the field looks after its health and its stamina (docs/hazzard.md, "How he stays alive").</summary>
public static partial class AutopilotPlain
{
    /// <summary>What he does for his health and his stamina between two moves: a kit or a drink in his hands, or his rest before a fight. Null when it is neither.</summary>
    /// <param name="state">The live state.</param>
    /// <param name="resting">True while a fight waits in its rest before a pull.</param>
    public static PlainNow? StaysAlive(GameState state, bool resting)
    {
        ArgumentNullException.ThrowIfNull(state);
        var role = state.Policy.Role;
        if (RemedyUse.Now(state) is { } use)
        {
            return UsesRemedy(in use, role);
        }

        var q = state.Self.Qualities;
        return resting && state.Policy.PullRest is { } rest
            && q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax) && staminaMax > 0
            && q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax) && healthMax > 0
            ? RestsBeforeAFight((int)(stamina * 100 / staminaMax), (int)(health * 100 / healthMax), rest.UntilPercent, role)
            : null;
    }

    /// <summary>A kit or a drink is in his hands.</summary>
    /// <param name="use">What he uses.</param>
    /// <param name="role">Whose words they are.</param>
    public static PlainNow UsesRemedy(in RemedyUse use, CharacterRole role) => new(
        $"Using {Article(use.Name)}.",
        string.Create(CultureInfo.InvariantCulture, $"{Upper(His(role))} {(use.Vital == Remedies.Stamina ? "stamina" : "health")} was down to {use.Level:N0} of {use.Max:N0}."),
        null);

    /// <summary>He rests before the next fight.</summary>
    /// <param name="staminaPercent">His stamina now, in percent.</param>
    /// <param name="healthPercent">His health now, in percent.</param>
    /// <param name="untilPercent">Where he goes on.</param>
    /// <param name="role">Whose words they are.</param>
    public static PlainNow RestsBeforeAFight(int staminaPercent, int healthPercent, int untilPercent, CharacterRole role) => new(
        "Resting before the next fight.",
        string.Create(CultureInfo.InvariantCulture, $"{Upper(His(role))} stamina is at {staminaPercent}% and {His(role)} health at {healthPercent}%: {He(role)} goes on once both are at {untilPercent}%."),
        null);

    /// <summary>He would go home, and his health does not last the way: the lifestone command holds him still while the creatures hit him.</summary>
    /// <param name="seconds">The seconds the command takes.</param>
    /// <param name="role">Whose words they are.</param>
    public static string FightsOnForNow(double seconds, CharacterRole role) => string.Create(
        CultureInfo.InvariantCulture,
        $"Too dangerous to stay, but the lifestone command would hold {(He(role) == "he" ? "him" : "her")} still for {seconds:0} seconds, longer than {His(role)} health lasts: fighting on.");

    private static string He(CharacterRole? role) => (role ?? CharacterRole.WarMage).Pronoun;

    private static string His(CharacterRole? role) => He(role) == "he" ? "his" : "her";

    private static string Upper(string word) => char.ToUpperInvariant(word[0]) + word[1..];
}
