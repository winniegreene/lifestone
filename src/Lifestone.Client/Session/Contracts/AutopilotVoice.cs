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

    /// <summary>Before "her" and one of <see cref="Verbs"/>, the character is the one who does it: "lets her go".</summary>
    private static readonly HashSet<string> Lets = Words("let lets letting help helps helped helping make makes made making see sees saw watch watches");

    /// <summary>What the character does after one of <see cref="Lets"/>. After any other word most of these are its things: "her cast", "her rest".</summary>
    private static readonly HashSet<string> Verbs = Words(
        "ask be bring buy carry cast climb come die do drink drop enter fight find finish fly get give go have heal hit hold hunt join jump keep kill know learn leave live loot lose move open pass pay pick put reach read recall rest return run "
        + "salvage sell spend stand start stay step stop store survive swing take trade train travel turn use visit wait walk wear");

    /// <summary>Verbs that are no thing of the character's: "have her take it" is told apart by the word alone.</summary>
    private static readonly HashSet<string> OnlyVerbs = Words("be bring buy carry come die do enter find get give go have keep know learn leave lose pay put reach sell spend stay survive take wear");

    /// <summary>"Her" stands for the character before each of these.</summary>
    private static readonly HashSet<string> Alone = Words(
        "a about above across after again against alive all along alone also an and any anything anyway around as at away back because before behind below beside between beyond but by can could did do does down either else enough everything "
        + "for from had has have he here how if in inside instead into is it may might must near never nor not nothing now of off on once onto or out outside over she should since so some something still straight than that the then there these "
        + "they this those through till to too toward towards twice under until up upon was well were what when where which while who why will with within without would yet you");

    /// <summary>Words that go with "her" as well as with the thing after them: "sends her home", "her home town".</summary>
    private static readonly HashSet<string> Either = Words("best better first full half home last less long more most next only past right safe");

    /// <summary>What a character is kept, left or made: "keeps her safe".</summary>
    private static readonly HashSet<string> States = Words("alive awake better busy clear dead fit free idle low poor ready safe short slow slower strong stronger stuck weak weaker");

    private static readonly HashSet<string> Keeps = Words("find finds get gets keep keeps keeping kept leave leaves leaving left make makes making render renders");

    private static readonly HashSet<string> Moves = Words(
        "bring brings bringing brought carry carries carried get gets help helps keep keeps kept lead leads led move moves moved put puts send sends sending sent serve serves served suit suits take takes taking took walk walks");

    /// <summary>"Gives her 3 casts": what follows is what the character gets, a number or an amount for certain.</summary>
    private static readonly HashSet<string> Gives = Words("asks charge charged charges charging cost costs costing gave give gives giving grant granted grants offer offered offers owe owes taught teach teaches tell tells told");

    private static readonly HashSet<string> Places = Words("above around at below beyond by from in inside into near of on outside past to toward towards");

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
            if (sentence[i] == '"' && sentence.IndexOf('"', i + 1) is >= 0 and var close)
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

        var which = capital ? Case.His : Decide(WordBefore(sentence, start), next, WordAfter(sentence, after, out _));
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
    private static Case Decide(string before, string next, string second)
    {
        var ends = second.Length == 0 || Alone.Contains(second);
        if (next.Length == 0)
        {
            return Case.Him;
        }

        if (Alone.Contains(next) || (Lets.Contains(before) && Verbs.Contains(next)) || (string.Equals(before, "have", StringComparison.OrdinalIgnoreCase) && OnlyVerbs.Contains(next)))
        {
            return Case.Him;
        }

        if (Gives.Contains(before))
        {
            return char.IsAsciiDigit(next[0]) || Either.Contains(next) ? Case.Him : Case.Unsure;
        }

        if (Keeps.Contains(before) && ends && (States.Contains(next) || next.EndsWith("ing", StringComparison.Ordinal)))
        {
            return Case.Him;
        }

        if (Either.Contains(next))
        {
            return !ends ? Case.His
                : string.Equals(next, "home", StringComparison.OrdinalIgnoreCase) && Places.Contains(before) ? Case.His
                : Moves.Contains(before) ? Case.Him
                : Case.Unsure;
        }

        if (next.EndsWith("ly", StringComparison.Ordinal) && ends)
        {
            return Case.Unsure;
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

    /// <summary>The word after <paramref name="end"/>, or empty when anything but a space follows.</summary>
    private static string WordAfter(string sentence, int end, out int after)
    {
        var start = end;
        while (start < sentence.Length && sentence[start] == ' ')
        {
            start++;
        }

        after = start == end ? end : WordEnd(sentence, start);
        return start == end ? string.Empty : sentence[start..after];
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
