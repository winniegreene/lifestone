using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's sentences for what her settings file makes her do (docs/session.md section 220, "In play").</summary>
public static partial class AutopilotPlain
{
    /// <summary>The start of a run whose settings file says <c>gates = ignore</c>.</summary>
    public const string GatesIgnored = "Your settings let her go wherever her level reaches, ready or not: she still falls back from any fight she is losing.";

    /// <summary>She gave a ground up for the session after <paramref name="retreats"/> retreats from it (<c>leave_after_retreats</c>).</summary>
    /// <param name="ground">The ground's name.</param>
    /// <param name="retreats">The retreats counted.</param>
    public static string LeftAfterRetreats(string ground, int retreats) =>
        string.Create(CultureInfo.InvariantCulture, $"Fell back from {ground} {retreats} times: giving it up for the rest of this session, as your settings ask.");

    /// <summary>The run ends for a supply under its line, in place of a trip (<c>restock = stop</c>).</summary>
    /// <param name="supply">The supply's name.</param>
    public static string RestockStops(string supply) => $"Low on {Plural(supply)}, and your settings say not to go to town for more: stopping here.";

    /// <summary>A supply topped up in place (<c>restock = grant</c>).</summary>
    /// <param name="supply">The supply's name.</param>
    /// <param name="count">The count she holds now.</param>
    public static string RestockGranted(string supply, int count) =>
        string.Create(CultureInfo.InvariantCulture, $"Low on {Plural(supply)}: topped up to {count} where she stands, as your settings allow.");

    /// <summary>The top-up in place did not bring a supply up, and the run ends.</summary>
    /// <param name="supply">The supply's name.</param>
    public static string RestockGrantFailed(string supply) => $"Low on {Plural(supply)}, and the top-up did not arrive: stopping here.";

    /// <summary>An item her settings file marks to drop, dropped where she stands.</summary>
    /// <param name="item">The item's name.</param>
    /// <param name="count">How many the stack held.</param>
    public static string ItemDropped(string item, int count) =>
        string.Create(CultureInfo.InvariantCulture, $"Your settings say to drop {(count > 1 ? $"{count} {Plural(item)}" : item)}: dropped where she stands.");

    /// <summary>An item her settings file marks to drop that stayed in her pack after the drop and one more try.</summary>
    /// <param name="item">The item's name.</param>
    public static string ItemDropFailed(string item) => $"Your settings say to drop {item}, but it would not leave her pack after two tries: carrying on with it.";

    /// <summary>Spell components her settings file marks to drop, kept while she lacks a school's focus.</summary>
    /// <param name="school">The school in words.</param>
    public static string ComponentsKeptForFocus(string school) =>
        $"Keeping the spell components your settings say to drop: she has no {school} focus yet, and without it those spells still burn them.";
}
