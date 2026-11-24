using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>The order kinds Koji's desk takes (docs/bot-orders.md section 3).</summary>
public static class BotOrderKinds
{
    /// <summary>Answers at once: the desk is open and reading its inbox.</summary>
    public const string Ping = "ping";

    /// <summary>Drops one item (or part of a stack) he carries on the ground where he stands.</summary>
    public const string Drop = "drop";

    /// <summary>Adds buff round credits to a character's count in his ledger, as a Platinum Scarab given does.</summary>
    public const string Credit = "credit";

    /// <summary>Gives one item (or part of a stack) he carries to a character in his view.</summary>
    public const string Give = "give";

    /// <summary>Every kind, in the order the help lists them.</summary>
    public static IReadOnlyList<string> All { get; } = [Ping, Drop, Credit, Give];

    /// <summary>True for a kind that acts on his pack: it waits until he has no cast, round or bank give in hand.</summary>
    /// <param name="kind">The kind.</param>
    public static bool Acts(string kind) => kind is Drop or Give;
}

/// <summary>An order's states as its report names them.</summary>
public static class BotOrderStates
{
    /// <summary>Taken and not ended: waiting for him to be free, or acting.</summary>
    public const string Running = "running";

    /// <summary>Ended as asked; its evidence says what changed.</summary>
    public const string Done = "done";

    /// <summary>Tried and not done: the check after the act did not see it happen.</summary>
    public const string Failed = "failed";

    /// <summary>Not tried: its name says why.</summary>
    public const string Refused = "refused";

    /// <summary>Not started before its take-by.</summary>
    public const string Expired = "expired";
}

/// <summary>
/// One order to Koji, as read from his inbox (docs/bot-orders.md section 2). The item is an object id from his inventory picture, never a name, so an order names exactly one thing.
/// </summary>
/// <param name="Id">The order's id (the file's name names it too).</param>
/// <param name="Kind">One of <see cref="BotOrderKinds.All"/>.</param>
/// <param name="By">Who sent it: the MCP server's role token, <see cref="BotOrders.OwnerToken"/>.</param>
/// <param name="Why">Why, for his log.</param>
/// <param name="IssuedUtc">When it was written.</param>
/// <param name="ExpiresSeconds">How long after <see cref="IssuedUtc"/> it may start.</param>
/// <param name="Guard">The character it was written for (his object id from the picture); null on a ping only.</param>
/// <param name="DryRun">Every check, no act.</param>
/// <param name="Item">The item (<see cref="BotOrderKinds.Drop"/>, <see cref="BotOrderKinds.Give"/>), else 0.</param>
/// <param name="Count">How many of a stack (drop, give: null is the whole stack); the credits to add (credit).</param>
/// <param name="Character">The character's name (credit, give), else null.</param>
/// <param name="CharacterGuid">The character's object id when the order names one to tell two of one name apart, else null.</param>
/// <param name="Force">Drop only: the drop may take what he wears or a banked piece (each refused by name without it, so a slip never loses one).</param>
public sealed record BotOrder(string Id, string Kind, string By, string Why, DateTimeOffset IssuedUtc, int ExpiresSeconds, uint? Guard, bool DryRun, uint Item, int? Count, string? Character, uint? CharacterGuid, bool Force = false)
{
    /// <summary>The last moment it may start.</summary>
    public DateTimeOffset TakeBy => IssuedUtc.AddSeconds(ExpiresSeconds);
}

/// <summary>What <see cref="BotOrders.Parse"/> read: the order, or the refusal's name and words.</summary>
/// <param name="Order">The order; null when refused.</param>
/// <param name="Refusal">The refusal's name; null when read.</param>
/// <param name="Detail">The refusal in words.</param>
/// <param name="Kind">The kind when it could be read.</param>
public readonly record struct BotOrderParse(BotOrder? Order, string? Refusal, string Detail, string? Kind);

/// <summary>One report in his outbox (<c>outbox/&lt;id&gt;.json</c>), rewritten at each change of state.</summary>
/// <param name="Id">The order's id.</param>
/// <param name="Kind">The order's kind, or empty when it could not be read.</param>
/// <param name="State">One of <see cref="BotOrderStates"/>.</param>
/// <param name="Name">The state's name: why it ended, or what it waits on (<c>waiting</c>, <c>acting</c>).</param>
/// <param name="Detail">The same in words.</param>
/// <param name="AtUtc">When the report was written.</param>
/// <param name="Evidence">What the check read: names to whole numbers, text or true/false.</param>
public sealed record BotOrderReport(string Id, string Kind, string State, string Name, string Detail, DateTimeOffset AtUtc, IReadOnlyList<KeyValuePair<string, object>>? Evidence = null)
{
    /// <summary>True when the order has ended.</summary>
    public bool Final => State != BotOrderStates.Running;

