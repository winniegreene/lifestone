// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/Entity/Strings.cs (the DeathMessage lists Slashing to General) and Source/ACE.Server/Entity/DeathMessage.cs (AGPL-3.0)
// with changes: the three forms of each message as templates to read a name back out of; nothing of the random choice (Strings.GetDeathMessage) is kept.
namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The server's death messages, read back to the names in them. ACE fills a <c>DeathMessage</c>'s killer form with the victim's name (<c>Creature_Death.cs</c> <c>GetDeathMessage</c>: <c>string.Format(Killer, Name)</c>, sent to
/// the killing player as GameEvent 0x01AD), its victim form with the victim and the killer (<c>Player_Death.cs</c> <c>OnDeath</c>: <c>string.Format(Victim, Name, lastDamager.Name)</c>, GameEvent 0x01AC) and its broadcast form
/// the same way (GameMessage 0x019E). <c>{0}</c> is the victim, <c>{1}</c> the killer.
/// </summary>
public static class DeathMessageText
{
    /// <summary>Each message's killer, victim and broadcast forms, in ACE's list order.</summary>
    private static readonly (string Killer, string Victim, string Broadcast)[] Messages =
    [
        // Slashing
        ("You split {0} apart!", "{1} splits you apart!", "{1} splits {0} apart!"),
        ("You cleave {0} in twain!", "{1} cleaves you in twain!", "{1} cleaves {0} in twain!"),
        ("{0} is torn to ribbons by your assault!", "You are torn to ribbons by {1}'s assault!", "{0} is torn to ribbons by {1}'s assault!"),
        ("Your killing blow nearly turns {0} inside-out!", "{1}'s killing blow nearly turns you inside-out!", "{1}'s killing blow nearly turns {0} inside-out!"),

        // Piercing
        ("You run {0} through!", "{1} runs you through!", "{1} runs {0} through!"),
        ("{0} is fatally punctured!", "You are fatally punctured by {1}!", "{0} is fatally punctured by {1}!"),
        ("{0}'s perforated corpse falls before you!", "Your perforated corpse falls before {1}!", "{0}'s perforated corpse falls before {1}!"),
        ("{0}'s death is preceded by a sharp, stabbing pain!", "Your death is preceded by a sharp, stabbing pain, courtesy of {1}!", "{0}'s death is preceded by a sharp, stabbing pain, courtesy of {1}!"),

        // Bludgeoning
        ("You beat {0} to a lifeless pulp!", "{1} beats you to a lifeless pulp!", "{1} beats {0} to a lifeless pulp!"),
        ("{0} is shattered by your assault!", "Your body is shattered by {1}'s attack!", "{0}'s body is shattered by {1}'s attack!"),
        ("You flatten {0}'s body with the force of your assault!", "The force of {1}'s assault flattens you!", "The force of {1}'s assault flattens {0}!"),
        ("The thunder of crushing {0} is followed by the deafening silence of death!", "The thunder of {1} crushing {0} is followed by the deafening silence of your death!", "The thunder of {1} crushing {0} is followed by the deafening silence of death!"),

        // Fire
        ("You bring {0} to a fiery end!", "{1} brings you to a fiery end!", "{1} brings {0} to a fiery end!"),
        ("{0} is reduced to cinders!", "You are reduced to cinders by {1}!", "{1} reduced {0} to cinders!"),
        ("{0} is incinerated by your assault!", "You are incinerated by {1}'s assault!", "{0} is incinerated by {1}'s assault!"),
        ("{0}'s seared corpse smolders before you!", "Your seared corpse smolders before {1}!", "{0}'s seared corpse smolders before {1}!"),

        // Ice
        ("Your attack stops {0} cold!", "{1}'s attack stops you cold!", "{1}'s attack stops {0} cold!"),
        ("Your assault sends {0} to an icy death!", "{1}'s assault sends you to an icy death!", "{1}'s assault sends {0} to an icy death!"),
        ("{0} suffers a frozen fate!", "You suffer a frozen fate at the hands of {1}!", "{0} suffers a frozen fate at the hands of {1}!"),

        // Acid
        ("{0} is liquified by your attack!", "You are liquified by {1}'s attack!", "{0} is liquified by {1}'s attack!"),
        ("{0}'s last strength dissolves before you!", "Your last strength dissolves before {1}!", "{0}'s last strength dissolves before {1}!"),
        ("You reduce {0} to a sizzling, oozing mass!", "{1} reduces you to a sizzling, oozing mass!", "{1} reduces {0} to a sizzling, oozing mass!"),

        // Lightning
        ("Blistered by lightning, {0} falls!", "Blistered by {1}'s lightning, you die!", "Blistered by {1}'s lightning, {0} dies!"),
        ("Electricity tears {0} apart!", "Electricity from {1}'s attack tears you apart!", "Electricity from {1}'s attack tears {0} apart!"),
        ("Your lightning coruscates over {0}'s mortal remains!", "{1}'s lightning coruscates over your mortal remains!", "{1}'s lightning coruscates over {0}'s mortal remains!"),

        // Void
        ("{0} is dessicated by your attack!", "You are dessicated by {1}'s attack!", "{0} is dessicated by {1}'s attack!"),
        ("{0}'s last strength withers before you!", "Your last strength withers before {1}!", "{0}'s last strength withers before {1}!"),
        ("You reduce {0} to a drained, twisted corpse!", "{1} reduces you to a drained, twisted corpse!", "{1} reduces {0} to a drained, twisted corpse!"),

        // Critical
        ("You obliterate {0}!", "{1} obliterates you!", "{1} obliterates {0}!"),
        ("You smite {0} mightily!", "{1} smites you mightily!", "{1} smites {0} mightily!"),
        ("You knock {0} into next Morningthaw!", "{1} knocks you into next Morningthaw!", "{1} knocks {0} into next Morningthaw!"),
        ("{0} is utterly destroyed by your attack!", "You are utterly destroyed by {1}'s attack!", "{0} is utterly destroyed by {1}'s attack!"),
        ("{0} catches your attack, with dire consequences!", "You catch {1}'s attack, with dire consequences!", "{0} catches {1}'s attack, with dire consequences!"),
        ("You slay {0} viciously enough to impart death several times over!", "{1} slays you viciously enough to impart death several times over!", "{1} slays {0} viciously enough to impart death several times over!"),
        ("The deadly force of your attack is so strong that {0}'s ancestors feel it!", "The deadly force of {1}'s attack is so strong that your ancestors feel it!", "The deadly force of {1}'s attack is so strong that {0}'s ancestors feel it!"),

        // PKCritical
        ("You send {0} to death so violently that even the lifestone flinches!", "{1} sends you to your death so violently that even the lifestone flinches!", "{1} sends {0} to death so violently that even the lifestone flinches!"),

        // General
        ("You killed {0}!", "You were killed by {1}!", "{0} was killed by {1}!"),
        ("{0} died!", "You died!", "{0} died!"),
    ];

