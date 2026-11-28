using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.PlayerRules;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>M7 slice S2 (docs/instructions.md section 6, "Sheets on request"): the eight sections the sheet order gains, each read from the session's model and written with no guess.</summary>
public sealed class SteerSheetTests(ITestOutputHelper output)
{
    /// <summary>The sections this slice adds, and the armour section after it.</summary>
    public static TheoryData<string> NewSections => new() { "queue", "gear", "spellbar", "nearby", "chat", "actions", "house", "vendor", "armour" };

    private uint _guid = 0x80009000;

    private AutopilotRig.ApWorld World() => new(AutopilotRig.Den, output);

    private static JsonElement Sheet(string section, IGameSessionView view, SteerSheetArgs args = default)
    {
        using var doc = JsonDocument.Parse(SteerPicture.Sheet(section, view, null, args));
        var root = doc.RootElement.Clone();
        Assert.Equal(section, root.GetProperty("section").GetString());
        Assert.Equal(SteerOrder.Version, root.GetProperty("v").GetInt32());
        Assert.False(root.TryGetProperty("todo", out _), "the stub's todo field is gone");
        return root;
    }

    private static string[] Names(JsonElement root) => [.. root.EnumerateObject().Select(p => p.Name)];

    // ------------------------------------------------------------------------------------------------ every section

    [Theory]
    [MemberData(nameof(NewSections))]
    public void Every_new_section_answers_with_no_arguments_on_the_desk_world_and_on_a_world_that_holds_nothing(string section)
    {
        Assert.Contains(section, SteerPicture.Sections);
        var desk = World();
        var full = Sheet(section, desk.Trip.View);
        output.WriteLine(full.GetRawText());

        var bare = new LogisticsStationTests.TripView(new WorldActionRig(present: false));
        var empty = Sheet(section, bare);
        output.WriteLine(empty.GetRawText());
        Assert.True(Names(empty).Length > 3, "a body beyond the envelope");
    }

    // ------------------------------------------------------------------------------------------------ queue

    [Fact]
    public void Queue_with_no_runner_says_so_and_holds_only_an_empty_history()
    {
        var root = Sheet("queue", World().Trip.View);
        Assert.Equal(["v", "section", "at_utc", "runner", "history"], Names(root));
        Assert.False(root.GetProperty("runner").GetBoolean());
        Assert.Equal(0, root.GetProperty("history").GetArrayLength());
    }

