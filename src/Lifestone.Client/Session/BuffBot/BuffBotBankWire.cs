using System.Globalization;
using System.Text.RegularExpressions;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>What a bank word asks the bot.</summary>
public enum BuffBotBankAsk
{
    /// <summary><see cref="BuffBotBankWire.HeldWord"/>: the teller's pieces, one line each.</summary>
    Held,

    /// <summary><see cref="BuffBotBankWire.GiveBackWord"/> and a number: that piece back.</summary>
    GiveBack,

    /// <summary><see cref="BuffBotBankWire.GiveBackWord"/> <see cref="BuffBotBankWire.AllWord"/>: every piece of the teller's back.</summary>
    GiveBackAll,
}

/// <summary>One bank word as the bot reads it.</summary>
/// <param name="Ask">What it asks.</param>
/// <param name="Number">The piece's number on the teller's list (a <see cref="BuffBotBankAsk.GiveBack"/>), else 0.</param>
public readonly record struct BuffBotBankCommand(BuffBotBankAsk Ask, int Number = 0);

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D141-D144; the owner, 2026-11-21): the bank of the real buff bot, Koji the Enchanter, a character of its own on the <c>buffbot</c> account. She hands it the pieces she wants kept and not
/// carried; it keeps them in its main pack, which holds nothing of its own (its tapers, scarabs and foci are in its side packs); she tells it <see cref="HeldWord"/> for her list and <see cref="GiveBackWord"/> for a piece back. Shared by the
/// bot's own client, which says these lines, and hers, which reads them: every line both sides read is here, each with its reader.
/// </summary>
/// <remarks>
/// <para><b>Single words (the owner, 2026-11-15).</b> A command is one word, with at most one word after it: <c>held</c>, <c>giveback 3</c>, <c>giveback all</c>. The word is matched whole, ignoring case and the spaces at the ends.</para>
/// <para><b>A give is the deposit.</b> A player's give to another player moves the item itself, its id and its database row (ACE <c>Player.GiveObjectToPlayer</c>, Player_Inventory.cs 3260-3378 @95ef426d), so a banked piece is saved with the
/// bot like any player's possessions. A <see cref="BuffBotWire.FeeName"/> given is still a credit (<see cref="BuffBotWire.Credits"/>); every other item is banked, or handed straight back with a line saying why.</para>
/// <para><b>Numbers.</b> Each teller's pieces are numbered from 1 in the order given, and a number is never used again for that teller, so a number read from an old list never names another piece.</para>
/// <para><b>Only the giver (D144).</b> The list and the give-back are the teller's own pieces only.</para>
/// </remarks>
public static partial class BuffBotBankWire
{
    /// <summary>The word that lists the teller's pieces.</summary>
    public const string HeldWord = "held";

    /// <summary>The word that asks a piece back, followed by its number or <see cref="AllWord"/>.</summary>
    public const string GiveBackWord = "giveback";

    /// <summary>The word after <see cref="GiveBackWord"/> that asks every piece back.</summary>
    public const string AllWord = "all";

    /// <summary>What the bot answers to <see cref="GiveBackWord"/> with no number, a number that is not one, or more words.</summary>
    public static string Usage { get; } = $"Tell me {HeldWord} for your list, then {GiveBackWord} and a number from it, or {GiveBackWord} {AllWord}.";

    /// <summary>The bank's part of the real bot's help line.</summary>
    public static string Help { get; } = $"Hand me an item to bank it. {Usage}";

    /// <summary>What the bot answers to <see cref="HeldWord"/> when it holds nothing of the teller's.</summary>
    public const string HeldNone = "I hold nothing of yours.";

    /// <summary>
    /// Reads a tell's text as a bank word. True with <paramref name="command"/> for a whole command; true with <paramref name="usage"/> set (and a default command) for <see cref="GiveBackWord"/> without a number it can read; false for
    /// any other text (a profile word, the credit word, anything).
    /// </summary>
    /// <param name="text">The tell's text.</param>
    /// <param name="command">The command read.</param>
    /// <param name="usage">The bot's answer to a give-back it cannot read (<see cref="Usage"/>), else null.</param>
    public static bool TryParse(string? text, out BuffBotBankCommand command, out string? usage)
    {
        command = default;
        usage = null;
        var words = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return false;
        }

