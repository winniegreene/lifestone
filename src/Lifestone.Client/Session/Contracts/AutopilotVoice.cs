using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The character's own pronoun in a finished sentence (docs/session.md section 212). Every sentence is written with "she"; for a man it is turned here, where it leaves for the panel, the chat or the status file.
/// Only she, her, hers and herself are turned, so a "he" is always someone else.
/// </summary>
public static class AutopilotVoice
{
    /// <summary>A man (ACE's Gender.cs). Any other gender, and one the server has not sent yet, keeps the words as they are written.</summary>
    public const int Man = 1;

    /// <summary>"Her" stands for the character before each of these.</summary>
    private static readonly HashSet<string> Alone = Words(
        "a about above across after again against alive all along alone also an and another any anything anyway around as at away back because before behind below beside between beyond both but by can could did do does down each either "
        + "else elsewhere enough everything for from had has have he here how if in inside instead into is it later may might must near never no nor not nothing now of off often on once onto or out outside over she should since so some "
        + "something soon still straight than that the then there these they this those through till to together too toward towards twice under until up upon was were what when where whether which while who why will with within without "
        + "would yet you");

    /// <summary>What the character is, not what is the character's: "leaves her stuck". Before a thing they are its: "her free slots".</summary>
    private static readonly HashSet<string> States = Words("alive awake busy clear dead free idle low poor ready slow slower strong stronger stuck weak weaker well");

    /// <summary>Words that go with "her" as well as with the thing after them: "sends her home", "her home town".</summary>
    private static readonly HashSet<string> Either = Words("best better first full half home last next only safe short");

    /// <summary>Such words that say how or how much where no thing follows: "costs her more than", "hits her hard".</summary>
    private static readonly HashSet<string> Adverbs = Words("close early fast hard late less long more most past right");

    /// <summary>After "her" these are the character's, with nothing after them: "her next, and she can already take it".</summary>
    private static readonly HashSet<string> Ranks = Words("first last next");

    /// <summary>What is done to or for the character, where a number, a place or a measure follows: "sends her home", "keeps her safe", "costs her 40 mana".</summary>
    private static readonly HashSet<string> DoneTo = Words(
        "bring bringing brings brought call called calling calls carried carries carry drive drives drove get gets getting help helped helps hit hits hold holds keep keeping keeps kept lead leads leave leaves leaving led left make makes making "
        + "move moved moves pay paying pays paid pull pulls put puts putting recall recalled recalling recalls save saved saves saving send sending sends sent serve served serves set sets suit suits take takes taking took walk walks");

    /// <summary>What the character is given, told or charged. The word after "her" may be that or the character's own thing: "gives her health".</summary>
    private static readonly HashSet<string> Gives = Words("ask asked asks charge charged charges charging cost costing costs gave give gives giving grant granted grants offer offered offers owe owes taught teach teaches tell tells told");

    /// <summary>Before "her" and one of <see cref="Verbs"/>, the character is the one who does it: "lets her go".</summary>
    private static readonly HashSet<string> Lets = Words("help helped helping helps let lets letting made make makes making saw see seeing sees watch watches watching");

    /// <summary>What the character does after one of <see cref="Lets"/>. After any other word most of these are its things: "her cast", "her rest".</summary>
    private static readonly HashSet<string> Verbs = Words(
        "ask be bring buy carry cast climb come die do drink drop enter fight find finish fly get give go have heal hit hold hunt join jump keep kill know learn leave live loot lose move open pass pay pick put reach read recall rest return run "
        + "salvage sell spend stand start stay step stop store survive swing take trade train travel turn use visit wait walk wear wield");

    /// <summary>Verbs that are no thing of the character's: "have her take it" is told apart by the word alone.</summary>
    private static readonly HashSet<string> OnlyVerbs = Words("be bring buy carry come die do enter find get give go have keep know learn leave lose pay put reach sell spend stay survive take wear wield");

    /// <summary>After each of these "her" begins a thing of the character's: "near her home", "over her 3 credits".</summary>
    private static readonly HashSet<string> Joins = Words(
        "above after against and around as at before below beyond but by for from in inside into like near of on or outside over past than to toward towards under up with within without");

    /// <summary>What a number after "her" counts when it is no thing of the character's: "hit her 3 times", "chases her 4 m behind".</summary>
    private static readonly HashSet<string> Units = Words("hours m metres minutes ms s seconds times");

    /// <summary>Things that end as an adverb does.</summary>
    private static readonly HashSet<string> Things = Words("ally family reply supply");