    [Fact]
    public void Queue_with_a_runner_lists_the_active_command_and_the_one_queued_behind_it_with_their_states_as_words()
    {
        var world = World();
        var view = world.Trip.View;
        var options = new AutopilotOptions();
        var logic = new AutopilotHostLogic(
            carry =>
            {
                var scenario = new AutopilotScenario(carry.Remaining(options), world.Factory, world.Trip.Context(), null, null, carry.Seed);
                carry.Apply(scenario);
                return scenario;
            },
            world.Trip.Context().Log,
            options,
            world.Ground);
        var runner = new CommandRunner(CommandRegistry.Default, new DialCommandTarget(logic, () => view, person => { logic.Toggle(view, person ? null : "steer"); return "pressed"; }, via => logic.StopHere(view, via)), world.Trip.Context().Log);

        var ladder = runner.Submit("/ladder", "desk", id: "o-ladder");
        var home = runner.Submit("/home", "desk", id: "o-home");
        var refused = runner.Submit("/fly", "desk", id: "o-fly");
        output.WriteLine($"{ladder.State} {ladder.Name}; {home.State} {home.Name}; {refused.State} {refused.Name}");
        Assert.Same(ladder, runner.Active);
        Assert.Equal([home], runner.Queued);

        var root = Sheet("queue", view, new SteerSheetArgs(runner));
        output.WriteLine(root.GetRawText());
        Assert.True(root.GetProperty("runner").GetBoolean());
        Assert.Equal(runner.QueueVersion, root.GetProperty("version").GetInt64());
        var active = root.GetProperty("active");
        Assert.Equal(("o-ladder", ladder.Number, "ladder", "ladder", "desk", false), (active.GetProperty("id").GetString(), active.GetProperty("number").GetInt32(), active.GetProperty("kind").GetString(), active.GetProperty("line").GetString(), active.GetProperty("source").GetString(), active.GetProperty("person").GetBoolean()));
        Assert.Equal(SteerPicture.StateWord(ladder.State), active.GetProperty("state").GetString());
        Assert.Equal(ladder.Name, active.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("paused").ValueKind);
        var queued = Assert.Single(root.GetProperty("queued").EnumerateArray());
        Assert.Equal(("o-home", "home", "queued", "queued"), (queued.GetProperty("id").GetString(), queued.GetProperty("kind").GetString(), queued.GetProperty("state").GetString(), queued.GetProperty("name").GetString()));
        var ended = Assert.Single(root.GetProperty("history").EnumerateArray()); // M7 S3: the runner's history; the refused o-fly is its one ended entry
        Assert.Equal(("o-fly", JsonValueKind.Null, "desk", "refused", "unknown-command"), (ended.GetProperty("id").GetString(), ended.GetProperty("kind").ValueKind, ended.GetProperty("by").GetString(), ended.GetProperty("state").GetString(), ended.GetProperty("name").GetString()));
        Assert.Equal(JsonValueKind.Null, ended.GetProperty("group").ValueKind);
        Assert.Equal(SteerJson.Utc(view.Clock.Time.GetUtcNow()), ended.GetProperty("ended_utc").GetString());
        Assert.Equal(runner.MembershipVersion, root.GetProperty("edit_version").GetInt64());
        Assert.Equal(("desk", 0, JsonValueKind.Null, "home"), (queued.GetProperty("by").GetString(), queued.GetProperty("item").GetInt32(), queued.GetProperty("group").ValueKind, queued.GetProperty("intent").GetString()));
        Assert.Equal(SteerJson.Utc(view.Clock.Time.GetUtcNow() + InstructionLimits.DefaultItemLife), queued.GetProperty("life_utc").GetString()); // M7 slice S4, the life split: a desk command queued with no life has the default
        Assert.Empty(root.GetProperty("held").EnumerateObject()); // home waits behind the ladder that is active: queued, not held
        Assert.Equal(JsonValueKind.Null, root.GetProperty("default").ValueKind);
    }

    [Fact]
    public void Every_command_state_has_its_own_lower_case_word()
    {
        var words = Enum.GetValues<CommandEntryState>().Select(SteerPicture.StateWord).ToList();
        Assert.Equal(words.Count, words.Distinct(StringComparer.Ordinal).Count());
        Assert.All(words, w => Assert.Equal(w.ToLowerInvariant(), w));
        Assert.DoesNotContain("unknown", words);
    }

    // ------------------------------------------------------------------------------------------------ gear

    [Fact]
    public void Every_single_bit_equip_location_is_named_by_its_own_enum_member_and_an_unnamed_bit_by_its_number()
    {
        var singles = Enum.GetValues<EquipMask>().Where(m => m != EquipMask.None && System.Numerics.BitOperations.IsPow2((uint)m)).ToList();
        Assert.Equal(31, singles.Count); // every bit from HeadWear (bit 0) to SigilThree (bit 30)
        foreach (var mask in singles)
        {
            Assert.Equal(mask.ToString(), SteerPicture.EquipSlotNames[System.Numerics.BitOperations.Log2((uint)mask)]);
        }

        Assert.Equal("bit31", SteerPicture.EquipSlotNames[31]);
        Assert.Equal(["MeleeWeapon", "Shield", "MissileWeapon", "Held", "TwoHanded"], SteerPicture.SlotsOf((uint)EquipMask.Selectable)); // a combined value is its bits, never folded into Selectable
    }

    [Fact]
    public void Gear_lists_each_worn_item_with_both_names_of_a_two_slot_location()
    {
        var world = World();
        var trip = world.Trip;
        var location = EquipMask.ChestArmor | EquipMask.UpperArmArmor;
        var coat = trip.Own("Leather Coat", 42, VendorRig.ArmorType, 30);
        trip.Vendor.R.Server((p, s) => AceM3Writers.WieldObject(p, s, coat, (int)location));
        trip.Vendor.R.Tick();

        var root = Sheet("gear", trip.View);
        output.WriteLine(root.GetRawText());
        Assert.Equal(trip.View.State.Self.Inventory.IsKnown, root.GetProperty("known").GetBoolean());
        Assert.True(root.GetProperty("lists_complete").GetBoolean());
        var worn = Assert.Single(root.GetProperty("worn").EnumerateArray(), r => r.GetProperty("guid").GetString() == SteerJson.Guid(coat));
        Assert.Equal(("Leather Coat", 42u, (uint)location), (worn.GetProperty("name").GetString(), worn.GetProperty("wcid").GetUInt32(), worn.GetProperty("location").GetUInt32()));
        Assert.Equal(["ChestArmor", "UpperArmArmor"], worn.GetProperty("slots").EnumerateArray().Select(s => s.GetString()));
        Assert.True(worn.TryGetProperty("priority", out _));
    }

