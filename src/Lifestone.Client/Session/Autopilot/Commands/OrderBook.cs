using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Session.Autopilot.Commands;

/// <summary>
/// One entry of the order book (M7 slice S4, docs/instructions.md section 5): a live entry (the active one, or one of the queue), or an ended item of a group with a live member (so a restarted desk reports the whole group). Its line is
/// the one the runner took, re-read through the runner's own checks at load; no scenario order is saved (the runner builds one at its take).
/// </summary>
/// <param name="Id">Its id (<see cref="CommandEntry.Id"/>).</param>
/// <param name="Number">Its number in the session that wrote it (the next session numbers past it).</param>
/// <param name="Line">The command line, as the runner took it (<see cref="CommandEntry.Text"/>).</param>
/// <param name="Command">The chat command's name (<see cref="CommandSpec.Name"/>), or null when the line named none.</param>
/// <param name="Kind">The kind its desk report names (<see cref="CommandEntry.Kind"/>), or null.</param>
/// <param name="Source"><c>chat</c> or <c>desk</c>.</param>
/// <param name="Person">True for a person's line.</param>
/// <param name="By">Who wrote it.</param>
/// <param name="Group">Its instruction group, or null.</param>
/// <param name="Item">Its place in its group, from 1; 0 for a lone entry.</param>
/// <param name="OnFail">What a failure does to the rest of its group.</param>
/// <param name="After">The id it waits for, or null.</param>
/// <param name="Intent">Its dedupe key, or null (re-derived from the line at load).</param>
/// <param name="AcceptedUtc">When it joined the queue.</param>
/// <param name="StartedUtc">When it was last asked of the dial.</param>
/// <param name="LifeUtc">When it ends <c>expired</c> if it is still queued or held.</param>
/// <param name="State">Where it stood.</param>
/// <param name="Name">Its outcome's token.</param>
/// <param name="Attempts">How many times it was asked of the dial.</param>
/// <param name="Cuts">How many times it was cut while taken.</param>
/// <param name="Lease">A hunt's saved progress (the item's <c>lease</c> object), or null; the ground and the end are the item's line.</param>
/// <param name="ClaimsMade">True once its pins and keeps were claimed (<c>claims_made</c>, written only when true): a resume never claims them again.</param>
public sealed record OrderBookItem(string Id, int Number, string Line, string? Command, string? Kind, string Source, bool Person, string By, string? Group, int Item,
    string OnFail, string? After, string? Intent, DateTimeOffset? AcceptedUtc, DateTimeOffset? StartedUtc, DateTimeOffset? LifeUtc, CommandEntryState State, string Name, int Attempts, int Cuts, LeaseProgress? Lease = null,
    bool ClaimsMade = false);

