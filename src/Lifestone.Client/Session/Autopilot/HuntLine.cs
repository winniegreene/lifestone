using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What a hunt order says after its ground, read once for every route that makes one (a chat line, a model's <c>instruct</c> item, a line read back from the order book): its end (<see cref="HuntUntil"/>) and its tries.
/// <c>tries &lt;n&gt;</c> goes last. An order whose ground fails her ends failed at the <see cref="Tries"/>th failure (<see cref="HuntLease.TryFailed"/>); one with no <c>tries</c> has one try.
/// </summary>
/// <param name="Until">What ends the hunt.</param>
/// <param name="Tries">How many failures of the ground end it; from 1 to <see cref="MaxTries"/>.</param>
public sealed record HuntLine(HuntUntil Until, int Tries = 1)
{
    /// <summary>The word that names the tries on a line.</summary>
    public const string TriesWord = "tries";

    /// <summary>The most tries an order may ask: a bound against a typo, not a fact of the game.</summary>
    public const int MaxTries = 10;

    /// <summary>
    /// The line's words after its ground read back (<c>&lt;kind&gt; &lt;n&gt; [wcid] [tries &lt;n&gt;]</c>, or <c>tapers [tries &lt;n&gt;]</c>), or null with the refusal by name (<c>until-required: ...</c>, <c>bad-args: ...</c>).
    /// The end is <see cref="HuntUntil.Parse"/>'s; the tries are checked here, so every route refuses a bad value the same way.
    /// </summary>
    /// <param name="words">The words after the ground.</param>
    /// <param name="refusal">The refusal, <c>&lt;token&gt;: &lt;why&gt;</c>, or null.</param>
    public static HuntLine? Parse(IReadOnlyList<string> words, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(words);
        var at = -1;
        for (var i = 0; i < words.Count; i++)
        {
            if (string.Equals(words[i], TriesWord, StringComparison.OrdinalIgnoreCase))
            {
                at = i;
                break;
            }
        }

        if (at >= 0 && at != words.Count - 2)
        {
            refusal = at == words.Count - 1
                ? $"bad-args: tries takes a whole number from 1 to {MaxTries.ToString(CultureInfo.InvariantCulture)}"
                : $"bad-args: tries goes last, as 'tries <n>', a whole number from 1 to {MaxTries.ToString(CultureInfo.InvariantCulture)}";
            return null;
        }

        var until = HuntUntil.Parse(at < 0 ? words : [.. words.Take(at)], out refusal);
        if (until is null)
        {
            return null;
        }

        var tries = 1;
        if (at >= 0 && (!int.TryParse(words[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out tries) || tries < 1 || tries > MaxTries))
        {
            refusal = $"bad-args: tries must be a whole number from 1 to {MaxTries.ToString(CultureInfo.InvariantCulture)} ('{words[at + 1]}')";
            return null;
        }

        refusal = null;
        return new HuntLine(until, tries);
    }

    /// <summary>The chat line's tail: <c>kills 200</c>, <c>kills 200 tries 3</c>, <c>tapers</c>.</summary>
    public string Words => Tries > 1 ? string.Create(CultureInfo.InvariantCulture, $"{Until.Words} {TriesWord} {Tries}") : Until.Words;

    /// <summary>The dedupe key's tail: <see cref="HuntUntil.Key"/> for one try, then <c>|tries|&lt;n&gt;</c>, so an order with one try keeps the key it always had.</summary>
    public string Key => Tries > 1 ? string.Create(CultureInfo.InvariantCulture, $"{Until.Key}|{TriesWord}|{Tries}") : Until.Key;
}
