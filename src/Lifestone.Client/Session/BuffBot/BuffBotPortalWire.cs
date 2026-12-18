using System.Globalization;
using System.Text.RegularExpressions;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>Which of the bot's two portals: the one he turns left for (his Primary tie) or right for (his Secondary tie).</summary>
public enum BuffBotPortalSide
{
    /// <summary>His left: Primary Portal Tie 47 and Summon Primary Portal.</summary>
    Left,

    /// <summary>His right: Secondary Portal Tie 2646 and Summon Secondary Portal.</summary>
    Right,
}

/// <summary>Why the bot did not open a portal (<see cref="BuffBotPortalWire.TryReadRefusal"/>).</summary>
public enum BuffBotPortalRefusal
{
    /// <summary>No portal is set on that side, or none of his portals has that name.</summary>
    NotSet,

    /// <summary>He is not tied to the portal set on that side.</summary>
    NoTie,

    /// <summary>His mana is under the summon's cost.</summary>
    LowMana,

    /// <summary>The summon was cast but no gateway appeared, or ACE refused it.</summary>
    Failed,
}

/// <summary>
/// The real bot's portals (the owner's ruling of 2026-12-10, docs/session.md section 172): the tell that asks for one and every line he answers with, written and read here so his client and hers share one copy.
/// A tell is <c>portal &lt;left|right|name&gt;</c>, read whole and ignoring case; <c>portal</c> alone lists his portals.
/// </summary>
public static partial class BuffBotPortalWire
{
    /// <summary>The tell's first word.</summary>
    public const string Word = "portal";

    /// <summary>The side word of <see cref="BuffBotPortalSide.Left"/>.</summary>
    public const string LeftWord = "left";

    /// <summary>The side word of <see cref="BuffBotPortalSide.Right"/>.</summary>
    public const string RightWord = "right";

    /// <summary>The longest portal name a tell may carry.</summary>
    public const int MaxNameLength = 48;

    /// <summary>The side's word.</summary>
    /// <param name="side">The side.</param>
    public static string SideWord(BuffBotPortalSide side) => side == BuffBotPortalSide.Left ? LeftWord : RightWord;

    /// <summary>The tell that asks for the portal of <paramref name="side"/>.</summary>
    /// <param name="side">The side.</param>
    public static string Ask(BuffBotPortalSide side) => Word + " " + SideWord(side);

    /// <summary>
    /// Reads a tell: true when it starts with <see cref="Word"/>. <paramref name="words"/> is what follows, trimmed (empty for the bare word); <paramref name="side"/> is set when those words are a side word.
    /// </summary>
    /// <param name="text">The tell's text.</param>
    /// <param name="words">The words after the first, or empty.</param>
    /// <param name="side">The side named, or null for a name (or none).</param>
    public static bool TryParse(string? text, out string words, out BuffBotPortalSide? side)
    {
        words = string.Empty;
        side = null;
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return false;
        }

