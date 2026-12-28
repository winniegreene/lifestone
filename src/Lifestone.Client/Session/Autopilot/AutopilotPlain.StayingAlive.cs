using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What the panel says while a role that casts nothing in the field looks after its health and its stamina (docs/hazzard.md, "How he stays alive").</summary>
public static partial class AutopilotPlain
{
    /// <summary>What she does for her health and her stamina between two moves: a kit or a drink in her hands, or her rest before a fight. Null when it is neither.</summary>
    /// <param name="state">The live state.</param>
    /// <param name="resting">True while a fight waits in its rest before a pull.</param>
    public static PlainNow? StaysAlive(GameState state, bool resting)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (RemedyUse.Now(state) is { } use)
        {
            return UsesRemedy(in use);
        }

        var q = state.Self.Qualities;
        return resting && state.Policy.PullRest is { } rest
            && q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax) && staminaMax > 0
            && q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax) && healthMax > 0
            ? RestsBeforeAFight((int)(stamina * 100 / staminaMax), (int)(health * 100 / healthMax), rest.UntilPercent)
            : null;
    }

    /// <summary>A kit or a drink is in her hands.</summary>
    /// <param name="use">What she uses.</param>
    public static PlainNow UsesRemedy(in RemedyUse use) => new(
        $"Using {Article(use.Name)}.",
        string.Create(CultureInfo.InvariantCulture, $"Her {(use.Vital == Remedies.Stamina ? "stamina" : "health")} was down to {use.Level:N0} of {use.Max:N0}."),
        null);

    /// <summary>She rests before the next fight.</summary>
    /// <param name="staminaPercent">Her stamina now, in percent.</param>
    /// <param name="healthPercent">Her health now, in percent.</param>
    /// <param name="untilPercent">Where she goes on.</param>
    public static PlainNow RestsBeforeAFight(int staminaPercent, int healthPercent, int untilPercent) => new(
        "Resting before the next fight.",
        string.Create(CultureInfo.InvariantCulture, $"Her stamina is at {staminaPercent}% and her health at {healthPercent}%: she goes on once both are at {untilPercent}%."),
        null);

    /// <summary>She would go home, and her health does not last the way: the lifestone command holds her still while the creatures hit her.</summary>
    /// <param name="seconds">The seconds the command takes.</param>
    public static string FightsOnForNow(double seconds) => string.Create(
        CultureInfo.InvariantCulture,
        $"Too dangerous to stay, but the lifestone command would hold her still for {seconds:0} seconds, longer than her health lasts: fighting on.");

    /// <summary>A way home that waits for a fight: the lifestone command is no time to have the creature on her.</summary>
    /// <param name="creature">The creature's name.</param>
    /// <param name="seconds">The seconds the command takes.</param>
    public static string FightsBeforeHome(string creature, double seconds) => string.Create(
        CultureInfo.InvariantCulture,
        $"Attacked by {Article(creature)} on the way home. The lifestone command would hold her still for {seconds:0} seconds with her shield down: fighting back first.");

    /// <summary>The command is taken although her health may not last it.</summary>
    /// <param name="fought">True after a fight that did not help, false with nothing in reach to fight.</param>
    public static string GoesHomeAnyway(bool fought) =>
        $"{(fought ? "Fighting back did not help" : "Nothing in reach to fight")}: taking the lifestone command, though her health may not last it.";

    /// <summary>A quest's way out of a dungeon on foot, where the lifestone command would be faster: with something on her her health does not last it.</summary>
    /// <param name="dungeon">The dungeon's name.</param>
    public static string WalksOutUnderAttack(string dungeon) =>
        $"Under attack, and her health would not last the lifestone command: walking out of {dungeon} instead.";

    /// <summary>What she sees is more than her health and her stamina hold now, so she does not go to it.</summary>
    /// <param name="creature">The creature's name.</param>
    /// <param name="count">How many come together, it among them.</param>
    /// <param name="forNow">False when one of them would beat her with full bars too.</param>
    public static string LeavesThemAlone(string creature, int count, bool forNow = true)
    {
        var them = count == 1 ? Upper(Article(creature)) : string.Create(CultureInfo.InvariantCulture, $"A group of {count} with {Article(creature)} in it");
        return forNow
            ? $"{them} is more than her health and stamina hold right now: leaving it alone."
            : $"{them} {(count == 1 ? "is" : "has")} one she could not beat with full health and stamina either: leaving it alone.";
    }

    /// <summary>A pull of more than the ground was picked for.</summary>
    public static string MoreThanSheCameFor(string creature, int count, int most) =>
        string.Create(CultureInfo.InvariantCulture, $"A group of {count} with {Article(creature)} in it is more than the {most} at once she came here for: leaving it alone.");

    private static string Upper(string word) => char.ToUpperInvariant(word[0]) + word[1..];
}