    /// <summary>Things of the character's own whose names begin with a capital, where "Her" begins the sentence. Any other capital there may be a name: "Her Lost Locket".</summary>
    private static readonly HashSet<string> OwnNames = Words(
        "Academy Arcane Coordination Creature Endurance Foci Focus Health Heal Item Life Lifestone Mana Pathwarden Portal Prismatic Pyreal Quickness Self Stamina Strength Training Ust Void War");

    private enum Case
    {
        His,
        Him,
        Unsure,
    }

    /// <summary><paramref name="sentence"/> in the words for <paramref name="gender"/>: the same string for anyone but a man.</summary>
    /// <param name="sentence">The finished sentence, or null.</param>
    /// <param name="gender">The gender the server sent (<see cref="PlayerQualities.Gender"/>).</param>
    [return: NotNullIfNotNull(nameof(sentence))]
    public static string? Of(string? sentence, int gender) => gender == Man && sentence is not null ? ForAMan(sentence, out _) : sentence;

    /// <summary>
    /// <paramref name="sentence"/> with a man's words. What stands in quotes is someone's own words and stays. So does a pronoun with a capital inside a sentence, and one in a key (<c>her-locket</c>): both are names.
    /// </summary>
    /// <param name="sentence">The finished sentence.</param>
    /// <param name="unsure">The first place whose word the rule only guessed, from "her" on, or null. No sentence of the code's own may have one.</param>
    public static string ForAMan(string sentence, out string? unsure)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        unsure = null;
        StringBuilder? turned = null;
        var copied = 0;
        for (var i = 0; i < sentence.Length; i++)
        {
            if (QuoteEnd(sentence, i) is { } close)
            {
                i = close;
                continue;
            }

            if (!char.IsAsciiLetter(sentence[i]))
            {
                continue;
            }

            var end = WordEnd(sentence, i);
            if (Turned(sentence, i, end, ref unsure) is { } word)
            {
                (turned ??= new StringBuilder(sentence.Length)).Append(sentence, copied, i - copied).Append(word);
                copied = end;
            }

            i = end - 1;
        }