    /// <summary>The number of messages the table holds (the tests count ACE's lists against it).</summary>
    public static int Count => Messages.Length;

    /// <summary>The victim's name in a kill notice (GameEvent 0x01AD), read by its killer form; false when no form matches.</summary>
    /// <param name="text">The notice's text.</param>
    /// <param name="victim">The name as the server wrote it.</param>
    public static bool TryVictim(string text, out string victim)
    {
        victim = string.Empty;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var best = -1;
        foreach (var message in Messages)
        {
            if (TryCapture(message.Killer, "{0}", text, out var name, out var literal) && literal > best)
            {
                (victim, best) = (name, literal);
            }
        }

        return best >= 0;
    }

    /// <summary>
    /// The killer's name in the player's own death notice: a victim form (GameEvent 0x01AC) or, from the 0x019E broadcast, a broadcast form with <paramref name="self"/> as the victim. Null when the text matches a form that
    /// names no killer ("You died!"); false when it matches no form.
    /// </summary>
    /// <param name="text">The death message (<see cref="PlayerDied.Text"/>).</param>
    /// <param name="broadcast">True for the 0x019E's text (<see cref="DeathNoticeSource.PlayerKilledBroadcast"/>).</param>
    /// <param name="self">The player's name, the victim in a broadcast form and in the one victim form that names her; null when not known.</param>
    /// <param name="killer">The killer's name, or null for a form that names none.</param>
    public static bool TryKiller(string text, bool broadcast, string? self, out string? killer)
    {
        killer = null;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var best = -1;
        foreach (var message in Messages)
        {
            var form = broadcast ? message.Broadcast : message.Victim;
            if (form.Contains("{0}", StringComparison.Ordinal))
            {
                if (string.IsNullOrEmpty(self))
                {
                    continue;
                }

                form = form.Replace("{0}", self, StringComparison.Ordinal);
            }

            if (!form.Contains("{1}", StringComparison.Ordinal))
            {
                if (string.Equals(form, text, StringComparison.Ordinal) && form.Length > best)
                {
                    (killer, best) = (null, form.Length);
                }

                continue;
            }

            if (TryCapture(form, "{1}", text, out var name, out var literal) && literal > best)
            {
                (killer, best) = (name, literal);
            }
        }

        return best >= 0;
    }

    /// <summary>The text in <paramref name="slot"/>'s place when <paramref name="text"/> is <paramref name="form"/> with the slot filled; <paramref name="literal"/> is the form's fixed length, so the most specific form wins.</summary>
    private static bool TryCapture(string form, string slot, string text, out string captured, out int literal)
    {
        captured = string.Empty;
        literal = 0;
        var at = form.IndexOf(slot, StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }

        var prefix = form.AsSpan(0, at);
        var suffix = form.AsSpan(at + slot.Length);
        if (text.Length <= prefix.Length + suffix.Length || !text.AsSpan().StartsWith(prefix, StringComparison.Ordinal) || !text.AsSpan().EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        captured = text.Substring(prefix.Length, text.Length - prefix.Length - suffix.Length);
        literal = prefix.Length + suffix.Length;
        return true;
    }
}