        if (string.Equals(words[0], HeldWord, StringComparison.OrdinalIgnoreCase))
        {
            if (words.Length != 1)
            {
                return false;
            }

            command = new BuffBotBankCommand(BuffBotBankAsk.Held);
            return true;
        }

        if (!string.Equals(words[0], GiveBackWord, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (words.Length == 2 && string.Equals(words[1], AllWord, StringComparison.OrdinalIgnoreCase))
        {
            command = new BuffBotBankCommand(BuffBotBankAsk.GiveBackAll);
            return true;
        }

        var n = 0;
        var read = words.Length == 2 && (words[1].StartsWith('#') ? int.TryParse(words[1].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out n) : int.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out n));
        if (read && n > 0)
        {
            command = new BuffBotBankCommand(BuffBotBankAsk.GiveBack, n);
            return true;
        }

        usage = Usage;
        return true;
    }

    /// <summary>The text her client tells for a command (<c>held</c>, <c>giveback 3</c>, <c>giveback all</c>).</summary>
    /// <param name="command">The command.</param>
    public static string Say(BuffBotBankCommand command) => command.Ask switch
    {
        BuffBotBankAsk.Held => HeldWord,
        BuffBotBankAsk.GiveBackAll => GiveBackWord + " " + AllWord,
        BuffBotBankAsk.GiveBack when command.Number > 0 => string.Create(CultureInfo.InvariantCulture, $"{GiveBackWord} {command.Number}"),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "a give-back names a number of 1 or more"),
    };

    // ------------------------------------------------------------------------------------------------ the lines, each with its reader

    /// <summary>What the bot tells the giver once a piece is in its main pack and in its notebook.</summary>
    /// <param name="number">The piece's number on the giver's list.</param>
    /// <param name="name">The piece's name.</param>
    /// <param name="held">The giver's pieces with the bot now, this one with them.</param>
    /// <param name="free">The main pack's free slots now.</param>
    /// <param name="capacity">The main pack's slots (ACE's ItemsCapacity of the bot, read live).</param>
    public static string Banked(int number, string name, int held, int free, int capacity) =>
        string.Create(CultureInfo.InvariantCulture, $"Banked #{number}: {Clean(name)}. You have {Pieces(held)} with me; my main pack has {free} of {capacity} slots free.");

    /// <summary>Reads <see cref="Banked"/>.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="number">The number read.</param>
    /// <param name="name">The name read.</param>
    /// <param name="held">The giver's pieces with the bot.</param>
    public static bool TryReadBanked(string? text, out int number, out string name, out int held) => TryReadBanked(text, out number, out name, out held, out _, out _);

    /// <summary>Reads <see cref="Banked"/> with the main pack's room it names.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="number">The number read.</param>
    /// <param name="name">The name read.</param>
    /// <param name="held">The giver's pieces with the bot.</param>
    /// <param name="free">The main pack's free slots after this piece.</param>
    /// <param name="capacity">The main pack's slots.</param>
    public static bool TryReadBanked(string? text, out int number, out string name, out int held, out int free, out int capacity)
    {
        var m = BankedPattern().Match(text?.Trim() ?? string.Empty);
        (number, name, held, free, capacity) = (0, string.Empty, 0, 0, 0);
        if (!m.Success || !Int(m, 1, out var n) || !Int(m, 3, out var h) || !Int(m, 4, out var f) || !Int(m, 5, out var cap)
            || !string.Equals(m.Value, Banked(n, m.Groups[2].Value, h, f, cap), StringComparison.Ordinal))
        {
            return false;
        }

        (number, name, held, free, capacity) = (n, m.Groups[2].Value, h, f, cap);
        return true;
    }

    /// <summary>One line of the bot's answer to <see cref="HeldWord"/>: a piece of the teller's.</summary>
    /// <param name="number">Its number.</param>
    /// <param name="name">Its name.</param>
    public static string Held(int number, string name) => string.Create(CultureInfo.InvariantCulture, $"Held #{number}: {Clean(name)}");

    /// <summary>Reads <see cref="Held"/>.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="number">The number read.</param>
    /// <param name="name">The name read.</param>
    public static bool TryReadHeld(string? text, out int number, out string name)
    {
        var m = HeldPattern().Match(text?.Trim() ?? string.Empty);
        (number, name) = (0, string.Empty);
        if (!m.Success || !Int(m, 1, out var n) || !string.Equals(m.Value, Held(n, m.Groups[2].Value), StringComparison.Ordinal))
        {
            return false;
        }

        (number, name) = (n, m.Groups[2].Value);
        return true;
    }

    /// <summary>The last line of the bot's answer to <see cref="HeldWord"/> when it holds something of the teller's: the count, so her client knows the list is whole.</summary>
    /// <param name="count">The pieces listed.</param>
    /// <param name="free">The main pack's free slots.</param>
    /// <param name="capacity">The main pack's slots.</param>
    public static string HeldEnd(int count, int free, int capacity) =>
        string.Create(CultureInfo.InvariantCulture, $"That is all: {Pieces(count)}. My main pack has {free} of {capacity} slots free.");

    /// <summary>Reads <see cref="HeldEnd"/>.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="count">The pieces listed.</param>
    public static bool TryReadHeldEnd(string? text, out int count) => TryReadHeldEnd(text, out count, out _, out _);

    /// <summary>Reads <see cref="HeldEnd"/> with the main pack's room it names.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="count">The pieces listed.</param>
    /// <param name="free">The main pack's free slots.</param>
    /// <param name="capacity">The main pack's slots.</param>
    public static bool TryReadHeldEnd(string? text, out int count, out int free, out int capacity)
    {
        var m = HeldEndPattern().Match(text?.Trim() ?? string.Empty);
        (count, free, capacity) = (0, 0, 0);
        if (!m.Success || !Int(m, 1, out var n) || !Int(m, 2, out var f) || !Int(m, 3, out var cap) || !string.Equals(m.Value, HeldEnd(n, f, cap), StringComparison.Ordinal))
        {
            return false;
        }

        (count, free, capacity) = (n, f, cap);
        return true;
    }

    /// <summary>What the bot tells the teller before it gives a piece back (it may first walk to the teller: ACE moves a giver to the receiver, Player_Inventory.cs 3238).</summary>
    /// <param name="number">Its number.</param>
    /// <param name="name">Its name.</param>
    public static string Giving(int number, string name) => string.Create(CultureInfo.InvariantCulture, $"Here is #{number}: {Clean(name)}.");

    /// <summary>What the bot tells the teller once the piece has left its pack for hers (the check after the give).</summary>
    /// <param name="number">Its number.</param>
    /// <param name="name">Its name.</param>
    /// <param name="left">The teller's pieces still with the bot.</param>
    public static string GaveBack(int number, string name, int left) =>
        string.Create(CultureInfo.InvariantCulture, $"Given back #{number}: {Clean(name)}. You have {Pieces(left)} with me.");

    /// <summary>Reads <see cref="GaveBack"/>.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="number">The number read.</param>
    /// <param name="name">The name read.</param>
    /// <param name="left">The pieces still with the bot.</param>
    public static bool TryReadGaveBack(string? text, out int number, out string name, out int left)
    {
        var m = GaveBackPattern().Match(text?.Trim() ?? string.Empty);
        (number, name, left) = (0, string.Empty, 0);
        if (!m.Success || !Int(m, 1, out var n) || !Int(m, 3, out var l) || !string.Equals(m.Value, GaveBack(n, m.Groups[2].Value, l), StringComparison.Ordinal))
        {
            return false;
        }

        (number, name, left) = (n, m.Groups[2].Value, l);
        return true;
    }

    /// <summary>What the bot tells a teller who asks back a number it does not hold for them (never given, given back already, or another's).</summary>
    /// <param name="number">The number asked.</param>
    public static string NoSuch(int number) => string.Create(CultureInfo.InvariantCulture, $"I hold no #{number} of yours. Tell me {HeldWord} for your list.");

    /// <summary>How <see cref="Kept"/> begins: the bot still holds the piece.</summary>
    public const string KeptStart = "I keep #";

    /// <summary>What the bot tells the teller when a give-back did not happen and it still holds the piece: why, in a few words (<c>your pack has no room</c>).</summary>
    /// <param name="number">Its number.</param>
    /// <param name="name">Its name.</param>
    /// <param name="why">Why, in a few words.</param>
    public static string Kept(int number, string name, string why) =>
        string.Create(CultureInfo.InvariantCulture, $"{KeptStart}{number}: {Clean(name)}. {Sentence(why)}");

    /// <summary>Reads <see cref="Kept"/>.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="number">The number read.</param>
    /// <param name="name">The name read.</param>
    public static bool TryReadKept(string? text, out int number, out string name)
    {
        var m = KeptPattern().Match(text?.Trim() ?? string.Empty);
        (number, name) = (0, string.Empty);
        if (!m.Success || !Int(m, 1, out var n))
        {
            return false;
        }

        (number, name) = (n, m.Groups[2].Value);
        return true;
    }

    /// <summary>How <see cref="Refused"/> begins: the bot gives an item straight back that it will not bank.</summary>
    public const string RefusedStart = "I cannot bank your ";

    /// <summary>What the bot tells the giver of an item it hands straight back: why (its main pack is full, the item is a pack).</summary>
    /// <param name="name">The item's name.</param>
    /// <param name="why">Why, in a few words.</param>
    public static string Refused(string name, string why) => $"{RefusedStart}{Clean(name)}: {Sentence(why)} I give it back.";

    /// <summary>Reads <see cref="Refused"/>: the item's name.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="name">The name read.</param>
    public static bool TryReadRefused(string? text, out string name) => TryReadRefused(text, out name, out _);

    /// <summary>Reads <see cref="Refused"/>: the item's name and, when the reason is <see cref="FullWhy"/>, the main pack's slots it names.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="name">The name read.</param>
    /// <param name="fullCapacity">The main pack's slots when the reason is a full main pack, else 0.</param>
    public static bool TryReadRefused(string? text, out string name, out int fullCapacity)
    {
        var m = RefusedPattern().Match(text?.Trim() ?? string.Empty);
        name = m.Success ? m.Groups[1].Value : string.Empty;
        fullCapacity = 0;
        if (!m.Success)
        {
            return false;
        }

        // The reason is a full pack only when it is FullWhy's own sentence for the slots it names: read back, as the other readers do.
        var why = m.Groups[2].Value + ".";
        var digits = DigitsPattern().Match(why);
        if (digits.Success && int.TryParse(digits.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var capacity) && string.Equals(why, Sentence(FullWhy(capacity)), StringComparison.Ordinal))
        {
            fullCapacity = capacity;
        }

        return true;
    }

    /// <summary>The words <see cref="Refused"/> says for a full main pack.</summary>
    /// <param name="capacity">The main pack's slots.</param>
    public static string FullWhy(int capacity) => string.Create(CultureInfo.InvariantCulture, $"my main pack is full ({capacity} of {capacity} slots)");

    /// <summary>The words <see cref="Refused"/> says for a container.</summary>
    public const string ContainerWhy = "I bank no packs";

    /// <summary>The words <see cref="Kept"/> says when the teller's pack has no room.</summary>
    public const string NoRoomWhy = "your pack has no room for it";

    private static string Pieces(int n) => string.Create(CultureInfo.InvariantCulture, $"{n} piece{(n == 1 ? string.Empty : "s")}");

    /// <summary>A name as the lines carry it: one line, no line breaks.</summary>
    private static string Clean(string? name) => string.IsNullOrWhiteSpace(name) ? "an item" : name.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string Sentence(string why)
    {
        var t = (why ?? string.Empty).Trim();
        if (t.Length == 0)
        {
            return string.Empty;
        }

        t = char.ToUpperInvariant(t[0]) + t[1..];
        return t.EndsWith('.') ? t : t + ".";
    }

    private static bool Int(Match m, int group, out int value) =>
        int.TryParse(m.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    [GeneratedRegex(@"^Banked #(\d+): (.+)\. You have (\d+) pieces? with me; my main pack has (\d+) of (\d+) slots free\.$", RegexOptions.CultureInvariant)]
    private static partial Regex BankedPattern();

    [GeneratedRegex(@"^Held #(\d+): (.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex HeldPattern();

    [GeneratedRegex(@"^That is all: (\d+) pieces?\. My main pack has (\d+) of (\d+) slots free\.$", RegexOptions.CultureInvariant)]
    private static partial Regex HeldEndPattern();

    [GeneratedRegex(@"^Given back #(\d+): (.+)\. You have (\d+) pieces? with me\.$", RegexOptions.CultureInvariant)]
    private static partial Regex GaveBackPattern();

    [GeneratedRegex(@"^I keep #(\d+): (.+?)\. [^.]+\.$", RegexOptions.CultureInvariant)]
    private static partial Regex KeptPattern();

    [GeneratedRegex(@"^I cannot bank your (.+?): ([^:]+)\. I give it back\.$", RegexOptions.CultureInvariant)]
    private static partial Regex RefusedPattern();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex DigitsPattern();
}