        return turned is null ? sentence : turned.Append(sentence, copied, sentence.Length - copied).ToString();
    }

    /// <summary>Where the quote that opens at <paramref name="at"/> closes, or null when none does. A name or someone's own words in quotes stay as they are. An apostrophe in a word opens and closes nothing.</summary>
    private static int? QuoteEnd(string sentence, int at)
    {
        if (sentence[at] == '"')
        {
            return sentence.IndexOf('"', at + 1) is >= 0 and var close ? close : null;
        }

        if (sentence[at] != '\'' || (at > 0 && char.IsAsciiLetterOrDigit(sentence[at - 1])))
        {
            return null;
        }

        for (var i = at + 1; i < sentence.Length; i++)
        {
            if (sentence[i] == '\'' && (i + 1 == sentence.Length || !char.IsAsciiLetterOrDigit(sentence[i + 1])))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>A man's word for the word at <paramref name="start"/>, or null when it stays.</summary>
    private static string? Turned(string sentence, int start, int end, ref string? unsure)
    {
        var word = sentence.AsSpan(start, end - start);
        var she = word.Equals("she", StringComparison.OrdinalIgnoreCase);
        var her = word.Equals("her", StringComparison.OrdinalIgnoreCase);
        var hers = word.Equals("hers", StringComparison.OrdinalIgnoreCase);
        if (!(she || her || hers || word.Equals("herself", StringComparison.OrdinalIgnoreCase)) || InKey(sentence, start, end))
        {
            return null;
        }

        var capital = char.IsAsciiLetterUpper(word[0]);
        if (capital && (char.IsAsciiLetterUpper(word[1]) || !Begins(sentence, start)))
        {
            return null;
        }

        var next = WordAfter(sentence, end, out var after);
        if (capital && next.Length > 0 && char.IsAsciiLetterUpper(next[0]) && !(her && OwnNames.Contains(next)))
        {
            if (her)
            {
                unsure ??= sentence[start..];
            }

            return null;
        }

        if (!her)
        {
            return she ? (capital ? "He" : "he") : hers ? (capital ? "His" : "his") : capital ? "Himself" : "himself";
        }

        var which = capital ? Case.His : Decide(WordBefore(sentence, start), next, WordAfter(sentence, after, out _), QuoteAfter(sentence, end));
        if (which == Case.Unsure)
        {
            unsure ??= sentence[start..];
        }

        return which == Case.Him ? "him" : capital ? "His" : "his";
    }

    /// <summary>"Her" before a thing of the character's, or the character itself: what follows decides, and the word before it where that word goes with both.</summary>
    /// <param name="before">The word before, or empty.</param>
    /// <param name="next">The word after, or empty at a sentence's or a clause's end.</param>
    /// <param name="second">The word after that, or empty.</param>
    /// <param name="quoted">True when a name in quotes follows.</param>
    private static Case Decide(string before, string next, string second, bool quoted)
    {
        if (next.Length == 0)
        {
            return quoted && !Gives.Contains(before) ? Case.His : Case.Him;
        }

        if (char.IsAsciiLetterUpper(next[0]))
        {
            return Gives.Contains(before) ? Case.Unsure : Case.His; // a name, whatever its words
        }

        var ends = second.Length == 0 || Alone.Contains(second);
        if (Alone.Contains(next) || (ends && States.Contains(next)) || (Lets.Contains(before) && Verbs.Contains(next)) || (string.Equals(before, "have", StringComparison.OrdinalIgnoreCase) && OnlyVerbs.Contains(next)))
        {
            return Case.Him;
        }

        var joined = before.Length == 0 || Joins.Contains(before);
        if (char.IsAsciiDigit(next[0]))
        {
            return Gives.Contains(before) ? Case.Him : joined ? Case.His : Units.Contains(second) ? Case.Him : DoneTo.Contains(before) ? Case.Unsure : Case.His;
        }

        if (Gives.Contains(before))
        {
            return Either.Contains(next) || Adverbs.Contains(next) ? Case.Him : Case.Unsure;
        }

        if (Adverbs.Contains(next))
        {
            return ends && !joined ? Case.Him : Case.His;
        }

        if (Either.Contains(next))
        {
            return !ends || joined ? Case.His : DoneTo.Contains(before) ? Case.Him : Ranks.Contains(next) ? Case.His : Case.Unsure;
        }

        if (ends && next.EndsWith("ing", StringComparison.Ordinal))
        {
            return DoneTo.Contains(before) ? Case.Him : Lets.Contains(before) ? Case.Unsure : Case.His;
        }

        if (ends && next.EndsWith("ly", StringComparison.Ordinal))
        {
            return Things.Contains(next) ? Case.His : Case.Him;
        }

        return before.StartsWith("let", StringComparison.OrdinalIgnoreCase) && Lets.Contains(before) ? Case.Unsure : Case.His;
    }

    /// <summary>True where a sentence or a clause of its own begins: at the start, or after anything but a word, a comma or an apostrophe.</summary>
    private static bool Begins(string sentence, int start)
    {
        var i = start - 1;
        while (i >= 0 && sentence[i] == ' ')
        {
            i--;
        }

        return i < 0 || !(char.IsLetterOrDigit(sentence[i]) || sentence[i] is ',' or '\'' or '’');
    }

    /// <summary>True inside a key, a path or an option, where the word is part of a name.</summary>
    private static bool InKey(string sentence, int start, int end) =>
        (start > 0 && sentence[start - 1] is '-' or '_' or '/' or '\\') || (end < sentence.Length && sentence[end] is '-' or '_' or '/' or '\\');

    /// <summary>The end of the word at <paramref name="start"/>. An apostrophe ends it: "she's" is turned as "she" is.</summary>
    private static int WordEnd(string sentence, int start)
    {
        var end = start;
        while (end < sentence.Length && char.IsLetterOrDigit(sentence[end]))
        {
            end++;
        }

        return end;
    }

    /// <summary>The word after <paramref name="end"/> with what a hyphen joins to it, or empty when anything but a space and a word follows.</summary>
    private static string WordAfter(string sentence, int end, out int after)
    {
        var start = end;
        while (start < sentence.Length && sentence[start] == ' ')
        {
            start++;
        }

        if (start == end)
        {
            after = end;
            return string.Empty;
        }

        after = WordEnd(sentence, start);
        while (after > start && after + 1 < sentence.Length && sentence[after] == '-' && char.IsLetterOrDigit(sentence[after + 1]))
        {
            after = WordEnd(sentence, after + 1);
        }

        return sentence[start..after];
    }

    /// <summary>True when a name in quotes follows <paramref name="end"/>.</summary>
    private static bool QuoteAfter(string sentence, int end)
    {
        while (end < sentence.Length && sentence[end] == ' ')
        {
            end++;
        }

        return end < sentence.Length && sentence[end] is '"' or '\'' or '“' or '‘';
    }

    private static string WordBefore(string sentence, int start)
    {
        var end = start;
        while (end > 0 && sentence[end - 1] == ' ')
        {
            end--;
        }

        var first = end;
        while (first > 0 && char.IsLetterOrDigit(sentence[first - 1]))
        {
            first--;
        }

        return sentence[first..end];
    }

    private static HashSet<string> Words(string words) => new(words.Split(' '), StringComparer.OrdinalIgnoreCase);
}
