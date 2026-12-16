using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Tests.Session.Autopilot.Commands;

/// <summary>
/// M7 slice S4 (docs/instructions.md section 5): the character's order book, its JSON and its guards. The guards follow the checkpoint's (<see cref="AutopilotCheckpoint.Parse"/>, <see cref="AutopilotCheckpoint.Load"/>): a torn or
/// unreadable file, a newer schema or another character's name is set aside and never deleted, and the book starts empty; a field a later slice adds is ignored.
/// </summary>
public sealed class OrderBookTests
{
    private const string Name = "BSD Mage";
    private static readonly DateTimeOffset At = new(2026, 11, 22, 14, 0, 0, TimeSpan.Zero);

    private static OrderBookItem Item(string id, CommandEntryState state, string name, int number, string line = "trip", string? group = null, int item = 0, int cuts = 0) =>
        new(id, number, line, line.Split(' ')[0], group is null ? "command" : "trip", "desk", false, "director", group, item, CommandRunner.OnFailStopGroup, null, line.Split(' ')[0], At, state == CommandEntryState.Running ? At.AddMinutes(1) : null, At.AddHours(6), state, name, state == CommandEntryState.Running ? 1 : 0, cuts);

    private static OrderBookData Book(uint guid = 0x50000A12) => new(
        OrderBookData.CurrentSchema,
        Name,
        guid,
        1_764_000_000_000,
        At.AddMinutes(2),
        17,
        42,
        9,
        [Item("d1.2", CommandEntryState.Running, "taken", 12, "rebuff", "d1", 2, cuts: 1), Item("c3", CommandEntryState.Queued, "held:not-running", 13), Item("d1.1", CommandEntryState.Done, "trip-done", 11, "trip", "d1", 1)],
        [new CommandHistoryEntry("d1.1", "trip", "d1", "director", CommandEntryState.Done, "trip-done", At.AddMinutes(1)), new CommandHistoryEntry("chat-4", "home", null, CommandRunner.PersonBy, CommandEntryState.Cancelled, "expired", At)]);

    [Fact]
    public void A_book_round_trips_its_items_history_versions_and_guid_in_snake_case()
    {
        var book = Book();
        var json = book.ToJson();

        var read = OrderBookData.Parse(json, "bsd mage", out var why); // the name is compared as the checkpoint compares it, ignoring case
        Assert.Null(why);
        Assert.NotNull(read);
        Assert.Equal((book.Schema, book.Character, book.CharacterGuid, book.Boot, book.WrittenUtc), (read.Schema, read.Character, read.CharacterGuid, read.Boot, read.WrittenUtc));
        Assert.Equal((book.NextNumber, book.QueueVersion, book.EditVersion), (read.NextNumber, read.QueueVersion, read.EditVersion));
        Assert.Equal(book.Items, read.Items);
        Assert.Equal(book.History, read.History);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("0x50000A12", root.GetProperty("character_guid").GetString()); // the guid as the envelope writes it
        Assert.Equal(SteerJson.Utc(At.AddMinutes(2)), root.GetProperty("written_utc").GetString());
        var first = root.GetProperty("items")[0];
        Assert.Equal(("d1.2", "running", "taken", "rebuff", "trip", "d1", 2), (first.GetProperty("id").GetString(), first.GetProperty("state").GetString(), first.GetProperty("name").GetString(), first.GetProperty("command").GetString(), first.GetProperty("kind").GetString(), first.GetProperty("group").GetString(), first.GetProperty("item").GetInt32()));
        Assert.Equal((1, 1, JsonValueKind.Null), (first.GetProperty("attempts").GetInt32(), first.GetProperty("cuts").GetInt32(), first.GetProperty("after").ValueKind));
        Assert.Equal(SteerJson.Utc(At.AddHours(6)), first.GetProperty("life_utc").GetString());
        var ended = root.GetProperty("history")[1];
        Assert.Equal(("chat-4", "home", JsonValueKind.Null, "cancelled", "expired"), (ended.GetProperty("id").GetString(), ended.GetProperty("kind").GetString(), ended.GetProperty("group").ValueKind, ended.GetProperty("state").GetString(), ended.GetProperty("name").GetString()));
    }

