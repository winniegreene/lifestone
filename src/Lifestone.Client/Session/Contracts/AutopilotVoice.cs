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

    /// <summary>Words that begin no thing: before each of these "her" is the character.</summary>
    private static readonly HashSet<string> Alone = Words(
        "a about above across after again against ahead all along alongside also although am among an and another any anybody anymore anyone anything anyway anywhere apart are around as aside at away be became "
        + "because become becomes been before began behind being below beneath beside besides between beyond both but by came can cannot comes could did died dies do does during each either else elsewhere enough "
        + "even every everyone everything everywhere except for forever forward forwards from gave gets gives goes got had has have having he here him his how however if in instead into is it its just like may me "
        + "must neither no nobody none nor not nothing nowhere of on onto or otherwise out over per ran rather she should since so some somebody someone something sometimes somewhere stood than that the their them "
        + "themselves there these they this those though through throughout till to today together tomorrow tonight took toward towards under unless until up upon us via was we went were what whatever when whenever "
        + "where wherever whether which while who whoever whom whose why with within without would yesterday you your");

    /// <summary>What the character is, or how a thing is done to it: "leaves her stuck", "hits her hard". Before a thing they are the thing's: "her free slots", "her hard bed".</summary>
    private static readonly HashSet<string> States = Words(
        "alive alone asleep awake better busy cheaper clear close closer dead deeper earlier early easier east exposed farther fast faster free full further gone hard harder heavier helpless higher idle late least "
        + "less lighter long longer low lower lying more most nearer north only poor poorer quicker ready rich richer rooted safe safer short sitting sleeping slow slower sooner south standing straight strong "
        + "stronger stuck trapped unarmed unbuffed waiting weak weaker well west worse wounded");

    /// <summary>Such words that go before another as well: "hits her now", "her now empty bottle".</summary>
    private static readonly HashSet<string> Times = Words("almost always ever later much never now often once soon still then too twice very yet");

    /// <summary>Where the character is brought: "takes her inside the temple". Before a thing they are the thing's: "her off hand".</summary>
    private static readonly HashSet<string> Sides = Words("down inside near off outside past");

    /// <summary>Words for a thing of the character's as well as for the character's place among others: "it is her last", "hits her last".</summary>
    private static readonly HashSet<string> Ranks = Words("best eight first five four half last next nine one seven six ten three two worst");

    /// <summary>What is done to the character, and to few things of the character's: "attacks her", "attacks her camp".</summary>
    private static readonly HashSet<string> Chases = Words("admit admits admitted admitting attack attacked attacking attacks chase chased chases chasing");

    /// <summary>What has its price: "costs her 40 mana", "costs her more".</summary>
    private static readonly HashSet<string> Costs = Words("charge charged charges charging cost costing costs owe owed owes");

    /// <summary>Verbs with someone who gets a thing: "sells her tapers" is said of a vendor and of the character.</summary>
    private static readonly HashSet<string> Gives = Words(
        "ask asked asks award awarded awards bought bring bringing brings brought buy buying buys charge charged charges charging cost costing costs deal deals dealt denied denies deny earn earned earns fed feed "
        + "feeds fetch fetched fetches find finding finds found gave get gets getting give gives giving got grant granted grants hand handed handing hands leave leaves leaving left lend lends lent made make makes "
        + "making offer offered offers owe owed owes paid pay paying pays promise promised promises refuse refused refuses save saved saves saving sell selling sells send sending sends sent show showed showing shows "
        + "sold spare spared spares taught teach teaches tell tells told win wins wish wishes won");

    /// <summary>Verbs that go with the character and with a thing of the character's: "keeps her warm", "keeps her lines".</summary>
    private static readonly HashSet<string> Takes = Words(
        "call called calling calls carried carries carry carrying catch catches catching caught did do does doing drive drives driving drove follow followed following follows guide guided guides heal healed "
        + "healing heals hear heard hears held help helped helping helps hit hits hitting hold holding holds hurt hurting hurts keep keeping keeps kept kill killed killing kills knock knocked knocks land lands lead "
        + "leading leads led let lets letting lift lifts lock locks move moved moves moving pull pulled pulls push pushed pushes put puts putting reach reached reaches reaching recall recalled recalling recalls "
        + "render renders rescue rescued rescues saw see seeing sees serve served serves set sets setting slow slowed slows stop stopped stops suit suits take takes taking teleport teleported teleports threw throw "
        + "throws took trap trapped traps turn turned turning turns wake wakes walk walked walks watch watched watches watching woke");

    /// <summary>What brings the character to a place: "sends her home", "takes her back". Others are said of a thing as well: "hurts her back".</summary>
    private static readonly HashSet<string> Moves = Words(
        "bring bringing brings brought call called calling calls carried carries carry carrying drive drives driving drove follow followed follows get gets getting got guide guided guides held hold holding holds "
        + "keep keeping keeps kept lead leading leads led let lets letting pull pulled pulls recall recalled recalling recalls send sending sends sent take takes taking teleport teleported teleports took walk walked "
        + "walks");

    /// <summary>Verbs with someone who then does something: "lets her go".</summary>
    private static readonly HashSet<string> Lets = Words("had has have having hear heard hears help helped helping helps let lets letting made make makes making saw see seeing sees watch watched watches watching");

    /// <summary>What the character does after one of <see cref="Lets"/>, and no thing of the character's.</summary>
    private static readonly HashSet<string> OnlyVerbs = Words("be become bring buy carry come die do enter get give go have know learn lose put recover sell survive wear wield");

    /// <summary>What the character does after "let" and "have", and a thing of the character's: "lets her rest", "her rest".</summary>
    private static readonly HashSet<string> Verbs = Words(
        "cast climb drink drop fight find finish fly hit hold hunt join jump keep kill leave live loot move open pass pay pick reach read recall rest return run salvage sleep spend stand start stay step stop store "
        + "swing take trade train travel turn use visit wait walk");

    /// <summary>After each of these stands the character as well as a thing of the character's: "near her", "near her home".</summary>
    private static readonly HashSet<string> Near = Words(
        "above after against around at before behind below beside between beyond by for from in inside into like near of off on onto outside over past round than through to toward towards under until up with "
        + "within without");

    /// <summary>The character's own whatever the verb: one thing with no "a" or "the" before it, or what nobody gives. "Gives her sword", "sells her loot".</summary>
    private static readonly HashSet<string> Own = Words(
        "ally arrow axe bag bar bars bearings bed belt body bolt book boot bottle bow brother buff camp chance chest choice cloak corpse count dagger dirk eye eyes face family feet figure finds finger friend gear "
        + "gem gift glove goal ground hand hand-ins hands head helmet herb house job key kills kit letter level lifestone limit line lines list load loot map mind name neck necklace number order outfit pack packs "
        + "path piece pieces place plan pocket position post potion purse quest question rank rate rating rent reply ring robe room round route rung sack salvage scarab score scroll share shield side sight slot "
        + "spare spares spear spell spot staff stock stone supply sword taper target task total trinket trip trips villa wand way weapon wound wounds");

    /// <summary>What the character has and is given: "keeps her tapers" is its own, "sells her tapers" may be a vendor.</summary>
    private static readonly HashSet<string> Goods = Words(
        "armour bolts books breath buffs burden clothing coin credits experience foci focus health items kits mana notes orders potions quests recall rings scarabs scrolls skill skills spells stamina stones "
        + "strength supplies tapers tasks time vitae wands weapons work xp");

    /// <summary>Things of the character's own whose names begin with a capital, where "Her" begins the sentence. Any other capital there may be a name: "Her Lost Locket".</summary>
    private static readonly HashSet<string> OwnNames = Words(
        "Academy Arcane Coordination Creature Endurance Foci Focus Heal Health Item Life Lifestone Mana Pathwarden Portal Prismatic Pyreal Quickness Self Stamina Strength Training Ust Void War");

    private enum Case
    {
        His,
        Him,
        Unsure,
    }

    /// <summary>The words round a "her", each empty where its clause ends there; <paramref name="Doer"/> stands before <paramref name="Before"/>, and <paramref name="Quoted"/> says that a name in quotes follows.</summary>
    private readonly record struct Around(string Doer, string Before, string Next, string Second, string Third, bool Quoted);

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

        var which = capital ? Case.His : Decide(Round(sentence, start, next, after));
        if (which == Case.Unsure)
        {
            unsure ??= sentence[start..];
        }

        return which == Case.Him ? "him" : capital ? "His" : "his";
    }

    /// <summary>"Her" before a thing of the character's, or the character itself. The words after it decide, and where they go with both, the words before it. What still goes both ways is <see cref="Case.Unsure"/>.</summary>
    private static Case Decide(in Around her)
    {
        var (before, next, second) = (her.Before, her.Next, her.Second);
        var (gives, takes, near) = (Gives.Contains(before), Takes.Contains(before), Near.Contains(before));
        if (next.Length == 0)
        {
            return !her.Quoted ? Case.Him : gives || takes ? Case.Unsure : Case.His;
        }

        if (next == "own" || before == "worth")
        {
            return Case.His; // "worth her while"
        }

        var (chases, lets, name) = (Chases.Contains(before), Lets.Contains(before), char.IsAsciiLetterUpper(next[0]));
        if (!name && (Alone.Contains(next) || (lets && OnlyVerbs.Contains(next))))
        {
            return Case.Him;
        }

        if (her.Doer == "she")
        {
            return Case.His; // she does it: were it done to her, the word would be "herself"
        }

        if (name)
        {
            return gives || chases || (takes && !OwnNames.Contains(next)) ? Case.Unsure : Case.His; // a name, whatever its words
        }

        if (char.IsAsciiDigit(next[0]))
        {
            var time = second is "s" or "seconds" or "minutes" or "hours";
            return Costs.Contains(before) || (time && her.Third is "ago" or "later") || (second is "times" or "m" or "metres" && !near) ? Case.Him
                : gives || takes || second == "times" || (time && !near) ? Case.Unsure : Case.His;
        }

        // no thing follows: "hits her hard", "hits her hard enough", "takes her straight back"
        var ends = Ends(second);
        var stops = ends || char.IsAsciiDigit(second[0]) || (Ends(her.Third) && (States.Contains(second) || Times.Contains(second) || second is "back" or "home" or "first"));
        var verb = gives || takes || lets || (!near && before.Length > 0 && !Alone.Contains(before));
        if (Sides.Contains(next) && !stops)
        {
            return !verb ? Case.His : char.IsAsciiLetterUpper(second[0]) ? Case.Him : Case.Unsure; // "takes her past Holtburg"
        }

        if (stops && (States.Contains(next) || Times.Contains(next) || Sides.Contains(next) || next == "right"))
        {
            var joined = second is "and" or "or" or "but";
            return near && next is "past" or "right" ? (joined || second is "" or "is" ? Case.His : Case.Unsure) // "on her right", "to her right away"
                : joined && !(gives || takes || chases) ? Case.Unsure : Case.Him; // "makes her slow and weak", "her slow and steady walk"
        }

        if (Costs.Contains(before) && (Times.Contains(next) || next is "more" or "less"))
        {
            return Case.Him;
        }

        if (Times.Contains(next))
        {
            return next == "never" && Ends(her.Third) && second.EndsWith('s') ? Case.Him : Case.Unsure; // "a gate that refuses her never opens for"
        }

        if (stops && next is "back" or "home")
        {
            return verb ? (Moves.Contains(before) ? Case.Him : Case.Unsure)
                : before is "with" or "without" || (next == "back" && (!ends || before is "after" or "by" or "for" or "near" or "to")) ? Case.Unsure : Case.His; // "on her back", "for her back at"
        }

        if (stops && Ranks.Contains(next) && (verb || near))
        {
            return chases ? Case.Him : next != "best" ? Case.Unsure : near ? Case.His : before is "suit" or "suits" or "serve" or "served" or "serves" ? Case.Him : Case.Unsure;
        }

        if (next is "might" or "will")
        {
            return ends && !near && !verb ? Case.His : Case.Unsure;
        }

        if (lets && Verbs.Contains(next))
        {
            return stops && before is "have" or "let" or "lets" or "letting" ? Case.Him : Case.Unsure;
        }

        if (ends && next.EndsWith("ly", StringComparison.Ordinal) && !Own.Contains(next))
        {
            return verb && next is not ("daily" or "weekly") ? Case.Him : Case.Unsure;
        }

        if (chases && next.EndsWith('s') && Verbs.Contains(next[..^1]))
        {
            return Case.Him; // "a creature that attacked her stays the target"
        }

        if (gives || takes || chases)
        {
            return Own.Contains(next) || Own.Contains(second) || ((!gives || takes || her.Doer.Length == 0) && (Goods.Contains(next) || Goods.Contains(second))) ? Case.His : Case.Unsure;
        }

        // "the door behind her closed", "with her resting at home", "the wolf beside her sleeps"
        var does = (next.Length > 4 && next.EndsWith("ed", StringComparison.Ordinal) && !next.EndsWith("eed", StringComparison.Ordinal))
            || (before is "with" or "without" && next.EndsWith("ing", StringComparison.Ordinal))
            || (before is "above" or "around" or "behind" or "below" or "beside" or "near" or "round" && (Verbs.Contains(next) || (next.EndsWith('s') && !Goods.Contains(next) && !Own.Contains(next))));
        return stops && does ? Case.Unsure : Case.His;
    }

    /// <summary>True where <paramref name="word"/> is no thing and none can follow it.</summary>
    private static bool Ends(string word) => word.Length == 0 || Alone.Contains(word);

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

    /// <summary>The end of the word at <paramref name="start"/>. An apostrophe ends it: "she's" is turned as "she" is. A number keeps its point.</summary>
    private static int WordEnd(string sentence, int start)
    {
        var end = start;
        while (end < sentence.Length && (char.IsLetterOrDigit(sentence[end])
            || (sentence[end] is '.' or ',' && end > start && char.IsAsciiDigit(sentence[end - 1]) && end + 1 < sentence.Length && char.IsAsciiDigit(sentence[end + 1]))))
        {
            end++;
        }

        return end;
    }

    private static Around Round(string sentence, int start, string next, int after)
    {
        var before = WordBefore(sentence, start, out var first);
        var doer = before.Length == 0 ? before : WordBefore(sentence, first, out _);
        var second = WordAfter(sentence, after, out var end);
        return new Around(doer.ToLowerInvariant(), before.ToLowerInvariant(), next, second, WordAfter(sentence, end, out _), QuoteAfter(sentence, WordEnd(sentence, start)));
    }

    /// <summary>The word after <paramref name="end"/> with what a hyphen joins to it; what stands in brackets between is passed over. Empty when anything but a word follows, and an apostrophe where the word at <paramref name="end"/> owns the next.</summary>
    private static string WordAfter(string sentence, int end, out int after)
    {
        var start = SpacesEnd(sentence, end);
        if (start > end && start < sentence.Length && sentence[start] == '(' && sentence.IndexOf(')', start) is >= 0 and var close)
        {
            start = SpacesEnd(sentence, close + 1);
        }

        if (start == end)
        {
            after = end;
            return end + 1 < sentence.Length && sentence[end] is '\'' or '’' && char.IsLetter(sentence[end + 1]) ? "'" : string.Empty;
        }

        after = WordEnd(sentence, start);
        while (after > start && after + 1 < sentence.Length && sentence[after] == '-' && char.IsLetterOrDigit(sentence[after + 1]))
        {
            after = WordEnd(sentence, after + 1);
        }

        return sentence[start..after];
    }

    private static int SpacesEnd(string sentence, int start)
    {
        while (start < sentence.Length && sentence[start] == ' ')
        {
            start++;
        }

        return start;
    }

    /// <summary>True when a name in quotes follows <paramref name="end"/>.</summary>
    private static bool QuoteAfter(string sentence, int end)
    {
        end = SpacesEnd(sentence, end);
        return end < sentence.Length && sentence[end] is '"' or '\'' or '“' or '‘';
    }

    /// <summary>The word before <paramref name="start"/>, or empty when anything but a space and a word stands there.</summary>
    private static string WordBefore(string sentence, int start, out int first)
    {
        var end = start;
        while (end > 0 && sentence[end - 1] == ' ')
        {
            end--;
        }

        first = end;
        while (first > 0 && char.IsLetterOrDigit(sentence[first - 1]))
        {
            first--;
        }

        return sentence[first..end];
    }

    private static HashSet<string> Words(string words) => new(words.Split(' '), StringComparer.OrdinalIgnoreCase);
}