    // ------------------------------------------------------------------------------------------------ spellbar

    [Fact]
    public void Spellbar_gives_every_favourite_bar_and_all_eighteen_hotbar_slots()
    {
        var world = World();
        var view = world.Trip.View;
        var potion = world.Trip.Own("Potion of Healing", 377, VendorRig.MiscType, 170);
        view.State.Self.Shortcuts.Set(2, new ShortcutSlot(potion, 0));

        var root = Sheet("spellbar", view);
        output.WriteLine(root.GetRawText());
        Assert.Equal(SpellBarRule.BarCount, root.GetProperty("bars").GetArrayLength());
        Assert.Equal(view.State.Self.Spellbook.IsKnown, root.GetProperty("spells_known").GetBoolean());
        var slots = root.GetProperty("hotbar").GetProperty("slots").EnumerateArray().ToList();
        Assert.Equal(ShortcutBar.SlotCount, slots.Count);
        Assert.Equal(Enumerable.Range(1, ShortcutBar.SlotCount), slots.Select(s => s.GetProperty("slot").GetInt32()));
        var third = slots[2];
        Assert.Equal((SteerJson.Guid(potion), "Potion of Healing", 377u), (third.GetProperty("guid").GetString(), third.GetProperty("name").GetString(), third.GetProperty("wcid").GetUInt32()));
        Assert.Equal(JsonValueKind.Null, third.GetProperty("spell").ValueKind);
        Assert.Equal(JsonValueKind.Null, slots[0].GetProperty("guid").ValueKind);

        var bare = Sheet("spellbar", new LogisticsStationTests.TripView(new WorldActionRig(present: false)));
        Assert.Equal(SpellBarRule.BarCount, bare.GetProperty("bars").GetArrayLength()); // before any description: eight empty bars, not none
        Assert.False(bare.GetProperty("hotbar").GetProperty("known").GetBoolean());
        Assert.Equal(ShortcutBar.SlotCount, bare.GetProperty("hotbar").GetProperty("slots").GetArrayLength());
    }

    // ------------------------------------------------------------------------------------------------ nearby