    /// <summary>The report's text.</summary>
    public string ToJson() => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        w.WriteNumber("v", BotOrders.Version);
        w.WriteString("id", Id);
        w.WriteString("kind", Kind);
        w.WriteString("state", State);
        w.WriteString("name", Name);
        w.WriteString("detail", Detail);
        w.WriteString("at_utc", SteerJson.Utc(AtUtc));
        w.WriteStartObject("evidence");
        foreach (var (key, value) in Evidence ?? [])
        {
            switch (value)
            {
                case bool b:
                    w.WriteBoolean(key, b);
                    break;
                case int i:
                    w.WriteNumber(key, i);
                    break;
                case long l:
                    w.WriteNumber(key, l);
                    break;
                case uint u:
                    w.WriteString(key, SteerJson.Guid(u)); // an object id
                    break;
                default:
                    w.WriteString(key, Convert.ToString(value, CultureInfo.InvariantCulture));
                    break;
            }
        }

        w.WriteEndObject();
        w.WriteEndObject();
    });

    /// <summary>True when a report's text says its order had not ended; a torn or malformed report says nothing.</summary>
    /// <param name="json">The report's text.</param>
    /// <param name="kind">The kind it names, or empty.</param>
    public static bool IsRunning(string json, out string kind)
    {
        kind = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("state", out var s) || s.ValueKind != JsonValueKind.String || s.GetString() != BotOrderStates.Running)
            {
                return false;
            }

            kind = root.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? string.Empty : string.Empty;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>
/// The reader of Koji's orders (docs/bot-orders.md section 2). An order file is one JSON object: <c>v</c> 1, <c>id</c> (the steer desk's id rule, <see cref="SteerOrder.IsId"/>), <c>kind</c>, <c>by</c>,
/// <c>why</c>, <c>issued_utc</c>, <c>expires_s</c> (<see cref="MinExpiresSeconds"/> to <see cref="MaxExpiresSeconds"/>), <c>dry_run</c>, <c>guard.character_guid</c> (every kind but ping) and <c>args</c>. Every
/// field is checked by name, and anything it does not know is refused by name (a typo never runs as something else).
/// </summary>
public static class BotOrders
{
    /// <summary>The order and report format.</summary>
    public const int Version = 1;

    /// <summary>The one writer token the desk obeys: only the owner's MCP role orders him (it lists the order tool to no other role).</summary>
    public const string OwnerToken = "owner";

    /// <summary>The shortest take-by.</summary>
    public const int MinExpiresSeconds = 5;

    /// <summary>The longest take-by: an order waits at most this long for him to be free.</summary>
    public const int MaxExpiresSeconds = 600;

    /// <summary>The most credits one order adds (a typo of an extra digit stops here; a larger gift is several orders, each in his log).</summary>
    public const int MaxCredits = 100;

    private static readonly string[] OrderFields = ["v", "id", "kind", "by", "why", "issued_utc", "expires_s", "dry_run", "guard", "args"];
    private static readonly string[] NoArgs = [];
    private static readonly string[] DropArgs = ["item", "count", "force"];
    private static readonly string[] CreditArgs = ["character", "guid", "count"];
    private static readonly string[] GiveArgs = ["item", "character", "guid", "count"];

    /// <summary>The arguments each kind takes.</summary>
    /// <param name="kind">The kind.</param>
    public static IReadOnlyList<string> ArgsOf(string kind) => kind switch
    {
        BotOrderKinds.Drop => DropArgs,
        BotOrderKinds.Credit => CreditArgs,
        BotOrderKinds.Give => GiveArgs,
        _ => NoArgs,
    };

    /// <summary>Reads one order file.</summary>
    /// <param name="utf8">The file's bytes.</param>
    public static BotOrderParse Parse(byte[] utf8)
    {
        ArgumentNullException.ThrowIfNull(utf8);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(utf8);
        }
        catch (JsonException e)
        {
            return Refused("bad-json", "not JSON: " + e.Message, null);
        }

