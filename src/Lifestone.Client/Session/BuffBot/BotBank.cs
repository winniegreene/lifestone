using System.Globalization;
using System.Text;
using System.Text.Json;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>One banked piece: who gave it, its number on that giver's list, the item's object id, weenie and name, when it was given, and the inscription it carried.</summary>
/// <param name="Giver">The giver's object id (ACE keeps a character's id across restarts).</param>
/// <param name="GiverName">The giver's name when it gave the piece, for the lines and the logs.</param>
/// <param name="Number">The piece's number on the giver's list (from 1, never used again for that giver).</param>
/// <param name="Item">The item's object id: a give between players moves the item itself, so the id stays the same in the bot's pack (ACE <c>Player.GiveObjectToPlayer</c>, Player_Inventory.cs 3260-3378 @95ef426d).</param>
/// <param name="Wcid">The item's weenie class id.</param>
/// <param name="Name">The item's name when it was given.</param>
/// <param name="GivenUtc">When it was given.</param>
/// <param name="Inscription">The inscription the bot's appraisal read when it banked the piece (<see cref="BankInscription"/>), or empty: a piece banked before inscriptions were read stays empty.</param>
public sealed record BotBankEntry(uint Giver, string GiverName, int Number, uint Item, uint Wcid, string Name, DateTime GivenUtc, string Inscription = "");

/// <summary>What the bot does with an item a player has just given it (<see cref="BotBank.Intake"/>).</summary>
public enum BotBankIntakeKind
{
    /// <summary>A <see cref="BuffBotWire.FeeName"/>: a credit, as with the stand-in (it joins the bot's own scarabs in a side pack).</summary>
    Credit,

    /// <summary>Banked: it goes in the main pack and the notebook.</summary>
    Bank,

    /// <summary>Given straight back: the main pack has no free slot (<see cref="BuffBotBankWire.FullWhy"/>).</summary>
    ReturnFull,

    /// <summary>Given straight back: it is a pack (<see cref="BuffBotBankWire.ContainerWhy"/>): a pack takes a pack slot, not one of the main pack's, and the bot's own packs hold its materials.</summary>
    ReturnContainer,
}

/// <summary>The notebook against the bot's real main pack: items in the pack it has no entry for, and entries whose item is not in the pack. Either is a loud line: the pack is the truth.</summary>
/// <param name="Unclaimed">Items in the main pack with no entry (whose they are is not known).</param>
/// <param name="Missing">Entries whose item is not in the main pack.</param>
public sealed record BotBankCheck(IReadOnlyList<uint> Unclaimed, IReadOnlyList<BotBankEntry> Missing)
{
    /// <summary>True when the notebook and the pack agree.</summary>
    public bool Clean => Unclaimed.Count == 0 && Missing.Count == 0;
}

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D141-D144): the real buff bot's notebook of its bank. The bot's main pack holds only the pieces players gave it (its own materials are in its side packs), and the notebook says whose each is
/// and its number on that player's list. The pack is the truth: ACE saves the items with the bot as it saves any player's, so a notebook lost or behind loses no item, only whose it is, and <see cref="Check"/> names every difference.
/// Pure, so <c>BotBankTests</c> runs it; the bot's own client reads the pack, calls it and writes its file.
/// </summary>
/// <remarks>
/// <para><b>Numbers (<see cref="BuffBotBankWire"/>).</b> A giver's pieces are numbered from 1 in the order given; the last number given is kept per giver, so a number is never used again, even after its piece went back.</para>
/// <para><b>Only the giver (D144).</b> <see cref="HeldBy"/>, <see cref="Find"/> and <see cref="HeldAnswer"/> read one giver's pieces only.</para>
/// <para><b>The file.</b> Lifestone.Client does no file I/O (hosts supply bytes: <c>ArchitectureTests</c>), so the notebook is its text (<see cref="ToJson"/>, <see cref="FromJson"/>) and the bot's windowless host (stage R3) reads
/// and writes <see cref="FileName"/>: whole, to a side file first and then moved over the old one, as the stand-in's ledger is (<c>BuffBotLedger</c>), so a crash mid-write leaves the last good copy. A text that cannot be read
/// throws by name, and the host never replaces such a file.</para>
/// </remarks>
public sealed class BotBank
{
    /// <summary>The notebook file's name.</summary>
    public const string FileName = "buffbot-bank.json";

    /// <summary>The file's format.</summary>
    public const int Version = 1;

    private readonly SortedDictionary<uint, BotBankEntry> _byItem = [];
    private readonly SortedDictionary<uint, int> _lastNumber = [];

    /// <summary>The pieces banked, of every giver.</summary>
    public int Count => _byItem.Count;

    /// <summary>Every entry, by item id.</summary>
    public IReadOnlyCollection<BotBankEntry> Entries => _byItem.Values;