        if (string.Equals(t, Word, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!t.StartsWith(Word + " ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        words = Spaces().Replace(t[(Word.Length + 1)..].Trim(), " ");
        side = string.Equals(words, LeftWord, StringComparison.OrdinalIgnoreCase) ? BuffBotPortalSide.Left
            : string.Equals(words, RightWord, StringComparison.OrdinalIgnoreCase) ? BuffBotPortalSide.Right
            : null;
        return true;
    }

    /// <summary>A portal name a setting may give: 1 to <see cref="MaxNameLength"/> of letters, digits, spaces, apostrophes and hyphens, starting with a letter, and not a side word.</summary>
    /// <param name="name">The name.</param>
    public static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= MaxNameLength } && NameRule().IsMatch(name)
        && !string.Equals(name, LeftWord, StringComparison.OrdinalIgnoreCase) && !string.Equals(name, RightWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>The line that lists his portals: each side with its name, or that he holds none.</summary>
    /// <param name="left">The left portal's name, or null.</param>
    /// <param name="right">The right portal's name, or null.</param>
    public static string List(string? left, string? right) =>
        left is null && right is null
            ? "I hold no portals."
            : "My portals: " + string.Join("; ", new[] { left is null ? null : $"{LeftWord}: {left}", right is null ? null : $"{RightWord}: {right}" }.Where(s => s is not null)) + ". Tell me portal and its name or side.";

    /// <summary>The line once the gateway stands: its name, its side and how long it lasts (the spell table's PortalLifetime).</summary>
    /// <param name="name">The portal's name.</param>
    /// <param name="side">The side.</param>
    /// <param name="seconds">How long it lasts, in seconds.</param>
    public static string Up(string name, BuffBotPortalSide side, int seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"A portal to {name} stands to my {SideWord(side)} for {seconds} seconds.");

    /// <summary>The line when that side's gateway still stands from an earlier ask: the seconds left.</summary>
    /// <param name="name">The portal's name.</param>
    /// <param name="side">The side.</param>
    /// <param name="seconds">The seconds it still stands.</param>
    public static string Standing(string name, BuffBotPortalSide side, int seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"The portal to {name} still stands to my {SideWord(side)} for {seconds} seconds.");

    /// <summary>The refusal for a side with no portal set.</summary>
    /// <param name="side">The side.</param>
    public static string NotSet(BuffBotPortalSide side) => $"I hold no portal to my {SideWord(side)}.";

    /// <summary>The refusal for a name none of his portals has.</summary>
    /// <param name="words">The words told.</param>
    /// <param name="left">The left portal's name, or null.</param>
    /// <param name="right">The right portal's name, or null.</param>
    public static string NotSetNamed(string words, string? left, string? right) => $"I hold no portal called {words}. " + List(left, right);

    /// <summary>The refusal for a portal he is not tied to.</summary>
    /// <param name="name">The portal's name.</param>
    public static string NoTie(string name) => $"I am not tied to the portal to {name}.";

    /// <summary>The refusal for mana under the summon's cost.</summary>
    /// <param name="name">The portal's name.</param>
    /// <param name="mana">His mana now.</param>
    /// <param name="cost">The summon's base mana (the spell table's).</param>
    public static string LowMana(string name, int mana, int cost) =>
        string.Create(CultureInfo.InvariantCulture, $"I am low on mana for the portal to {name}: {mana} of {cost}. Ask me again soon.");

    /// <summary>The line when the summon did not bring a gateway.</summary>
    /// <param name="name">The portal's name.</param>
    /// <param name="why">Why, in a few words.</param>
    public static string Failed(string name, string why) => $"The portal to {name} did not open: {why}.";

    /// <summary>Reads <see cref="Up"/> or <see cref="Standing"/>: the gateway stands, and for how many seconds.</summary>
    /// <param name="line">A line he told.</param>
    /// <param name="name">The portal's name.</param>
    /// <param name="side">Its side.</param>
    /// <param name="seconds">The seconds it stands.</param>
    public static bool TryReadUp(string? line, out string name, out BuffBotPortalSide side, out int seconds)
    {
        name = string.Empty;
        side = BuffBotPortalSide.Left;
        seconds = 0;
        var m = line is null ? null : UpLine().Match(line);
        if (m is not { Success: true })
        {
            return false;
        }

        name = m.Groups["name"].Value;
        side = m.Groups["side"].Value == LeftWord ? BuffBotPortalSide.Left : BuffBotPortalSide.Right;
        return int.TryParse(m.Groups["s"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds);
    }

    /// <summary>Reads a refusal line (<see cref="NotSet"/>, <see cref="NotSetNamed"/>, <see cref="NoTie"/>, <see cref="LowMana"/>, <see cref="Failed"/>).</summary>
    /// <param name="line">A line he told.</param>
    /// <param name="refusal">Which refusal.</param>
    public static bool TryReadRefusal(string? line, out BuffBotPortalRefusal refusal)
    {
        refusal = default;
        if (line is null)
        {
            return false;
        }

        if (line.StartsWith("I hold no portal", StringComparison.Ordinal))
        {
            refusal = BuffBotPortalRefusal.NotSet;
            return true;
        }

        if (line.StartsWith("I am not tied to the portal to ", StringComparison.Ordinal))
        {
            refusal = BuffBotPortalRefusal.NoTie;
            return true;
        }

        if (line.StartsWith("I am low on mana for the portal to ", StringComparison.Ordinal))
        {
            refusal = BuffBotPortalRefusal.LowMana;
            return true;
        }

        if (line.StartsWith("The portal to ", StringComparison.Ordinal) && line.Contains(" did not open: ", StringComparison.Ordinal))
        {
            refusal = BuffBotPortalRefusal.Failed;
            return true;
        }

        return false;
    }

    [GeneratedRegex(@"^(A portal to|The portal to) (?<name>.+?) (stands|still stands) to my (?<side>left|right) for (?<s>[0-9]+) seconds\.$", RegexOptions.CultureInvariant)]
    private static partial Regex UpLine();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9 '\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex NameRule();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