        using (doc)
        {
            return Read(doc.RootElement);
        }
    }

    private static BotOrderParse Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Refused("bad-json", "the order is not an object", null);
        }

        var kind = Text(root, "kind");
        foreach (var p in root.EnumerateObject())
        {
            if (!OrderFields.Contains(p.Name, StringComparer.Ordinal))
            {
                return Refused("unknown-field", $"'{p.Name}' is not an order field (the fields are {string.Join(", ", OrderFields)})", kind);
            }
        }

        if (!root.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != Version)
        {
            return Refused("bad-version", $"v must be {Version}", kind);
        }

        var id = Text(root, "id");
        if (!SteerOrder.IsId(id))
        {
            return Refused("bad-id", "the id must be 1 to 64 letters, digits, dots, dashes or underscores", kind);
        }

        if (kind is null || !BotOrderKinds.All.Contains(kind, StringComparer.Ordinal))
        {
            return Refused("unknown-kind", $"'{kind}' is not one of Koji's order kinds ({string.Join(", ", BotOrderKinds.All)})", kind);
        }

        var by = Text(root, "by");
        if (by != OwnerToken)
        {
            return Refused("not-owner", $"by is '{by}': Koji takes orders from the owner's MCP role only", kind);
        }

        if (Text(root, "issued_utc") is not { } issuedText
            || !DateTimeOffset.TryParse(issuedText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var issued))
        {
            return Refused("bad-time", "issued_utc must be a UTC time, 2026-11-22T13:00:00.000Z", kind);
        }

        if (!root.TryGetProperty("expires_s", out var e) || e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out var expires) || expires is < MinExpiresSeconds or > MaxExpiresSeconds)
        {
            return Refused("bad-expiry", $"expires_s must be {MinExpiresSeconds} to {MaxExpiresSeconds} seconds", kind);
        }

        var dry = false;
        if (root.TryGetProperty("dry_run", out var d))
        {
            if (d.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return Refused("bad-args", "dry_run must be true or false", kind);
            }

            dry = d.GetBoolean();
        }

        uint? guard = null;
        if (root.TryGetProperty("guard", out var g))
        {
            if (g.ValueKind != JsonValueKind.Object || Text(g, "character_guid") is not { } guardText || !TryGuid(guardText, out var guardGuid))
            {
                return Refused("bad-guard", "guard.character_guid must be his object id in hex, 0x5000010C", kind);
            }

            foreach (var p in g.EnumerateObject())
            {
                if (p.Name != "character_guid")
                {
                    return Refused("bad-guard", $"guard.{p.Name} is not a guard field (the one field is character_guid)", kind);
                }
            }

            guard = guardGuid;
        }
        else if (kind != BotOrderKinds.Ping)
        {
            return Refused("bad-guard", "guard.character_guid is required on every order except ping", kind);
        }

        var args = root.TryGetProperty("args", out var a) ? a : default;
        if (args.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Object))
        {
            return Refused("bad-args", "args must be an object", kind);
        }

        var allowed = ArgsOf(kind);
        if (args.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in args.EnumerateObject())
            {
                if (!allowed.Contains(p.Name, StringComparer.Ordinal))
                {
                    return Refused("bad-args", $"'{p.Name}' is not an argument of {kind} (it takes {(allowed.Count == 0 ? "none" : string.Join(", ", allowed))})", kind);
                }
            }
        }

        uint item = 0;
        int? count = null;
        string? character = null;
        uint? characterGuid = null;
        if (allowed.Contains("item"))
        {
            if (Text(args, "item") is not { } itemText || !TryGuid(itemText, out item) || item == 0)
            {
                return Refused("bad-args", "item must be the object id of something he carries, in hex as the inventory names it (0x8000A1B2)", kind);
            }
        }

        if (allowed.Contains("character"))
        {
            character = Text(args, "character")?.Trim();
            if (string.IsNullOrEmpty(character) || character.Length > 64)
            {
                return Refused("bad-args", "character must be a character's name, 1 to 64 characters", kind);
            }

            if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("guid", out var gp))
            {
                if (gp.ValueKind != JsonValueKind.String || !TryGuid(gp.GetString()!, out var cg) || cg == 0)
                {
                    return Refused("bad-args", "guid must be the character's object id in hex, 0x50000A12", kind);
                }

                characterGuid = cg;
            }
        }

        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("count", out var c))
        {
            if (c.ValueKind != JsonValueKind.Number || !c.TryGetInt32(out var n) || n < 1)
            {
                return Refused("bad-args", "count must be a whole number of 1 or more", kind);
            }

            count = n;
        }

        var force = false;
        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("force", out var f))
        {
            if (f.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return Refused("bad-args", "force must be true or false", kind);
            }

            force = f.GetBoolean();
        }

        if (kind == BotOrderKinds.Credit)
        {
            if (count is not { } credits)
            {
                return Refused("bad-args", $"count is required: the credits to add, 1 to {MaxCredits}", kind);
            }

            if (credits > MaxCredits)
            {
                return Refused("bad-args", string.Create(CultureInfo.InvariantCulture, $"count {credits} is over {MaxCredits} credits an order (send several orders for more; each is in his log)"), kind);
            }
        }

        var why = SteerEnvelope.CleanWhy(Text(root, "why"));
        if (why.Length == 0 && kind != BotOrderKinds.Ping)
        {
            return Refused("bad-args", "why is required: a few words for his log", kind);
        }

        return new BotOrderParse(new BotOrder(id!, kind, by, why, issued, expires, guard, dry, item, count, character, characterGuid, force), null, string.Empty, kind);
    }

    /// <summary>Reads an object id written <c>0x</c> and up to eight hex digits.</summary>
    /// <param name="text">The text.</param>
    /// <param name="guid">The id.</param>
    public static bool TryGuid(string text, out uint guid)
    {
        guid = 0;
        return text is { Length: > 2 and <= 10 } && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out guid);
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static BotOrderParse Refused(string name, string detail, string? kind) => new(null, name, detail, kind);
}