    /// <summary>
    /// What the bot does with an item just given to it: a credit for the fee's ware, back for a pack or when the main pack has no free slot, else banked. <paramref name="freeBefore"/> is the main pack's free slots without this item (ACE
    /// puts a received item in the first container with room, Container.cs, so the bot reads its main pack as it was before the give).
    /// </summary>
    /// <param name="wcid">The item's weenie class id.</param>
    /// <param name="container">True when the item is a pack (ItemType Container).</param>
    /// <param name="freeBefore">The main pack's free slots without the item.</param>
    public static BotBankIntakeKind Intake(uint wcid, bool container, int freeBefore) =>
        wcid == BuffBotWire.FeeWcid ? BotBankIntakeKind.Credit
        : container ? BotBankIntakeKind.ReturnContainer
        : freeBefore <= 0 ? BotBankIntakeKind.ReturnFull
        : BotBankIntakeKind.Bank;

    /// <summary>The entry of <paramref name="item"/>, or null.</summary>
    /// <param name="item">The item's object id.</param>
    public BotBankEntry? OfItem(uint item) => _byItem.TryGetValue(item, out var e) ? e : null;

    /// <summary>Every banked item's object id (the kit leaves these in the main pack: <c>BotKitSteps</c>).</summary>
    public IReadOnlyCollection<uint> Items => _byItem.Keys;

    /// <summary>Records a piece banked: its number is the giver's next. An item already recorded keeps its entry (the same give seen twice), and that entry is returned.</summary>
    /// <param name="giver">The giver's object id.</param>
    /// <param name="giverName">The giver's name.</param>
    /// <param name="item">The item's object id.</param>
    /// <param name="wcid">Its weenie.</param>
    /// <param name="name">Its name.</param>
    /// <param name="utc">When.</param>
    /// <param name="inscription">Its inscription as the bot read it, or empty.</param>
    public BotBankEntry Deposit(uint giver, string giverName, uint item, uint wcid, string name, DateTime utc, string? inscription = null)
    {
        if (_byItem.TryGetValue(item, out var known))
        {
            return known;
        }

        var number = (_lastNumber.TryGetValue(giver, out var last) ? last : 0) + 1;
        _lastNumber[giver] = number;
        var entry = new BotBankEntry(giver, giverName ?? string.Empty, number, item, wcid, name ?? string.Empty, utc.ToUniversalTime(), inscription?.Trim() ?? string.Empty);
        _byItem[item] = entry;
        return entry;
    }

    /// <summary>The giver's pieces, by number.</summary>
    /// <param name="giver">The giver's object id.</param>
    public IReadOnlyList<BotBankEntry> HeldBy(uint giver) => [.. _byItem.Values.Where(e => e.Giver == giver).OrderBy(e => e.Number)];

    /// <summary>The giver's piece numbered <paramref name="number"/>, or null (never given, given back, or numbered on another giver's list).</summary>
    /// <param name="giver">The giver's object id.</param>
    /// <param name="number">The number.</param>
    public BotBankEntry? Find(uint giver, int number) => _byItem.Values.FirstOrDefault(e => e.Giver == giver && e.Number == number);

    /// <summary>Takes the entry of <paramref name="item"/> out, once the piece has left the bot's pack for its giver's (the check after the give).</summary>
    /// <param name="item">The item's object id.</param>
    /// <param name="removed">The entry taken out, or null.</param>
    public bool Remove(uint item, out BotBankEntry? removed)
    {
        if (_byItem.Remove(item, out var e))
        {
            removed = e;
            return true;
        }

        removed = null;
        return false;
    }

    /// <summary>The notebook against the items in the bot's main pack (see <see cref="BotBankCheck"/>).</summary>
    /// <param name="mainPack">The object ids of the items in the main pack, as the bot's client reads them.</param>
    public BotBankCheck Check(IEnumerable<uint> mainPack)
    {
        ArgumentNullException.ThrowIfNull(mainPack);
        var inPack = new HashSet<uint>(mainPack);
        return new BotBankCheck(
            [.. inPack.Where(id => !_byItem.ContainsKey(id)).Order()],
            [.. _byItem.Values.Where(e => !inPack.Contains(e.Item))]);
    }

    /// <summary>The bot's answer to <see cref="BuffBotBankWire.HeldWord"/> from <paramref name="giver"/>, one tell a line: <see cref="BuffBotBankWire.HeldNone"/>, or each piece with its inscription (<see cref="BankInscription.Held"/>) and the end line with the count.</summary>
    /// <param name="giver">The teller's object id.</param>
    /// <param name="free">The main pack's free slots.</param>
    /// <param name="capacity">The main pack's slots.</param>
    public IReadOnlyList<string> HeldAnswer(uint giver, int free, int capacity)
    {
        var held = HeldBy(giver);
        if (held.Count == 0)
        {
            return [BuffBotBankWire.HeldNone];
        }

        return [.. held.Select(e => BankInscription.Held(e.Number, e.Name, e.Inscription)), BuffBotBankWire.HeldEnd(held.Count, free, capacity)];
    }