    [Fact]
    public void A_book_written_before_login_has_no_guid_and_reads_as_guid_0()
    {
        var json = Book(guid: 0).ToJson();
        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("character_guid").ValueKind);
        Assert.Equal(0u, OrderBookData.Parse(json, Name, out _)!.CharacterGuid);
    }

    [Theory]
    [InlineData("torn")]
    [InlineData("newer")]
    [InlineData("foreign")]
    [InlineData("unreadable")]
    public void A_torn_newer_foreign_or_unreadable_book_is_set_aside_never_deleted_and_none_is_read(string fault)
    {
        var good = Book().ToJson();
        var (text, why) = fault switch
        {
            "torn" => (good[..(good.Length / 2)], "torn: "),
            "newer" => (good.Replace("\"schema\":1", "\"schema\":2", StringComparison.Ordinal), "newer schema 2 (this build reads 1)"),
            "foreign" => (good.Replace(Name, "Someone Else", StringComparison.Ordinal), "foreign character (the file is another character's)"),
            _ => ("[1,2,3]", "unreadable: no schema version"),
        };
        var store = new MemoryCheckpointStore { Json = text };

        var book = OrderBookData.Load(store, Name, out var note, out var warn);

        Assert.Null(book);
        Assert.Equal([text], store.Aside); // moved aside, never deleted
        Assert.Null(store.Json);
        Assert.True(warn);
        Assert.StartsWith("order book: set aside: " + why, note, StringComparison.Ordinal);
        Assert.EndsWith("; moved to memory aside #1", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"id":"a","line":"trip","source":"desk","by":"d","state":"queued","name":"queued"},{"id":"a","line":"rebuff","source":"desk","by":"d","state":"queued","name":"queued"}""", "unreadable: item 2: the id a is twice in the book")]
    [InlineData("""{"id":"a","line":"trip","source":"desk","by":"d","state":"sleeping","name":"queued"}""", "unreadable: item 1: state 'sleeping' is no entry state")]
    [InlineData("""{"id":"a","source":"desk","by":"d","state":"queued","name":"queued"}""", "unreadable: item 1: no line")]
    [InlineData("""{"line":"trip","source":"desk","by":"d","state":"queued","name":"queued"}""", "unreadable: item 1: no id")]
    [InlineData("""{"id":"a","line":"trip","source":"desk","by":"d","state":"queued","name":"queued","life_utc":"soon"}""", "unreadable: item 1: life_utc 'soon' is no time")]
    public void A_book_with_a_bad_item_is_unreadable_by_name(string items, string why)
    {
        var text = """{"schema":1,"character":"BSD Mage","character_guid":null,"items":[""" + items + """],"history":[]}""";
        Assert.Null(OrderBookData.Parse(text, Name, out var refused));
        Assert.Equal(why, refused);
    }

    [Fact]
    public void A_book_with_more_live_items_than_the_queue_and_its_active_entry_hold_is_unreadable()
    {
        var live = Enumerable.Range(1, OrderBookData.MaxLiveItems + 1).Select(i => Item("c" + i.ToString(CultureInfo.InvariantCulture), CommandEntryState.Queued, "queued", i)).ToArray();
        var text = (Book() with { Items = live }).ToJson();
        Assert.Null(OrderBookData.Parse(text, Name, out var why));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"unreadable: {live.Length} live items: the queue holds at most {InstructionLimits.QueueCap} and one active"), why);
        Assert.Equal(InstructionLimits.QueueCap + 1, OrderBookData.MaxLiveItems);
        Assert.NotNull(OrderBookData.Parse((Book() with { Items = live[..^1] }).ToJson(), Name, out _));
    }

    [Fact]
    public void A_field_a_later_slice_adds_is_ignored_and_an_absent_optional_field_reads_as_none()
    {
        var text = """
            {"schema":1,"character":"BSD Mage","character_guid":"0x50000A12","boot":5,"policy":{"default":"ladder"},"lease":null,
             "items":[{"id":"g.1","line":"quest tusk-female","source":"desk","by":"director","state":"waiting","name":"waiting","args":{"key":"tusk-female"},"target":{"wcid":0}}],
             "history":[{"id":"x","state":"done","name":"trip-done","ended_utc":"2026-11-22T14:00:00.000Z","why":"later"}]}
            """;
        var book = OrderBookData.Parse(text, Name, out var why);
        Assert.Null(why);
        Assert.NotNull(book);
        var item = Assert.Single(book.Items);
        Assert.Equal(("g.1", "quest tusk-female", CommandEntryState.Waiting, "waiting"), (item.Id, item.Line, item.State, item.Name));
        Assert.Equal((0, null, null, 0, CommandRunner.OnFailStopGroup, null, null, 0, 0), (item.Number, item.Group, item.After, item.Item, item.OnFail, item.LifeUtc, item.AcceptedUtc, item.Attempts, item.Cuts));
        var ended = Assert.Single(book.History);
        Assert.Equal(new CommandHistoryEntry("x", null, null, string.Empty, CommandEntryState.Done, "trip-done", At), ended);
        Assert.Equal((0x50000A12u, 5L, 0, 0L, 0L), (book.CharacterGuid, book.Boot, book.NextNumber, book.QueueVersion, book.EditVersion));
        Assert.Null(book.Policy); // a policy with no pin and no keep (the default is not read here) is none
    }

    // ------------------------------------------------------------------------------------------------ the pins and keeps

    private static OrderPolicyData Policy() => new(
        [new PolicyPin(0x80000101, ["o1"], At), new PolicyPin(0x80000102, ["chat-3", "o4"], At.AddMinutes(1))],
        [new PolicyKeep(2434, 5, ["g.2", "o2"], At.AddMinutes(2))]);

    [Fact]
    public void The_pins_and_keeps_round_trip_after_the_edit_version_and_a_book_with_none_writes_no_policy()
    {
        var book = Book() with { Policy = Policy() };
        var json = book.ToJson();
        var read = OrderBookData.Parse(json, Name, out var why);
        Assert.Null(why);
        var policy = Assert.IsType<OrderPolicyData>(read!.Policy);
        Assert.Equal(book.Policy!.Pins.Select(p => (p.Guid, string.Join(",", p.By), p.Utc)), policy.Pins.Select(p => (p.Guid, string.Join(",", p.By), p.Utc)));
        var keep = Assert.Single(policy.Keeps);
        Assert.Equal((2434u, 5, "g.2,o2", At.AddMinutes(2)), (keep.Wcid, keep.Have, string.Join(",", keep.By), keep.Utc));
        Assert.Equal(book.Items, read.Items); // the rest as before

        using var document = JsonDocument.Parse(json);
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(names.IndexOf("edit_version") + 1, names.IndexOf("policy")); // top level, after edit_version
        var saved = document.RootElement.GetProperty("policy");
        Assert.Equal(("0x80000101", "o1", SteerJson.Utc(At)), (saved.GetProperty("pins")[0].GetProperty("guid").GetString(), saved.GetProperty("pins")[0].GetProperty("by")[0].GetString(), saved.GetProperty("pins")[0].GetProperty("utc").GetString()));
        Assert.Equal((2434, 5, "g.2"), (saved.GetProperty("keeps")[0].GetProperty("wcid").GetInt32(), saved.GetProperty("keeps")[0].GetProperty("have").GetInt32(), saved.GetProperty("keeps")[0].GetProperty("by")[0].GetString()));

        Assert.DoesNotContain("\"policy\"", Book().ToJson(), StringComparison.Ordinal); // none: the book reads as an earlier build wrote it
        Assert.DoesNotContain("\"policy\"", (Book() with { Policy = new OrderPolicyData([], []) }).ToJson(), StringComparison.Ordinal);
        Assert.Null(OrderBookData.Parse(Book().ToJson(), Name, out _)!.Policy);
    }

    /// <summary>The discard list (docs/instructions.md section 4, "The discard list") is saved beside the pins and keeps, read strictly, and written only while one stands.</summary>
    [Fact]
    public void The_discard_list_round_trips_beside_the_pins_and_keeps_and_a_book_with_none_writes_none()
    {
        var discards = new OrderPolicyData([], []) { Discards = [new PolicyDiscard(0x80000201, "Rusted Sword", ["o5.1"], At), new PolicyDiscard(0x80000202, "Torn Robe", ["o5.1", "chat-9"], At.AddMinutes(3))] };
        var read = OrderBookData.Parse((Book() with { Policy = discards }).ToJson(), Name, out var why);
        Assert.Null(why);
        Assert.Equal(
            [(0x80000201u, "Rusted Sword", "o5.1", At), (0x80000202u, "Torn Robe", "o5.1,chat-9", At.AddMinutes(3))],
            read!.Policy!.Discards.Select(d => (d.Guid, d.Name, string.Join(",", d.By), d.Utc)));
        Assert.Empty(read.Policy.Pins);

        Assert.DoesNotContain("\"discards\"", (Book() with { Policy = Policy() }).ToJson(), StringComparison.Ordinal); // pins and keeps alone: the book reads as an earlier build wrote it
        Assert.Empty(OrderBookData.Parse((Book() with { Policy = Policy() }).ToJson(), Name, out _)!.Policy!.Discards);

        foreach (var (policy, fault) in new[]
        {
            ("""{"discards":[{"guid":"0x80000201","by":["o1"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy discard 1: no name"),
            ("""{"discards":[{"guid":"0x80000201","name":"A","by":[],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy discard 1: by is not a list of one or more ids"),
            ("""{"discards":[{"guid":"0x80000201","name":"A","by":["o1"],"utc":"2026-11-22T14:00:00.000Z"},{"guid":"0x80000201","name":"A","by":["o2"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy discard 2: the guid 0x80000201 is listed twice"),
        })
        {
            var text = Book().ToJson().Replace("\"items\":", "\"policy\":" + policy + ",\"items\":", StringComparison.Ordinal);
            Assert.Null(OrderBookData.Parse(text, Name, out var bad));
            Assert.StartsWith("unreadable: " + fault, bad, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":["o1","chat-2"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "o1 (forever), chat-2 (forever)")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":"o1","utc":"2026-11-22T14:00:00.000Z"}]}""", "o1 (forever)")] // one claimant written as a single id: it still reads
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{"level":60}},"chat-2"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "o1 (until level 60), chat-2 (forever)")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{"utc":"2026-11-22T20:00:00.000Z"}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "o1 (until 2026-11-22T20:00:00Z)")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1"},{"id":"o2","until":null}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "o1 (forever), o2 (forever)")] // an object with no until is forever
    public void A_pins_claimants_read_from_a_list_or_a_single_id_each_bare_or_with_its_lifetime(string policy, string claimants)
    {
        var text = Book().ToJson().Replace("\"items\":", "\"policy\":" + policy + ",\"items\":", StringComparison.Ordinal);
        var read = OrderBookData.Parse(text, Name, out var why);
        Assert.Null(why);
        var pin = Assert.Single(read!.Policy!.Pins);
        Assert.Equal((0x80000101u, claimants), (pin.Guid, pin.ClaimsWords));
    }

    /// <summary>Pin lifetimes (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): a forever claim is written as a bare id, as before; a level or a time claim as an object with its until; each reads back as written.</summary>
    [Fact]
    public void A_pins_claim_lifetimes_round_trip_and_a_forever_claim_is_written_as_a_bare_id()
    {
        var end = At.AddHours(6);
        var pins = new OrderPolicyData([new PolicyPin(0x80000101, [new PinClaimant("o1", PinUntil.AtLevel(60)), "chat-2", new PinClaimant("o3", PinUntil.At(end))], At)], []);
        var json = (Book() with { Policy = pins }).ToJson();
        var read = OrderBookData.Parse(json, Name, out var why);
        Assert.Null(why);
        Assert.Equal(pins.Pins[0].Claims, Assert.Single(read!.Policy!.Pins).Claims);

        using var document = JsonDocument.Parse(json);
        var by = document.RootElement.GetProperty("policy").GetProperty("pins")[0].GetProperty("by");
        Assert.Equal("""{"id":"o1","until":{"level":60}}""", by[0].GetRawText());
        Assert.Equal("\"chat-2\"", by[1].GetRawText()); // forever: the bare id an earlier build wrote and reads
        Assert.Equal("{\"id\":\"o3\",\"until\":{\"utc\":\"" + SteerJson.Utc(end) + "\"}}", by[2].GetRawText());
    }

    [Theory]
    [InlineData("[]", "policy is not an object")]
    [InlineData("""{"pins":{}}""", "pins is not a list")]
    [InlineData("""{"pins":["0x80000101"]}""", "policy pin 1: not an object")]
    [InlineData("""{"pins":[{"guid":"80000101","by":"o1","utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: guid '80000101' is not a hex guid")]
    [InlineData("""{"pins":[{"by":"o1","utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: no guid")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":"","utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: an empty by")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":"o1"}]}""", "policy pin 1: no utc")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":"o1","utc":"2026-11-22T14:00:00.000Z"},{"guid":"0x80000101","by":"o2","utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 2: the guid 0x80000101 is pinned twice")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"until":{"level":60}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: no id")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[7],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: by holds a claimant that is neither a non-empty id nor an object with one")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":60}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: by's o1: until is not an object of one level or one utc")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: by's o1: until is not an object of one level or one utc")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{"level":60,"utc":"2026-11-22T20:00:00.000Z"}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: by's o1: until is not an object of one level or one utc")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{"level":0}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: by's o1: until's level is not a whole number from 1")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{"level":60.5}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: by's o1: until's level is not a whole number from 1")]
    [InlineData("""{"pins":[{"guid":"0x80000101","by":[{"id":"o1","until":{"utc":"soon"}}],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy pin 1: utc 'soon' is no time")]
    [InlineData("""{"keeps":[{"wcid":0,"have":1,"by":["o1"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 1: wcid is not a whole number from 1")]
    [InlineData("""{"keeps":[{"wcid":"2434","have":1,"by":["o1"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 1: wcid is not a whole number from 1")]
    [InlineData("""{"keeps":[{"wcid":2434,"have":0,"by":["o1"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 1: have is not a whole number from 1")]
    [InlineData("""{"keeps":[{"wcid":2434,"have":1,"by":[],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 1: by is not a list of one or more ids")]
    [InlineData("""{"keeps":[{"wcid":2434,"have":1,"by":"o1","utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 1: by is not a list of one or more ids")]
    [InlineData("""{"keeps":[{"wcid":2434,"have":1,"by":[""],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 1: by holds an id that is not a non-empty string")]
    [InlineData("""{"keeps":[{"wcid":2434,"have":1,"by":["o1"]}]}""", "policy keep 1: no utc")]
    [InlineData("""{"keeps":[{"wcid":2434,"have":1,"by":["o1"],"utc":"2026-11-22T14:00:00.000Z"},{"wcid":2434,"have":2,"by":["o2"],"utc":"2026-11-22T14:00:00.000Z"}]}""", "policy keep 2: the wcid 2434 is kept twice")]
    public void A_malformed_policy_sets_the_whole_book_aside(string policy, string fault)
    {
        var text = Book().ToJson().Replace("\"items\":", "\"policy\":" + policy + ",\"items\":", StringComparison.Ordinal);
        Assert.Null(OrderBookData.Parse(text, Name, out var why));
        Assert.StartsWith("unreadable: " + fault, why, StringComparison.Ordinal);

        var store = new MemoryCheckpointStore { Json = text };
        Assert.Null(OrderBookData.Load(store, Name, out var note, out var warn));
        Assert.True(warn);
        Assert.StartsWith("order book: set aside: unreadable: " + fault, note, StringComparison.Ordinal);
        Assert.Equal([text], store.Aside); // set aside whole, never deleted
    }

    [Fact]
    public void A_policy_past_the_cap_sets_the_book_aside_and_one_at_it_reads()
    {
        PolicyKeep Keep(int i) => new((uint)(1000 + i), 1, ["o1"], At);
        var full = new OrderPolicyData([], [.. Enumerable.Range(1, InstructionLimits.PolicyCap).Select(Keep)]);
        Assert.Equal(InstructionLimits.PolicyCap, OrderBookData.Parse((Book() with { Policy = full }).ToJson(), Name, out _)!.Policy!.Keeps.Count);
        var over = full with { Keeps = [.. full.Keeps, Keep(InstructionLimits.PolicyCap + 1)] };
        Assert.Null(OrderBookData.Parse((Book() with { Policy = over }).ToJson(), Name, out var why));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"unreadable: policy: 0 pin(s) and {InstructionLimits.PolicyCap + 1} keep(s): each list holds at most {InstructionLimits.PolicyCap} (TODO(m7-policy-cap))"), why);
    }

    [Fact]
    public void A_store_that_cannot_be_read_is_set_aside_and_no_file_is_no_book_and_no_note()
    {
        var failing = new UnreadableStore();
        Assert.Null(OrderBookData.Load(failing, Name, out var note, out var warn));
        Assert.True(warn);
        Assert.Equal("order book: set aside: unreadable: the disk said no; moved to aside #1", note);

        Assert.Null(OrderBookData.Load(new MemoryCheckpointStore(), Name, out note, out warn));
        Assert.Null(note);
        Assert.False(warn);
    }

    [Fact]
    public void A_good_book_is_read_with_a_note_naming_its_live_items_and_its_ended_ones()
    {
        var store = new MemoryCheckpointStore { Json = Book().ToJson() };
        var book = OrderBookData.Load(store, Name, out var note, out var warn);
        Assert.NotNull(book);
        Assert.False(warn);
        Assert.StartsWith("order book: read: 2 item(s), 2 ended", note, StringComparison.Ordinal); // the live ones (a group's ended item is not counted) and the history
        Assert.Empty(store.Aside);
    }

    // ------------------------------------------------------------------------------------------------ a hunt's saved progress (the item's lease object)

    private static OrderBookData HuntBook(LeaseProgress? lease) => Book() with
    {
        Items = [Item("g7.1", CommandEntryState.Running, "lease-on:tusker-barracks", 21, "hunt tusker-barracks kills 200", "g7", 1) with { Lease = lease }],
    };

    [Fact]
    public void A_hunts_saved_progress_round_trips_as_the_items_lease_object()
    {
        var lease = new LeaseProgress(37, 1260, At.AddMinutes(8), At.AddSeconds(30), "cancelled:at-lull"); // placeholders
        var json = HuntBook(lease).ToJson();

        var read = OrderBookData.Parse(json, Name, out var why);
        Assert.Null(why);
        Assert.Equal(lease, Assert.Single(read!.Items).Lease);

        using var document = JsonDocument.Parse(json);
        var saved = document.RootElement.GetProperty("items")[0].GetProperty("lease");
        Assert.Equal((37, 1260L, "cancelled:at-lull"), (saved.GetProperty("kills").GetInt32(), saved.GetProperty("fight_s").GetInt64(), saved.GetProperty("end_asked").GetString()));
        Assert.Equal((SteerJson.Utc(At.AddMinutes(8)), SteerJson.Utc(At.AddSeconds(30))), (saved.GetProperty("first_kill_utc").GetString(), saved.GetProperty("armed_utc").GetString()));

        var fresh = OrderBookData.Parse(HuntBook(new LeaseProgress(0, 0, null, At, null)).ToJson(), Name, out _)!; // armed, nothing counted yet
        Assert.Equal(new LeaseProgress(0, 0, null, At, null), fresh.Items[0].Lease);
        Assert.False(saved.TryGetProperty("tapers_low", out _)); // only a tapers hunt's end read writes it: an earlier build's book reads as before
    }

    [Fact]
    public void The_failed_tries_of_an_order_that_asked_for_several_round_trip_in_the_lease_object_and_none_writes_nothing()
    {
        var lease = new LeaseProgress(5, 120, At.AddMinutes(2), At, null, null, 2);
        var json = HuntBook(lease).ToJson();

        Assert.Contains("\"tries_failed\":2", json, StringComparison.Ordinal);
        Assert.Equal(lease, Assert.Single(OrderBookData.Parse(json, Name, out var why)!.Items).Lease);
        Assert.Null(why);
        Assert.Null(OrderBookData.Parse(json.Replace("\"tries_failed\":2", "\"tries_failed\":-1", StringComparison.Ordinal), Name, out why));
        Assert.Equal("unreadable: item 1: tries_failed is not a whole number from 0", why);

        Assert.DoesNotContain("tries_failed", HuntBook(new LeaseProgress(5, 120, null, At, null)).ToJson(), StringComparison.Ordinal); // no failure yet: an earlier build's book reads as before
    }

    [Fact]
    public void A_tapers_hunts_low_read_round_trips_in_the_lease_object()
    {
        var lease = new LeaseProgress(12, 600, At.AddMinutes(8), At, null, 24);
        var json = HuntBook(lease).ToJson();

        Assert.Contains("\"tapers_low\":24", json, StringComparison.Ordinal);
        Assert.Equal(lease, Assert.Single(OrderBookData.Parse(json, Name, out var why)!.Items).Lease);
        Assert.Null(why);
        Assert.Null(OrderBookData.Parse(json.Replace("\"tapers_low\":24", "\"tapers_low\":-1", StringComparison.Ordinal), Name, out why));
        Assert.Equal("unreadable: item 1: tapers_low is not a whole number from 0", why);
    }

    [Fact]
    public void An_item_with_no_lease_writes_no_lease_field_and_an_earlier_book_reads_as_none()
    {
        var json = Book().ToJson();
        using var document = JsonDocument.Parse(json);
        Assert.All(document.RootElement.GetProperty("items").EnumerateArray(), item => Assert.False(item.TryGetProperty("lease", out _))); // a book of an earlier build stays as it was written
        Assert.All(OrderBookData.Parse(json, Name, out _)!.Items, item => Assert.Null(item.Lease));
        Assert.Null(OrderBookData.Parse(HuntBook(null).ToJson().Replace("\"cuts\":0", "\"cuts\":0,\"lease\":null", StringComparison.Ordinal), Name, out _)!.Items[0].Lease);
    }

    [Theory]
    [InlineData("\"fight_s\":1260", "\"fight_s\":1260.5", "item 1: fight_s is not a whole number from 0")] // whole seconds only: the progress is floored before it is written
    [InlineData("\"kills\":37", "\"kills\":-1", "item 1: kills is not a whole number from 0")]
    [InlineData("\"lease\":{", "\"lease\":7,\"x\":{", "item 1: lease is not an object")]
    public void A_lease_that_does_not_read_makes_the_book_unreadable(string good, string bad, string fault)
    {
        var json = HuntBook(new LeaseProgress(37, 1260, null, At, null)).ToJson();
        Assert.Contains(good, json, StringComparison.Ordinal);
        Assert.Null(OrderBookData.Parse(json.Replace(good, bad, StringComparison.Ordinal), Name, out var why));
        Assert.Equal("unreadable: " + fault, why);
    }

    private sealed class UnreadableStore : IAutopilotCheckpointStore
    {
        private int _aside;

        public string Describe => "unreadable";

        public string? Read() => throw new IOException("the disk said no");

        public void Write(string json) => throw new IOException("the disk said no");

        public string SetAside() => "aside #" + (++_aside).ToString(CultureInfo.InvariantCulture);
    }
}