    private uint Place(AutopilotRig.ApWorld world, string name, float dx, uint itemType = 0, uint flags = 0, uint wcid = 1, float? health = null)
    {
        var here = world.Trip.View.State.Self.Position!.Value;
        var guid = ++_guid;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), new AcPosition(here.CellId, here.Origin + new Vector3(dx, 0, 0), Quaternion.Identity), name: name, itemType: itemType);
        var h = world.Trip.Vendor.H;
        h.R.Reducer.OnCreateObject(h.R.Context, basis with { Weenie = basis.Weenie with { ObjectDescriptionFlags = flags, WeenieClassId = wcid } }, isUpdate: false);
        if (health is { } fraction)
        {
            Assert.True(h.State.Objects.TryGet(guid, out var o));
            o.Health = fraction;
        }

        return guid;
    }

    [Fact]
    public void Nearby_lists_the_placed_objects_with_their_distance_nearest_first_without_her_and_keeps_to_the_limit()
    {
        var world = World();
        var view = world.Trip.View;
        var kind = Bestiary.All.First(k => k.Identity.Level > 0 && k.Vitals.MaxHealth is not null);
        var far = Place(world, "Far Stone", 5f);
        var near = Place(world, "Near Stone", 2f);
        var corpse = Place(world, "Corpse of Something", 3f, flags: WorldObjectTable.CorpseFlag);
        var beast = Place(world, kind.Identity.Name, 4f, itemType: HostileReach.CreatureItemType, flags: WorldObjectTable.AttackableFlag, wcid: kind.Wcid, health: 0.5f);
        var beyond = Place(world, "Beyond Stone", (float)HostileReach.DefaultMetres + 10f);

        var root = Sheet("nearby", view);
        output.WriteLine(root.GetRawText());
        Assert.True(root.GetProperty("known").GetBoolean());
        Assert.Equal(HostileReach.DefaultMetres, root.GetProperty("reach_m").GetDouble());
        Assert.Equal(SteerLimits.SheetRows, root.GetProperty("rows_max").GetInt32());
        Assert.Equal("server-report", root.GetProperty("position_source").GetString()); // the rig draws no bodies
        var rows = root.GetProperty("rows").EnumerateArray().ToList();
        var guids = rows.Select(r => r.GetProperty("guid").GetString()).ToList();
        Assert.Equal(root.GetProperty("count").GetInt32(), rows.Count);
        Assert.DoesNotContain(SteerJson.Guid(view.State.Self.Guid), guids);
        Assert.DoesNotContain(SteerJson.Guid(WorldActionRig.Player), guids);
        Assert.DoesNotContain(SteerJson.Guid(beyond), guids);
        var metres = rows.Select(r => r.GetProperty("metres").GetDouble()).ToList();
        Assert.Equal(metres.Order(), metres);
        Assert.True(guids.IndexOf(SteerJson.Guid(near)) < guids.IndexOf(SteerJson.Guid(corpse)));
        Assert.True(guids.IndexOf(SteerJson.Guid(corpse)) < guids.IndexOf(SteerJson.Guid(beast)));
        Assert.True(guids.IndexOf(SteerJson.Guid(beast)) < guids.IndexOf(SteerJson.Guid(far)));

        JsonElement Row(uint guid) => rows.Single(r => r.GetProperty("guid").GetString() == SteerJson.Guid(guid));
        Assert.Equal(2.0, Row(near).GetProperty("metres").GetDouble());
        Assert.Equal("server_report", Row(near).GetProperty("source").GetString());
        Assert.Equal((false, false, false, false), (Row(near).GetProperty("creature").GetBoolean(), Row(near).GetProperty("attackable").GetBoolean(), Row(near).GetProperty("corpse").GetBoolean(), Row(near).GetProperty("dead").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, Row(near).GetProperty("level").ValueKind);
        Assert.True(Row(corpse).GetProperty("corpse").GetBoolean());
        var b = Row(beast);
        Assert.Equal((true, true, false, false), (b.GetProperty("creature").GetBoolean(), b.GetProperty("attackable").GetBoolean(), b.GetProperty("player").GetBoolean(), b.GetProperty("dead").GetBoolean()));
        Assert.Equal(0.5, b.GetProperty("health").GetDouble());
        Assert.Equal(kind.Identity.Level, b.GetProperty("level").GetInt32());
        Assert.Equal(kind.Vitals.MaxHealth, b.GetProperty("max_health").GetInt32());
        Assert.Equal(kind.Wcid, b.GetProperty("wcid").GetUInt32());

        var one = Sheet("nearby", view, new SteerSheetArgs(Limit: 1));
        Assert.Equal(1, one.GetProperty("rows_max").GetInt32());
        Assert.Equal(rows.Count, one.GetProperty("count").GetInt32());
        Assert.Equal(guids[0], Assert.Single(one.GetProperty("rows").EnumerateArray()).GetProperty("guid").GetString());
        Assert.Equal(SteerLimits.NearbyRowsMax, Sheet("nearby", view, new SteerSheetArgs(Limit: int.MaxValue)).GetProperty("rows_max").GetInt32());
        Assert.Equal(1, Sheet("nearby", view, new SteerSheetArgs(Limit: 0)).GetProperty("rows_max").GetInt32());
    }

    [Fact]
    public void Nearby_without_her_position_is_not_known_and_lists_nothing()
    {
        var root = Sheet("nearby", new LogisticsStationTests.TripView(new WorldActionRig(present: false)));
        Assert.False(root.GetProperty("known").GetBoolean());
        Assert.Equal(0, root.GetProperty("count").GetInt32());
        Assert.Equal(0, root.GetProperty("rows").GetArrayLength());
    }

    // ------------------------------------------------------------------------------------------------ chat

    private static void Say(AutopilotRig.ApWorld world, int lines)
    {
        for (var i = 0; i < lines; i++)
        {
            world.Trip.Vendor.R.Raw(AceWireWriters.ServerMessage("line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 0));
        }
    }

    [Fact]
    public void Chat_gives_the_newest_page_with_no_cursor_a_page_from_a_cursor_and_says_when_the_cursor_is_past_the_ring_or_the_total()
    {
        var world = World();
        var view = world.Trip.View;
        var chat = view.State.Chat;
        Say(world, ChatLog.Capacity + 20);
        var (total, first) = (chat.Total, chat.Total - chat.Count);
        Assert.True(first > 0, "the ring has dropped lines");

        var newest = Sheet("chat", view);
        output.WriteLine(newest.GetRawText()[..Math.Min(600, newest.GetRawText().Length)]);
        Assert.True(newest.GetProperty("data").GetBoolean());
        Assert.Equal((total, first, total - SteerLimits.SheetRows, total, false, false, false), Cursor(newest));
        var lines = newest.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(SteerLimits.SheetRows, lines.Count);
        Assert.Equal(total - 1, lines[^1].GetProperty("n").GetInt64());
        Assert.Equal(chat[chat.Count - 1].Text, lines[^1].GetProperty("text").GetString());
        Assert.Equal("system", lines[^1].GetProperty("kind").GetString());
        var last = chat[chat.Count - 1];
        Assert.Equal(SteerJson.Utc(view.Clock.Time.GetUtcNow().AddSeconds(-(view.Clock.Now - last.Time))), lines[^1].GetProperty("utc").GetString());

        var page = Sheet("chat", view, new SteerSheetArgs(Since: first + 10, Limit: 5));
        Assert.Equal((total, first, first + 10, first + 15, false, false, true), Cursor(page));
        var paged = page.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(Enumerable.Range(0, 5).Select(i => first + 10 + i), paged.Select(l => l.GetProperty("n").GetInt64()));
        Assert.Equal(chat[10].Text, paged[0].GetProperty("text").GetString());

        var gap = Sheet("chat", view, new SteerSheetArgs(Since: 0, Limit: 3));
        Assert.Equal((total, first, first, first + 3, true, false, true), Cursor(gap));
        Assert.Equal(chat[0].Text, gap.GetProperty("lines")[0].GetProperty("text").GetString());

        var reset = Sheet("chat", view, new SteerSheetArgs(Since: total + 7, Limit: 2));
        Assert.Equal((total, first, first, first + 2, false, true, true), Cursor(reset));

        var caught = Sheet("chat", view, new SteerSheetArgs(Since: total));
        Assert.Equal((total, first, total, total, false, false, false), Cursor(caught));
        Assert.Equal(0, caught.GetProperty("lines").GetArrayLength());

        Assert.Equal(Math.Min(ChatLog.Capacity, SteerLimits.SheetRowsMax), Sheet("chat", view, new SteerSheetArgs(Limit: int.MaxValue)).GetProperty("lines").GetArrayLength());
        Assert.Single(Sheet("chat", view, new SteerSheetArgs(Limit: -4)).GetProperty("lines").EnumerateArray());
    }

    private static (long Total, long First, long Since, long Next, bool Gap, bool Reset, bool More) Cursor(JsonElement root) => (
        root.GetProperty("total").GetInt64(),
        root.GetProperty("first").GetInt64(),
        root.GetProperty("since").GetInt64(),
        root.GetProperty("next").GetInt64(),
        root.GetProperty("gap").GetBoolean(),
        root.GetProperty("reset").GetBoolean(),
        root.GetProperty("more").GetBoolean());

    // ------------------------------------------------------------------------------------------------ actions

    [Fact]
    public void Actions_page_on_the_running_total_with_the_chat_cursor_rules()
    {
        var world = World();
        var view = world.Trip.View;
        var log = view.ActionLog;
        var now = view.Clock.Now;
        for (var i = 0; i < ActionLog.Capacity + 6; i++)
        {
            log.Add(new ActionLogEntry(10_000 + i, ActionKind.CastSpell, ActionSource.Automation, "cast " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), new ActionOutcome(ActionOutcomeKind.ServerError, 0x0400, "no"), now - 2, now - 1.5, RateLimited: i % 2 == 0));
        }

        var (total, first) = (log.Total, log.Total - log.Count);
        Assert.True(first > 0, "the ring has dropped entries");
        var newest = Sheet("actions", view);
        output.WriteLine(newest.GetRawText()[..Math.Min(600, newest.GetRawText().Length)]);
        Assert.Equal((total, first, total - SteerLimits.SheetRows, total, false, false, false), Cursor(newest));
        var rows = newest.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(SteerLimits.SheetRows, rows.Count);
        var entry = log[log.Count - 1];
        var row = rows[^1];
        Assert.Equal((total - 1, entry.Id, "cast_spell", "automation", entry.Summary, "server_error"), (row.GetProperty("n").GetInt64(), row.GetProperty("id").GetInt64(), row.GetProperty("kind").GetString(), row.GetProperty("source").GetString(), row.GetProperty("summary").GetString(), row.GetProperty("outcome").GetString()));
        Assert.Equal(Math.Round(entry.Milliseconds, 1), row.GetProperty("ms").GetDouble());
        Assert.Equal(entry.RateLimited, row.GetProperty("rate_limited").GetBoolean());
        Assert.Equal(SteerJson.Utc(view.Clock.Time.GetUtcNow().AddSeconds(-(view.Clock.Now - entry.CompletedAt))), row.GetProperty("utc").GetString());

        var page = Sheet("actions", view, new SteerSheetArgs(Since: first + 1, Limit: 4));
        Assert.Equal((total, first, first + 1, first + 5, false, false, true), Cursor(page));
        Assert.Equal(log[1].Id, page.GetProperty("rows")[0].GetProperty("id").GetInt64());
        Assert.Equal((total, first, first, first + 2, true, false, true), Cursor(Sheet("actions", view, new SteerSheetArgs(Since: 0, Limit: 2))));
        Assert.Equal((total, first, first, first + 2, false, true, true), Cursor(Sheet("actions", view, new SteerSheetArgs(Since: total + 1, Limit: 2))));
        Assert.Equal(Math.Min(ActionLog.Capacity, SteerLimits.SheetRowsMax), Sheet("actions", view, new SteerSheetArgs(Limit: int.MaxValue)).GetProperty("rows").GetArrayLength());
    }

    // ------------------------------------------------------------------------------------------------ house

    [Fact]
    public void House_is_unknown_while_nothing_is_known_and_gives_the_owned_house_and_the_open_guardian_once_they_arrive()
    {
        var rig = new WorldActionRig();
        var view = new LogisticsStationTests.TripView(rig);
        var root = Sheet("house", view);
        Assert.Equal("unknown", root.GetProperty("status").GetString());
        Assert.Equal(0, root.GetProperty("revision").GetInt64());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("owned").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("guardian").ValueKind);

        ImmutableArray<HousePayment> rent = [new(50_000, 50_000, HousePayment.PyrealWcid, "Pyreal", "Pyreals"), new(1, 0, 11710, "Writ of Refuge", "Writs of Refuge")];
        const uint rentTime = 1_800_000_000;
        rig.H.R.Reducer.OnHouseData(rig.H.R.Context, new GameEventHeader(WorldActionRig.Player, 4, GameEventTypes.HouseData), new HouseDataMsg(rentTime, rentTime, (uint)HouseType.Villa, false, rent, rent, ReducerHarness.Position(0x9DAF0102)));
        rig.H.R.Reducer.OnHouseProfile(rig.H.R.Context, new GameEventHeader(WorldActionRig.Player, 5, GameEventTypes.HouseProfile), new HouseProfileMsg(0x7A9B4F10, 1, 0, HouseProfileMsg.ActiveFlag, -1, -1, -1, -1, false, (uint)HouseType.Cottage, string.Empty, rent, rent));

        root = Sheet("house", view);
        output.WriteLine(root.GetRawText());
        Assert.Equal("owned", root.GetProperty("status").GetString());
        Assert.Equal(view.State.HouseInfoRevision, root.GetProperty("revision").GetInt64());
        var owned = root.GetProperty("owned");
        var house = view.State.House!;
        Assert.Equal(("villa", "0x9DAF0102", false), (owned.GetProperty("type").GetString(), owned.GetProperty("cell").GetString(), owned.GetProperty("rent_paid").GetBoolean()));
        Assert.Equal(SteerJson.Utc(DateTimeOffset.FromUnixTimeSeconds(rentTime)), owned.GetProperty("buy_utc").GetString());
        Assert.Equal(SteerJson.Utc(DateTimeOffset.FromUnixTimeSeconds(house.RentDue)), owned.GetProperty("rent_due_utc").GetString());
        var writ = owned.GetProperty("rent")[1];
        Assert.Equal((11710u, "Writ of Refuge", 1, 0), (writ.GetProperty("wcid").GetUInt32(), writ.GetProperty("name").GetString(), writ.GetProperty("required").GetInt32(), writ.GetProperty("paid").GetInt32()));
        var guardian = root.GetProperty("guardian");
        Assert.Equal(("0x7A9B4F10", "cottage", false), (guardian.GetProperty("guid").GetString(), guardian.GetProperty("type").GetString(), guardian.GetProperty("owned").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, guardian.GetProperty("owner_name").ValueKind);
        Assert.Equal(JsonValueKind.Null, guardian.GetProperty("min_level").ValueKind); // the profile's -1: no lowest level
        Assert.Equal(2, guardian.GetProperty("buy").GetArrayLength());
        Assert.Equal(2, guardian.GetProperty("rent").GetArrayLength());
    }

    // ------------------------------------------------------------------------------------------------ vendor

    [Fact]
    public void Vendor_is_closed_with_none_open_and_gives_the_open_stock_with_each_row_priced_by_its_own_rule()
    {
        var world = World();
        var view = world.Trip.View;
        var closed = Sheet("vendor", view);
        Assert.Equal(["v", "section", "at_utc", "open"], Names(closed));
        Assert.False(closed.GetProperty("open").GetBoolean());

        world.Trip.Vendor.ThelnothStock();
        world.Trip.Vendor.Tick();
        var stock = view.State.Vendor;
        Assert.NotNull(stock);
        var root = Sheet("vendor", view);
        output.WriteLine(root.GetRawText());
        Assert.True(root.GetProperty("open").GetBoolean());
        Assert.Equal((SteerJson.Guid(VendorRig.Thelnoth), "Thelnoth Cort the Healer"), (root.GetProperty("guid").GetString(), root.GetProperty("name").GetString()));
        Assert.Equal((stock.BuyPrice, stock.SellPrice, stock.Mask), (root.GetProperty("buy_rate").GetSingle(), root.GetProperty("sell_rate").GetSingle(), root.GetProperty("mask").GetUInt32()));
        Assert.Equal(JsonValueKind.Null, root.GetProperty("alt_currency").ValueKind);
        var purse = PurseView.Coin(view.State);
        if (purse < 0)
        {
            Assert.Equal(JsonValueKind.Null, root.GetProperty("purse").ValueKind);
        }
        else
        {
            Assert.Equal(purse, root.GetProperty("purse").GetInt64());
        }

        var items = root.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(stock.Entries.Length, items.Count);
        foreach (var (entry, item) in stock.Entries.Zip(items))
        {
            Assert.Equal(SteerJson.Guid(entry.Guid), item.GetProperty("guid").GetString());
            Assert.Equal(stock.PriceToBuy(entry, 1), item.GetProperty("unit_price").GetUInt32());
            Assert.Equal(entry.IsUnlimited, item.GetProperty("unlimited").GetBoolean());
            Assert.Equal(entry.IsBuyable(1), item.GetProperty("buyable").GetBoolean());
            if (entry.IsUnlimited)
            {
                Assert.Equal(JsonValueKind.Null, item.GetProperty("stack").ValueKind);
            }
            else
            {
                Assert.Equal(entry.Stack, item.GetProperty("stack").GetInt32());
            }
        }

        var arrow = items.Single(i => i.GetProperty("guid").GetString() == SteerJson.Guid(VendorRig.ArrowRow));
        Assert.Equal((1, 25), (arrow.GetProperty("stack_size").GetInt32(), arrow.GetProperty("max_stack").GetInt32()));
        var kit = items.Single(i => i.GetProperty("guid").GetString() == SteerJson.Guid(VendorRig.KitRow));
        Assert.Equal(JsonValueKind.Null, kit.GetProperty("stack_size").ValueKind); // the row's description sent none
        Assert.Equal(stock.Find(VendorRig.KitRow)!.Value, kit.GetProperty("value").GetUInt32());
    }
}