    /// <summary>One line for the logs: the pieces, the givers, the last numbers.</summary>
    public string Summary() => string.Create(
        CultureInfo.InvariantCulture,
        $"pieces={_byItem.Count} givers={_byItem.Values.Select(e => e.Giver).Distinct().Count()} numbered={_lastNumber.Count}");

    /// <summary>The file's text: every entry and every giver's last number.</summary>
    /// <param name="utc">The time written.</param>
    public string ToJson(DateTime utc)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("version", Version);
            w.WriteString("written_utc", Utc(utc));
            w.WriteStartArray("last_numbers");
            foreach (var (giver, last) in _lastNumber)
            {
                w.WriteStartObject();
                w.WriteString("giver", Hex(giver));
                w.WriteNumber("last", last);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteStartArray("pieces");
            foreach (var e in _byItem.Values)
            {
                w.WriteStartObject();
                w.WriteString("item", Hex(e.Item));
                w.WriteNumber("wcid", e.Wcid);
                w.WriteString("name", e.Name);
                w.WriteString("giver", Hex(e.Giver));
                w.WriteString("giver_name", e.GiverName);
                w.WriteNumber("number", e.Number);
                w.WriteString("given_utc", Utc(e.GivenUtc));
                w.WriteString("inscription", e.Inscription);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Reads the file's text; throws <see cref="FormatException"/> naming the field at fault. A piece without <c>inscription</c> (a file written before it) reads as uninscribed.</summary>
    /// <param name="json">The text.</param>
    public static BotBank FromJson(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new FormatException("not JSON: " + e.Message, e);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("the top is not an object");
            }

            var version = Int(root, "version");
            if (version != Version)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"version {version}, not {Version}"));
            }

            var bank = new BotBank();
            foreach (var e in List(root, "last_numbers"))
            {
                var giver = HexOf(e, "giver");
                if (!bank._lastNumber.TryAdd(giver, (int)Int(e, "last")))
                {
                    throw new FormatException("the giver " + Hex(giver) + " has two last numbers");
                }
            }

            foreach (var e in List(root, "pieces"))
            {
                var item = HexOf(e, "item");
                var giver = HexOf(e, "giver");
                var number = (int)Int(e, "number");
                if (number < 1)
                {
                    throw new FormatException("the piece " + Hex(item) + " has number " + number.ToString(CultureInfo.InvariantCulture) + ", not 1 or more");
                }

                if (!bank._lastNumber.TryGetValue(giver, out var last) || number > last)
                {
                    throw new FormatException("the piece " + Hex(item) + " is numbered past its giver's last number");
                }

                if (bank._byItem.Values.Any(p => p.Giver == giver && p.Number == number))
                {
                    throw new FormatException("the giver " + Hex(giver) + " has two pieces numbered " + number.ToString(CultureInfo.InvariantCulture));
                }

                var entry = new BotBankEntry(giver, Text(e, "giver_name"), number, item, (uint)Int(e, "wcid"), Text(e, "name"), WhenOf(e, "given_utc"), OptionalText(e, "inscription"));
                if (!bank._byItem.TryAdd(item, entry))
                {
                    throw new FormatException("the item " + Hex(item) + " is listed twice");
                }
            }

            return bank;
        }
    }

    private static string Hex(uint id) => "0x" + id.ToString("X8", CultureInfo.InvariantCulture);

    private static string Utc(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static JsonElement.ArrayEnumerator List(JsonElement e, string name) =>
        e.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : throw new FormatException(name + " is not a list");

    private static long Int(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out var n) || n < 0 || n > uint.MaxValue)
        {
            throw new FormatException(name + " is not a whole number of 0 or more");
        }

        return n;
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : throw new FormatException(name + " is not text");

    private static string OptionalText(JsonElement e, string name) => e.TryGetProperty(name, out _) ? Text(e, name) : string.Empty;

    private static uint HexOf(JsonElement e, string name)
    {
        var text = Text(e, name);
        if (!text.StartsWith("0x", StringComparison.Ordinal) || text.Length != 10 || !uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id))
        {
            throw new FormatException(name + " '" + text + "' is not 0x and eight hex digits");
        }

        return id;
    }

    private static DateTime WhenOf(JsonElement e, string name)
    {
        var text = Text(e, name);
        return DateTime.TryParseExact(text, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when)
            ? when
            : throw new FormatException(name + " '" + text + "' is not a UTC time (yyyy-MM-ddTHH:mm:ssZ)");
    }
}