/// <summary>
/// The character's order book (M7 slice S4, docs/instructions.md section 5): the runner's queue as JSON, written on change (at most once a <see cref="InstructionLimits.BookCoalesce"/>) and read at the runner's construction, so a restart
/// resumes it. The client does no file I/O: the text goes through <see cref="IAutopilotCheckpointStore"/>, the host's file. The field names are snake_case, as the steer files are; times are <see cref="SteerJson.Utc"/>; the guid is hex
/// (<c>0x50000A12</c>) and null before the first login. A field this build does not know is ignored, so later slices add fields inside schema 1.
/// </summary>
/// <param name="Schema">The schema (<see cref="CurrentSchema"/>).</param>
/// <param name="Character">The character's name: a book of another name is set aside.</param>
/// <param name="CharacterGuid">The character's guid when it was written; 0 before the first login (it binds at the first non-zero guid).</param>
/// <param name="Boot">The boot of the process that wrote it (epoch milliseconds).</param>
/// <param name="WrittenUtc">When it was written (the session's UTC).</param>
/// <param name="NextNumber">The writer's last entry number: the next session numbers past it, so a chat id never repeats.</param>
/// <param name="QueueVersion">The writer's <see cref="CommandRunner.QueueVersion"/>: the next session's starts past it.</param>
/// <param name="EditVersion">The writer's <see cref="CommandRunner.MembershipVersion"/>: the next session's starts past it, so a pre-restart <c>expect_version</c> never matches.</param>
/// <param name="Items">The active entry first, then the queue in order, then the ended items of any group with a live member.</param>
/// <param name="History">The ended entries, newest last (<see cref="CommandRunner.History"/>).</param>
/// <param name="Policy">
/// The pins and keeps (<see cref="OrderPolicy.Snapshot"/>), or null for none: the top-level <c>policy</c> object, written after <c>edit_version</c> only when not empty, so a book with none reads as an earlier build wrote it. Read strictly
/// (docs/instructions.md section 4, "Pins and keeps"): a malformed one sets the whole book aside, as any field does.
/// </param>
public sealed record OrderBookData(int Schema, string Character, uint CharacterGuid, long Boot, DateTimeOffset WrittenUtc, int NextNumber, long QueueVersion, long EditVersion,
    IReadOnlyList<OrderBookItem> Items, IReadOnlyList<CommandHistoryEntry> History, OrderPolicyData? Policy = null)
{
    /// <summary>The schema this build writes and reads.</summary>
    public const int CurrentSchema = 1;

    /// <summary>The most live items a book can hold: the active entry and a full queue (<see cref="InstructionLimits.QueueCap"/>). More is a book this runner never wrote.</summary>
    public const int MaxLiveItems = InstructionLimits.QueueCap + 1;

    private const string NotePrefix = "order book: ";

    private static readonly Dictionary<string, CommandEntryState> States = Enum.GetValues<CommandEntryState>().ToDictionary(StateName, s => s, StringComparer.Ordinal);

    /// <summary>The book as JSON (one line).</summary>
    public string ToJson() => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        w.WriteNumber("schema", Schema);
        w.WriteString("character", Character);
        if (CharacterGuid == 0)
        {
            w.WriteNull("character_guid");
        }
        else
        {
            w.WriteString("character_guid", SteerJson.Guid(CharacterGuid));
        }

        w.WriteNumber("boot", Boot);
        w.WriteString("written_utc", SteerJson.Utc(WrittenUtc));
        w.WriteNumber("next_number", NextNumber);
        w.WriteNumber("queue_version", QueueVersion);
        w.WriteNumber("edit_version", EditVersion);
        if (Policy is { } policy && (policy.Pins.Count > 0 || policy.Keeps.Count > 0 || policy.Discards.Count > 0))
        {
            WritePolicy(w, policy);
        }

        w.WriteStartArray("items");
        foreach (var item in Items)
        {
            w.WriteStartObject();
            w.WriteString("id", item.Id);
            w.WriteNumber("number", item.Number);
            w.WriteString("line", item.Line);
            w.WriteString("command", item.Command);
            w.WriteString("kind", item.Kind);
            w.WriteString("source", item.Source);
            w.WriteBoolean("person", item.Person);
            w.WriteString("by", item.By);
            w.WriteString("group", item.Group);
            w.WriteNumber("item", item.Item);
            w.WriteString("on_fail", item.OnFail);
            w.WriteString("after", item.After);
            w.WriteString("intent", item.Intent);
            Time(w, "accepted_utc", item.AcceptedUtc);
            Time(w, "started_utc", item.StartedUtc);
            Time(w, "life_utc", item.LifeUtc);
            w.WriteString("state", StateName(item.State));
            w.WriteString("name", item.Name);
            w.WriteNumber("attempts", item.Attempts);
            w.WriteNumber("cuts", item.Cuts);
            if (item.ClaimsMade)
            {
                w.WriteBoolean("claims_made", true); // only when made: a book with none reads as an earlier build wrote it
            }

            if (item.Lease is { } lease)
            {
                w.WriteStartObject("lease"); // only a hunt's: a book with none reads as an earlier build wrote it
                w.WriteNumber("kills", lease.Kills);
                w.WriteNumber("fight_s", lease.FightSeconds);
                Time(w, "first_kill_utc", lease.FirstKillUtc);
                Time(w, "armed_utc", lease.ArmedUtc);
                w.WriteString("end_asked", lease.EndAsked);
                if (lease.TapersLow is { } low)
                {
                    w.WriteNumber("tapers_low", low); // only a tapers hunt's end read: a book with none reads as an earlier build wrote it
                }

                if (lease.TriesFailed is { } failed)
                {
                    w.WriteNumber("tries_failed", failed); // only once a try failed: a book with none reads as an earlier build wrote it
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("history");
        foreach (var ended in History)
        {
            w.WriteStartObject();
            w.WriteString("id", ended.Id);
            w.WriteString("kind", ended.Kind);
            w.WriteString("group", ended.Group);
            w.WriteString("by", ended.By);
            w.WriteString("state", StateName(ended.State));
            w.WriteString("name", ended.Name);
            w.WriteString("ended_utc", SteerJson.Utc(ended.EndedUtc));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    });

    /// <summary>
    /// Reads <paramref name="json"/> for <paramref name="character"/>, in the checkpoint's guard order (<see cref="AutopilotCheckpoint.Parse"/>): the book, or null with <paramref name="why"/> naming what is wrong (<c>unreadable: no schema
    /// version</c>, <c>newer schema N</c>, <c>foreign character</c>, <c>unreadable: &lt;what&gt;</c> for a bad item, <c>torn: &lt;first line&gt;</c>). The guid is not judged here: the runner checks it once the dial reads one.
    /// </summary>
    /// <param name="json">The file's text.</param>
    /// <param name="character">The character this run plays (compared ignoring case, as the checkpoint compares it).</param>
    /// <param name="why">The reason it was refused, else null.</param>
    public static OrderBookData? Parse(string json, string character, out string? why)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(character);
        why = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version < 1)
            {
                why = "unreadable: no schema version";
                return null;
            }

            if (version > CurrentSchema)
            {
                why = string.Create(CultureInfo.InvariantCulture, $"newer schema {version} (this build reads {CurrentSchema})");
                return null;
            }

            var read = new Reader();
            var name = read.Text(root, "character", required: true);
            if (read.Fault is null && !string.Equals(name, character, StringComparison.OrdinalIgnoreCase))
            {
                why = "foreign character (the file is another character's)";
                return null;
            }

            var guid = read.Guid(root, "character_guid");
            var boot = read.Long(root, "boot");
            var written = read.Time(root, "written_utc") ?? DateTimeOffset.UnixEpoch;
            var next = (int)read.Long(root, "next_number");
            var queueVersion = read.Long(root, "queue_version");
            var editVersion = read.Long(root, "edit_version");
            var policy = read.Policy(root);
            var items = read.Items(root);
            var history = read.History(root);
            if (read.Fault is { } fault)
            {
                why = "unreadable: " + fault;
                return null;
            }

            return new OrderBookData(version, name!, guid, boot, written, next, queueVersion, editVersion, items, history, policy);
        }
        catch (JsonException e)
        {
            why = "torn: " + e.Message.Split('\n')[0].Trim();
            return null;
        }
    }

    /// <summary>
    /// Reads the store as the checkpoint's <see cref="AutopilotCheckpoint.Load"/> does: the book of <paramref name="character"/>, or null (no file, or a file set aside: the store moves a refused one aside and never deletes it).
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="character">The character this run plays.</param>
    /// <param name="note">One phrase for the log, the chat and the desk (<c>order book: read: ...</c>, <c>order book: set aside: &lt;why&gt;; moved to &lt;where&gt;</c>), or null when there was no file.</param>
    /// <param name="warn">True when the note is a warning (a file was set aside or could not be read).</param>
    public static OrderBookData? Load(IAutopilotCheckpointStore store, string character, out string? note, out bool warn) => Load(store, character, out note, out warn, out _);

    /// <summary>
    /// <see cref="Load(IAutopilotCheckpointStore, string, out string?, out bool)"/>, and whether a refused file could not be moved aside (M7 slice S4, the review): then the file is still there, and the caller must not write over it
    /// until it is moved (or gone).
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="character">The character this run plays.</param>
    /// <param name="note">As the four-argument form's.</param>
    /// <param name="warn">As the four-argument form's.</param>
    /// <param name="stuck">True when the file was refused and its move aside failed (the note says so).</param>
    public static OrderBookData? Load(IAutopilotCheckpointStore store, string character, out string? note, out bool warn, out bool stuck)
    {
        ArgumentNullException.ThrowIfNull(store);
        note = null;
        warn = false;
        stuck = false;
        string? text;
        try
        {
            text = store.Read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            note = NotePrefix + "set aside: unreadable: " + e.Message;
            warn = true;
            return SetAside(store, ref note, out stuck);
        }

        if (text is null)
        {
            return null;
        }

        var book = Parse(text, character, out var why);
        if (book is null)
        {
            note = NotePrefix + "set aside: " + why;
            warn = true;
            return SetAside(store, ref note, out stuck);
        }

        var live = book.Items.Count(i => IsLive(i.State));
        note = string.Create(CultureInfo.InvariantCulture, $"{NotePrefix}read: {live} item(s), {book.History.Count} ended (written {SteerJson.Utc(book.WrittenUtc)} by boot {book.Boot}); each waits held:resume for her start checks, then reads the world first");
        return book;
    }

    /// <summary>True for a state that is not final (queued, held, waiting, running).</summary>
    /// <param name="state">The state.</param>
    public static bool IsLive(CommandEntryState state) => state is CommandEntryState.Queued or CommandEntryState.Waiting or CommandEntryState.Running;

    private static string StateName(CommandEntryState state) => state.ToString().ToLowerInvariant();

    private static void Time(Utf8JsonWriter w, string name, DateTimeOffset? at)
    {
        if (at is { } t)
        {
            w.WriteString(name, SteerJson.Utc(t));
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void WritePolicy(Utf8JsonWriter w, OrderPolicyData policy)
    {
        w.WriteStartObject("policy");
        w.WriteStartArray("pins");
        foreach (var pin in policy.Pins)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(pin.Guid));
            w.WriteStartArray("by");
            foreach (var claim in pin.Claims)
            {
                if (claim.Until.Kind == PinUntilKind.Forever)
                {
                    w.WriteStringValue(claim.Id); // a bare id, so a book of forever pins reads as an earlier build wrote it
                    continue;
                }

                w.WriteStartObject();
                w.WriteString("id", claim.Id);
                w.WriteStartObject("until");
                if (claim.Until.Kind == PinUntilKind.Level)
                {
                    w.WriteNumber("level", claim.Until.Level);
                }
                else
                {
                    w.WriteString("utc", SteerJson.Utc(claim.Until.Utc));
                }

                w.WriteEndObject();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteString("utc", SteerJson.Utc(pin.Utc));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("keeps");
        foreach (var keep in policy.Keeps)
        {
            w.WriteStartObject();
            w.WriteNumber("wcid", keep.Wcid);
            w.WriteNumber("have", keep.Have);
            w.WriteStartArray("by");
            foreach (var by in keep.By)
            {
                w.WriteStringValue(by);
            }

            w.WriteEndArray();
            w.WriteString("utc", SteerJson.Utc(keep.Utc));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        if (policy.Discards.Count > 0)
        {
            w.WriteStartArray("discards"); // only while one stands, so a book with none reads as an earlier build wrote it
            foreach (var discard in policy.Discards)
            {
                w.WriteStartObject();
                w.WriteString("guid", SteerJson.Guid(discard.Guid));
                w.WriteString("name", discard.Name);
                w.WriteStartArray("by");
                foreach (var by in discard.By)
                {
                    w.WriteStringValue(by);
                }

                w.WriteEndArray();
                w.WriteString("utc", SteerJson.Utc(discard.Utc));
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    private static OrderBookData? SetAside(IAutopilotCheckpointStore store, ref string? note, out bool stuck)
    {
        stuck = false;
        try
        {
            note += "; moved to " + store.SetAside();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            note += "; it could not be moved aside: " + e.Message;
            stuck = true; // the file is still there: never written over before it is moved (the runner's stuck state)
        }

        return null;
    }

    /// <summary>Reads the book's fields, keeping the first fault (<see cref="Fault"/>); every read after a fault answers a default.</summary>
    private sealed class Reader
    {
        private string _where = string.Empty;

        public string? Fault { get; private set; }

        public string? Text(JsonElement o, string name, bool required = false)
        {
            if (Fault is not null)
            {
                return null;
            }

            if (!o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
            {
                if (required)
                {
                    Fail("no " + name);
                }

                return null;
            }

            if (v.ValueKind != JsonValueKind.String)
            {
                Fail(name + " is not a string");
                return null;
            }

            return v.GetString();
        }

        public long Long(JsonElement o, string name)
        {
            if (Fault is not null || !o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
            {
                return 0;
            }

            if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out var value) || value < 0)
            {
                Fail(name + " is not a whole number from 0");
                return 0;
            }

            return value;
        }

        public int Int(JsonElement o, string name) => (int)Math.Min(int.MaxValue, Long(o, name));

        public bool Bool(JsonElement o, string name)
        {
            if (Fault is not null || !o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
            {
                return false;
            }

            if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                Fail(name + " is not true or false");
                return false;
            }

            return v.GetBoolean();
        }

        public DateTimeOffset? Time(JsonElement o, string name)
        {
            if (Text(o, name) is not { } text)
            {
                return null;
            }

            if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at))
            {
                Fail($"{name} '{text}' is no time");
                return null;
            }

            return at;
        }

        public uint Guid(JsonElement o, string name)
        {
            if (Text(o, name) is not { } text)
            {
                return 0;
            }

            if (!text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || !uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var guid))
            {
                Fail($"{name} '{text}' is not a hex guid (0x50000A12)");
                return 0;
            }

            return guid;
        }

        public CommandEntryState State(JsonElement o)
        {
            if (Text(o, "state", required: true) is not { } text)
            {
                return CommandEntryState.Queued;
            }

            if (!States.TryGetValue(text, out var state))
            {
                Fail($"state '{text}' is no entry state");
            }

            return state;
        }

        public IReadOnlyList<OrderBookItem> Items(JsonElement root)
        {
            if (Array(root, "items") is not { } array)
            {
                return [];
            }

            var items = new List<OrderBookItem>(array.GetArrayLength());
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var n = 0;
            foreach (var o in array.EnumerateArray())
            {
                _where = string.Create(CultureInfo.InvariantCulture, $"item {++n}: ");
                if (o.ValueKind != JsonValueKind.Object)
                {
                    Fail("not an object");
                    break;
                }

                var id = Text(o, "id", required: true);
                var line = Text(o, "line", required: true);
                var source = Text(o, "source", required: true);
                var by = Text(o, "by", required: true);
                var state = State(o);
                var name = Text(o, "name", required: true);
                var onFail = Text(o, "on_fail") ?? CommandRunner.OnFailStopGroup;
                if (Fault is null && onFail is not (CommandRunner.OnFailStopGroup or CommandRunner.OnFailNext))
                {
                    Fail($"on_fail '{onFail}' is neither {CommandRunner.OnFailStopGroup} nor {CommandRunner.OnFailNext}");
                }

                var item = new OrderBookItem(
                    id ?? string.Empty,
                    Int(o, "number"),
                    line ?? string.Empty,
                    Text(o, "command"),
                    Text(o, "kind"),
                    source ?? string.Empty,
                    Bool(o, "person"),
                    by ?? string.Empty,
                    Text(o, "group"),
                    Int(o, "item"),
                    onFail,
                    Text(o, "after"),
                    Text(o, "intent"),
                    Time(o, "accepted_utc"),
                    Time(o, "started_utc"),
                    Time(o, "life_utc"),
                    state,
                    name ?? string.Empty,
                    Int(o, "attempts"),
                    Int(o, "cuts"),
                    Lease(o),
                    Bool(o, "claims_made"));
                if (Fault is null && !ids.Add(item.Id))
                {
                    Fail($"the id {item.Id} is twice in the book");
                }

                if (Fault is not null)
                {
                    break;
                }

                items.Add(item);
            }

            _where = string.Empty;
            var live = items.Count(i => IsLive(i.State));
            if (Fault is null && live > MaxLiveItems)
            {
                Fail(string.Create(CultureInfo.InvariantCulture, $"{live} live items: the queue holds at most {InstructionLimits.QueueCap} and one active"));
            }

            return items;
        }

        /// <summary>A hunt's saved progress (the item's <c>lease</c> object), or null when the item has none.</summary>
        public LeaseProgress? Lease(JsonElement item)
        {
            if (Fault is not null || !item.TryGetProperty("lease", out var lease) || lease.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (lease.ValueKind != JsonValueKind.Object)
            {
                Fail("lease is not an object");
                return null;
            }

            var progress = new LeaseProgress(Int(lease, "kills"), Long(lease, "fight_s"), Time(lease, "first_kill_utc"), Time(lease, "armed_utc"), Text(lease, "end_asked"), lease.TryGetProperty("tapers_low", out var low) && low.ValueKind != JsonValueKind.Null ? Int(lease, "tapers_low") : null, lease.TryGetProperty("tries_failed", out var failed) && failed.ValueKind != JsonValueKind.Null ? Int(lease, "tries_failed") : null);
            return Fault is null ? progress : null;
        }

        /// <summary>
        /// The pins and keeps (the top-level <c>policy</c> object), or null when it is absent or holds none. Strict: an object that is not one, a guid that is not hex, a wcid or <c>have</c> that is not a whole number from 1, an
        /// empty <c>by</c>, a guid or wcid twice, or more than <see cref="InstructionLimits.PolicyCap"/> of either faults the book. A pin's <c>by</c> is a list of claimants, each a bare id (forever, as a book written before pin
        /// lifetimes holds) or an id with its <c>until</c> (<see cref="PinClaimants"/>); a single id, as a book written before pins had claimants holds, reads as one claimant. A field it does not know (the policy's <c>default</c>, not built yet) is ignored.
        /// </summary>
        public OrderPolicyData? Policy(JsonElement root)
        {
            if (Fault is not null || !root.TryGetProperty("policy", out var policy) || policy.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (policy.ValueKind != JsonValueKind.Object)
            {
                Fail("policy is not an object");
                return null;
            }

            var pins = new List<PolicyPin>();
            var n = 0;
            foreach (var o in ListOf(policy, "pins"))
            {
                _where = string.Create(CultureInfo.InvariantCulture, $"policy pin {++n}: ");
                if (o.ValueKind != JsonValueKind.Object)
                {
                    Fail("not an object");
                    break;
                }

                var guid = Guid(o, "guid");
                List<PinClaimant> by = o.TryGetProperty("by", out var one) && one.ValueKind == JsonValueKind.String ? [Text(o, "by", required: true) ?? string.Empty] : PinClaimants(o);
                var utc = Time(o, "utc");
                if (Fault is null && (guid == 0 || by.Count == 0 || by[0].Id.Length == 0 || utc is null))
                {
                    Fail(guid == 0 ? "no guid" : by.Count == 0 || by[0].Id.Length == 0 ? "an empty by" : "no utc");
                }

                if (Fault is null && pins.Exists(p => p.Guid == guid))
                {
                    Fail(string.Create(CultureInfo.InvariantCulture, $"the guid 0x{guid:X8} is pinned twice"));
                }

                if (Fault is not null)
                {
                    break;
                }

                pins.Add(new PolicyPin(guid, by, utc!.Value));
            }

            var keeps = new List<PolicyKeep>();
            n = 0;
            foreach (var o in ListOf(policy, "keeps"))
            {
                _where = string.Create(CultureInfo.InvariantCulture, $"policy keep {++n}: ");
                if (o.ValueKind != JsonValueKind.Object)
                {
                    Fail("not an object");
                    break;
                }

                var wcid = FromOne(o, "wcid", uint.MaxValue);
                var have = FromOne(o, "have", int.MaxValue);
                var by = Claimants(o);
                var utc = Time(o, "utc");
                if (Fault is null && utc is null)
                {
                    Fail("no utc");
                }

                if (Fault is null && keeps.Exists(k => k.Wcid == wcid))
                {
                    Fail(string.Create(CultureInfo.InvariantCulture, $"the wcid {wcid} is kept twice"));
                }

                if (Fault is not null)
                {
                    break;
                }

                keeps.Add(new PolicyKeep((uint)wcid, (int)have, by, utc!.Value));
            }

            var discards = new List<PolicyDiscard>();
            n = 0;
            foreach (var o in ListOf(policy, "discards"))
            {
                _where = string.Create(CultureInfo.InvariantCulture, $"policy discard {++n}: ");
                if (o.ValueKind != JsonValueKind.Object)
                {
                    Fail("not an object");
                    break;
                }

                var guid = Guid(o, "guid");
                var name = Text(o, "name", required: true) ?? string.Empty;
                var by = Claimants(o);
                var utc = Time(o, "utc");
                if (Fault is null && (guid == 0 || utc is null))
                {
                    Fail(guid == 0 ? "no guid" : "no utc");
                }

                if (Fault is null && discards.Exists(d => d.Guid == guid))
                {
                    Fail(string.Create(CultureInfo.InvariantCulture, $"the guid 0x{guid:X8} is listed twice"));
                }

                if (Fault is not null)
                {
                    break;
                }

                discards.Add(new PolicyDiscard(guid, name, by, utc!.Value));
            }

            _where = string.Empty;
            if (Fault is null && (pins.Count > InstructionLimits.PolicyCap || keeps.Count > InstructionLimits.PolicyCap))
            {
                Fail(string.Create(CultureInfo.InvariantCulture, $"policy: {pins.Count} pin(s) and {keeps.Count} keep(s): each list holds at most {InstructionLimits.PolicyCap} (TODO(m7-policy-cap))"));
            }

            if (Fault is null && discards.Count > InstructionLimits.PolicyCap)
            {
                Fail(string.Create(CultureInfo.InvariantCulture, $"policy: {discards.Count} discard(s): the list holds at most {InstructionLimits.PolicyCap} (TODO(m7-policy-cap))"));
            }

            return Fault is null && (pins.Count > 0 || keeps.Count > 0 || discards.Count > 0) ? new OrderPolicyData(pins, keeps) { Discards = discards } : null;
        }

        /// <summary>The elements of the list <paramref name="name"/>, none when it is absent (a value that is not a list faults).</summary>
        private IEnumerable<JsonElement> ListOf(JsonElement o, string name) => Array(o, name) is { } list ? list.EnumerateArray() : Enumerable.Empty<JsonElement>();

        /// <summary>A required whole number from 1 to <paramref name="most"/>.</summary>
        private long FromOne(JsonElement o, string name, long most)
        {
            if (Fault is not null)
            {
                return 0;
            }

            if (!o.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out var value) || value < 1 || value > most)
            {
                Fail(name + " is not a whole number from 1");
                return 0;
            }

            return value;
        }

        /// <summary>A pin's or a keep's claimants: a list of one or more non-empty strings.</summary>
        private List<string> Claimants(JsonElement o)
        {
            var by = new List<string>();
            if (Fault is not null)
            {
                return by;
            }

            if (!o.TryGetProperty("by", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
            {
                Fail("by is not a list of one or more ids");
                return by;
            }

            foreach (var id in list.EnumerateArray())
            {
                if (id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 } text)
                {
                    Fail("by holds an id that is not a non-empty string");
                    return by;
                }

                by.Add(text);
            }

            return by;
        }

        /// <summary>
        /// A pin's claimants: a list of one or more, each a non-empty id (forever) or <c>{"id":"...","until":{"level":n}}</c> or <c>{"id":"...","until":{"utc":"..."}}</c>. Strict: an until that is not an object of one of
        /// those, a level not a whole number from 1, or a time that is no date faults.
        /// </summary>
        private List<PinClaimant> PinClaimants(JsonElement o)
        {
            var by = new List<PinClaimant>();
            if (Fault is not null)
            {
                return by;
            }

            if (!o.TryGetProperty("by", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
            {
                Fail("by is not a list of one or more ids");
                return by;
            }

            foreach (var claim in list.EnumerateArray())
            {
                if (claim.ValueKind == JsonValueKind.String && claim.GetString() is { Length: > 0 } bare)
                {
                    by.Add(bare);
                    continue;
                }

                if (claim.ValueKind != JsonValueKind.Object || Text(claim, "id", required: true) is not { Length: > 0 } id)
                {
                    Fail("by holds a claimant that is neither a non-empty id nor an object with one");
                    return by;
                }

                if (!claim.TryGetProperty("until", out var until) || until.ValueKind == JsonValueKind.Null)
                {
                    by.Add(id);
                    continue;
                }

                var level = until.ValueKind == JsonValueKind.Object && until.TryGetProperty("level", out var l) ? l : (JsonElement?)null;
                var hasUtc = until.ValueKind == JsonValueKind.Object && until.TryGetProperty("utc", out _);
                if (until.ValueKind != JsonValueKind.Object || (level is null) == !hasUtc)
                {
                    Fail($"by's {id}: until is not an object of one level or one utc");
                    return by;
                }

                if (level is { } n)
                {
                    if (n.ValueKind != JsonValueKind.Number || !n.TryGetInt32(out var at) || at < 1)
                    {
                        Fail($"by's {id}: until's level is not a whole number from 1");
                        return by;
                    }

                    by.Add(new PinClaimant(id, PinUntil.AtLevel(at)));
                    continue;
                }

                if (Time(until, "utc") is not { } utc)
                {
                    Fail($"by's {id}: until's utc is no time");
                    return by;
                }

                by.Add(new PinClaimant(id, PinUntil.At(utc)));
            }

            return by;
        }

        public IReadOnlyList<CommandHistoryEntry> History(JsonElement root)
        {
            if (Array(root, "history") is not { } array)
            {
                return [];
            }

            var rows = new List<CommandHistoryEntry>(array.GetArrayLength());
            var n = 0;
            foreach (var o in array.EnumerateArray())
            {
                _where = string.Create(CultureInfo.InvariantCulture, $"history row {++n}: ");
                if (o.ValueKind != JsonValueKind.Object)
                {
                    Fail("not an object");
                    break;
                }

                var row = new CommandHistoryEntry(Text(o, "id", required: true) ?? string.Empty, Text(o, "kind"), Text(o, "group"), Text(o, "by") ?? string.Empty, State(o), Text(o, "name", required: true) ?? string.Empty, Time(o, "ended_utc") ?? DateTimeOffset.UnixEpoch);
                if (Fault is not null)
                {
                    break;
                }

                rows.Add(row);
            }

            _where = string.Empty;
            return rows.Count > InstructionLimits.HistoryCap ? rows[^InstructionLimits.HistoryCap..] : rows; // the newest kept, as the runner keeps them
        }

        private JsonElement? Array(JsonElement root, string name)
        {
            if (Fault is not null || !root.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (v.ValueKind != JsonValueKind.Array)
            {
                Fail(name + " is not a list");
                return null;
            }

            return v;
        }

        private void Fail(string what) => Fault ??= _where + what;
    }
}
