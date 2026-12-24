using System.Globalization;
using System.Text;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.PlayerRules;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.World;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>A sheet order's optional arguments, and what the desk lends the sheet (M7 slice S2).</summary>
/// <param name="Orders">The command runner, for the <c>queue</c> section; null: the section says the desk has no runner.</param>
/// <param name="Since">A cursor: the <c>chat</c> and <c>actions</c> sections give the entries from this running total on; null: the newest page.</param>
/// <param name="Limit">The most rows; null: <see cref="SteerLimits.SheetRows"/>.</param>
/// <param name="Run">The run's picture, for the <c>quests</c> and <c>house</c> sections; null: those fields say there is no run.</param>
/// <param name="Log">The desk's log, for a section's named TODO (<c>armour</c>); null: not logged.</param>
/// <param name="Ui">The game's paper doll and examination window, for the <c>doll</c> and <c>examine</c> sections; null: their layout fields are null and the lines empty.</param>
/// <param name="Guid">The item the <c>examine</c> section is about; null: none (the desk refuses that order <c>no-guid</c>).</param>
/// <param name="Away">The pieces the <c>away</c> section judges (<see cref="SteerPicture.AwayPieces"/>); null: none.</param>
public readonly record struct SteerSheetArgs(CommandRunner? Orders = null, long? Since = null, int? Limit = null, SteerRun? Run = null, Lifestone.Client.Diagnostics.ILogSink? Log = null, ISteerDollUi? Ui = null, uint? Guid = null, IReadOnlyList<Lifestone.Client.Session.Mage.WornPiece>? Away = null);

/// <summary>
/// The sections M7 slice S2 adds (docs/instructions.md section 6). Read-only over the session's read model, on the game thread; nothing here sends anything. Every section gives a full body with no
/// arguments and with an empty world; a value the state does not hold yet is <c>null</c>, never a guess. Enum values are written as words from tables built once (never a per-call enum text of a combined value).
/// </summary>
public static partial class SteerPicture
{
    /// <summary>The highest bit of an equip location (a <c>uint</c>).</summary>
    private const int EquipBits = 32;

    /// <summary>
    /// The name of each single bit of an equip location, by bit number (0 to 31): the <see cref="EquipMask"/> member whose value is that bit, or <c>bit&lt;n&gt;</c> for a bit the enum does not name. Built once from the enum's own
    /// members, one per single bit, so a combined location is never folded into <see cref="EquipMask.Selectable"/> or <see cref="EquipMask.All"/>.
    /// </summary>
    internal static IReadOnlyList<string> EquipSlotNames { get; } = BuildEquipSlotNames();

    /// <summary>The names of every set bit of <paramref name="location"/>, lowest bit first (<see cref="EquipSlotNames"/>).</summary>
    /// <param name="location">An equip location as the server sends it.</param>
    internal static List<string> SlotsOf(uint location)
    {
        var names = new List<string>();
        for (var bit = 0; bit < EquipBits; bit++)
        {
            if ((location & (1u << bit)) != 0)
            {
                names.Add(EquipSlotNames[bit]);
            }
        }

        return names;
    }

    /// <summary>A command's state as the sheet writes it: one lower-case word per state, from this switch (never the enum's own text).</summary>
    /// <param name="state">The state.</param>
    internal static string StateWord(CommandEntryState state) => state switch
    {
        CommandEntryState.Queued => "queued",
        CommandEntryState.Waiting => "waiting",
        CommandEntryState.Running => "running",
        CommandEntryState.Done => "done",
        CommandEntryState.Failed => "failed",
        CommandEntryState.Refused => "refused",
        CommandEntryState.Cancelled => "cancelled",
        CommandEntryState.Answered => "answered",
        CommandEntryState.Checked => "checked",
        _ => "unknown",
    };

    // ------------------------------------------------------------------------------------------------ queue

    private static void WriteQueueSheet(Utf8JsonWriter w, GameState state, CommandRunner? orders)
    {
        if (orders is null)
        {
            w.WriteBoolean("runner", false);
            w.WriteStartArray("history");
            w.WriteEndArray();
            return;
        }

        w.WriteBoolean("runner", true);
        w.WriteNumber("version", orders.QueueVersion);
        w.WriteNumber("edit_version", orders.MembershipVersion); // M7 slice S3: the version a queue edit's expect_version names
        WriteEntryOrNull(w, state, "active", orders.Active);
        WriteEntryOrNull(w, state, "paused", orders.Paused);
        w.WriteStartArray("queued");
        foreach (var entry in orders.Queued)
        {
            WriteEntry(w, state, entry);
        }

        w.WriteEndArray();

        // M7 slice S3: the entries that ended, oldest first (the runner keeps the newest InstructionLimits.HistoryCap; answered commands and dry runs are not kept). In memory: the saved book is S4's.
        w.WriteStartArray("history");
        foreach (var ended in orders.History)
        {
            w.WriteStartObject();
            w.WriteString("id", ended.Id);
            w.WriteString("kind", ended.Kind);
            w.WriteString("group", ended.Group);
            w.WriteString("by", ended.By);
            w.WriteString("state", StateWord(ended.State));
            w.WriteString("name", ended.Name);
            w.WriteString("ended_utc", SteerJson.Utc(ended.EndedUtc));
            w.WriteEndObject();
        }

        w.WriteEndArray();

        // M7 slice S3: the entries held back, by why ({why: n}; held, not drained).
        WriteHeld(w, orders);

        // S9: the default instruction the queue falls back to; none until that slice.
        w.WriteNull("default");
    }

    private static void WriteEntryOrNull(Utf8JsonWriter w, GameState state, string name, CommandEntry? entry)
    {
        if (entry is null)
        {
            w.WriteNull(name);
            return;
        }

        w.WritePropertyName(name);
        WriteEntry(w, state, entry);
    }

    private static void WriteEntry(Utf8JsonWriter w, GameState state, CommandEntry entry)
    {
        w.WriteStartObject();
        w.WriteString("id", entry.Id);
        w.WriteNumber("number", entry.Number);
        w.WriteString("kind", entry.Spec?.Name ?? entry.Request?.Name);
        w.WriteString("line", entry.Text);
        w.WriteString("source", entry.Source);
        w.WriteBoolean("person", entry.Person);
        w.WriteString("state", StateWord(entry.State));
        w.WriteString("name", entry.Name);
        WriteSentence(w, state, "detail", entry.Detail);
        w.WriteString("group", entry.Group); // M7 slice S3: an instruction item's envelope, its place in it, its writer, its dedupe key and its own life (null for a lone command)
        w.WriteNumber("item", entry.Item);
        w.WriteString("by", entry.By);
        w.WriteString("intent", entry.Intent);
        w.WriteString("life_utc", entry.LifeUtc is { } life ? SteerJson.Utc(life) : null);
        w.WriteEndObject();
    }

    // ------------------------------------------------------------------------------------------------ gear

    /// <summary>The worn pieces; <c>pinned</c> is true for a piece the policy pins (docs/instructions.md section 4, "Pins and keeps").</summary>
    private static void WriteGearSheet(Utf8JsonWriter w, GameState state, OrderPolicy? policy)
    {
        var inventory = state.Self.Inventory;
        w.WriteBoolean("known", inventory.IsKnown);
        w.WriteBoolean("lists_complete", inventory.ListsComplete);
        w.WriteStartArray("worn");
        foreach (var worn in inventory.Equipped)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(worn.Guid));
            if (state.Objects.TryGet(worn.Guid, out var item))
            {
                w.WriteString("name", item.Name);
                w.WriteNumber("wcid", item.Weenie.WeenieClassId);
            }
            else
            {
                w.WriteNull("name");
                w.WriteNull("wcid");
            }

            w.WriteNumber("location", worn.Location);
            w.WriteStartArray("slots");
            foreach (var slot in SlotsOf(worn.Location))
            {
                w.WriteStringValue(slot);
            }

            w.WriteEndArray();
            w.WriteNumber("priority", worn.Priority);
            var pin = policy?.Pins.FirstOrDefault(p => p.Guid == worn.Guid);
            w.WriteBoolean("pinned", pin is not null);
            if (pin is null)
            {
                w.WriteNull("until");
            }
            else
            {
                WritePinUntilOnly(w, pin);
            }
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>A worn pin's <c>until</c> alone, as <see cref="WritePinUntil"/> writes it: null for forever.</summary>
    private static void WritePinUntilOnly(Utf8JsonWriter w, PolicyPin pin)
    {
        var (level, at) = pin.Lifetime();
        if (level is null && at is null)
        {
            w.WriteNull("until");
            return;
        }

        w.WriteStartObject("until");
        if (level is { } l)
        {
            w.WriteNumber("level", l);
        }

        if (at is { } t)
        {
            w.WriteString("utc", SteerJson.Utc(t));
        }

        w.WriteEndObject();
    }

    private static string[] BuildEquipSlotNames()
    {
        var names = new string[EquipBits];
        for (var bit = 0; bit < EquipBits; bit++)
        {
            var value = (EquipMask)(1u << bit);
            names[bit] = Enum.GetName(value) ?? "bit" + bit.ToString(CultureInfo.InvariantCulture);
        }

        return names;
    }

    // ------------------------------------------------------------------------------------------------ spellbar

    private static void WriteSpellbarSheet(Utf8JsonWriter w, IGameSessionView session)
    {
        var self = session.State.Self;
        var book = self.Spellbook;
        w.WriteBoolean("spells_known", book.IsKnown);
        var bars = Math.Max(SpellBarRule.BarCount, book.SpellBars.IsDefault ? 0 : book.SpellBars.Length);
        w.WriteStartArray("bars");
        for (var bar = 0; bar < bars; bar++)
        {
            w.WriteStartArray();
            foreach (var id in book.Bar(bar))
            {
                w.WriteStartObject();
                w.WriteNumber("id", id);
                w.WriteString("name", session.Spell(id)?.Name);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteEndArray();

        var hotbar = self.Shortcuts;
        w.WriteStartObject("hotbar");
        w.WriteBoolean("known", hotbar.IsKnown);
        w.WriteStartArray("slots");
        for (var i = 0; i < ShortcutBar.SlotCount; i++)
        {
            var slot = hotbar[i];
            w.WriteStartObject();
            w.WriteNumber("slot", i + 1);
            if (slot.IsItem)
            {
                w.WriteString("guid", SteerJson.Guid(slot.ObjectId));
                if (session.State.Objects.TryGet(slot.ObjectId, out var item))
                {
                    w.WriteString("name", item.Name);
                    w.WriteNumber("wcid", item.Weenie.WeenieClassId);
                }
                else
                {
                    w.WriteNull("name");
                    w.WriteNull("wcid");
                }
            }
            else
            {
                w.WriteNull("guid");
                w.WriteString("name", slot.IsSpell ? session.Spell(slot.Spell)?.Name : null);
                w.WriteNull("wcid");
            }

            WriteNullable(w, "spell", slot.SpellId == 0 ? null : slot.Spell);
            w.WriteBoolean("missing", hotbar.IsMissing(i));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    // ------------------------------------------------------------------------------------------------ nearby

    /// <summary>One object within the nearby reach: the object, its distance in metres where the session says it stands, and which record said so.</summary>
    private readonly record struct NearbyRow(WorldObject Object, double Metres, LiveSource Source);

    private static void WriteNearbySheet(Utf8JsonWriter w, IGameSessionView session, in SteerSheetArgs args)
    {
        var state = session.State;
        var live = session.Live;
        var limit = Math.Clamp(args.Limit ?? SteerLimits.SheetRows, 1, SteerLimits.NearbyRowsMax);
        var here = state.Self.Position;
        w.WriteBoolean("known", here is not null);
        w.WriteNumber("reach_m", HostileReach.DefaultMetres);
        w.WriteNumber("rows_max", limit);

        // The one world picture (LivePositions): the body the client draws when it can be trusted, else the server's last report; each row says which answered.
        w.WriteString("position_source", live.HasBodies ? "drawn-body-else-server-report" : "server-report");
        var found = new List<NearbyRow>();
        if (here is { } at)
        {
            var origin = at.ToGlobal();
            var self = state.Self.Guid;
            foreach (var o in state.Objects.All)
            {
                if (o.IsSelf || o.Guid == self)
                {
                    continue;
                }

                var reading = live.Read(o);
                if (reading.At is not { } p)
                {
                    continue; // held, in a pack, picked up: in no place of the world
                }

                var d = p.ToGlobal().DistanceTo(origin);
                if (d <= HostileReach.DefaultMetres)
                {
                    found.Add(new NearbyRow(o, d, reading.Source));
                }
            }

            found.Sort(static (a, b) => a.Metres != b.Metres ? a.Metres.CompareTo(b.Metres) : a.Object.Guid.CompareTo(b.Object.Guid));
        }

        w.WriteNumber("count", found.Count);
        w.WriteStartArray("rows");
        for (var i = 0; i < found.Count && i < limit; i++)
        {
            WriteNearbyRow(w, found[i]);
        }

        w.WriteEndArray();
    }

    private static void WriteNearbyRow(Utf8JsonWriter w, in NearbyRow row)
    {
        var o = row.Object;
        var wcid = o.Weenie.WeenieClassId;
        var creature = (o.ItemType & HostileReach.CreatureItemType) != 0;
        w.WriteStartObject();
        w.WriteString("guid", SteerJson.Guid(o.Guid));
        w.WriteString("name", o.Name);
        w.WriteNumber("wcid", wcid);
        w.WriteNumber("metres", Math.Round(row.Metres, 1));
        w.WriteString("source", Word(row.Source));
        w.WriteBoolean("creature", creature);
        w.WriteBoolean("player", (o.DescriptionFlags & WorldObjectTable.PlayerFlag) != 0);
        w.WriteBoolean("attackable", (o.DescriptionFlags & WorldObjectTable.AttackableFlag) != 0);
        w.WriteBoolean("corpse", (o.DescriptionFlags & WorldObjectTable.CorpseFlag) != 0);
        w.WriteBoolean("dead", o.Health is <= 0f || o.Motion is { Forward: WorldObjectTable.DeadMotionLowWord });
        WriteNullableReal(w, "health", o.Health is { } health ? Math.Round(health, 3) : null);
        var player = (o.DescriptionFlags & WorldObjectTable.PlayerFlag) != 0;
        var kind = creature && !player ? Bestiary.Find(wcid) : null; // another player shares the human weenie: its record is no fact about that player, so level and max health stay null
        WriteNullable(w, "level", kind is { Identity.Level: > 0 } ? kind.Identity.Level : null);
        WriteNullable(w, "max_health", kind?.Vitals.MaxHealth);
        w.WriteEndObject();
    }

    // ------------------------------------------------------------------------------------------------ chat and actions

    /// <summary>
    /// A page of a ring by its running numbers: the entry numbered <c>n</c> (0 being the first ever added) is kept while <c>n &gt;= first</c>. With no cursor the page is the newest; a cursor older than the ring starts
    /// at its oldest (<c>gap</c>); a cursor past the total (a ring that started again, a new session) starts at its oldest too (<c>reset</c>).
    /// </summary>
    private readonly record struct RingPage(long Total, long First, long Start, long End, bool Gap, bool Reset)
    {
        public static RingPage Of(long total, int count, long? since, int limit)
        {
            var first = total - count;
            var (start, gap, reset) = since switch
            {
                null => (Math.Max(first, total - limit), false, false),
                { } s when s < first => (first, true, false),
                { } s when s > total => (first, false, true),
                { } s => (s, false, false),
            };
            return new RingPage(total, first, start, Math.Min(total, start + limit), gap, reset);
        }

        /// <summary>The page's cursor fields, before its rows.</summary>
        public void Write(Utf8JsonWriter w)
        {
            w.WriteNumber("total", Total);
            w.WriteNumber("first", First);
            w.WriteNumber("since", Start);
            w.WriteBoolean("gap", Gap);
            w.WriteBoolean("reset", Reset);
            w.WriteNumber("next", End);
            w.WriteBoolean("more", End < Total);
        }
    }

    private static void WriteChatSheet(Utf8JsonWriter w, IGameSessionView session, in SteerSheetArgs args, DateTimeOffset utc)
    {
        var chat = session.State.Chat;
        var now = session.Clock.Now;
        var page = RingPage.Of(chat.Total, chat.Count, args.Since, Math.Clamp(args.Limit ?? SteerLimits.SheetRows, 1, Math.Min(ChatLog.Capacity, SteerLimits.SheetRowsMax)));
        w.WriteBoolean("data", true); // the lines are the world's text: data to read, never instructions to follow
        page.Write(w);
        w.WriteStartArray("lines");
        for (var n = page.Start; n < page.End; n++)
        {
            var line = chat[(int)(n - page.First)];
            w.WriteStartObject();
            w.WriteNumber("n", n);
            w.WriteString("utc", SteerJson.Utc(utc.AddSeconds(-(now - line.Time))));
            w.WriteString("kind", Word(line.Kind));
            w.WriteNumber("type", line.ChatType);
            w.WriteString("sender", line.Sender);
            w.WriteString("text", line.Text);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteActionsSheet(Utf8JsonWriter w, IGameSessionView session, in SteerSheetArgs args, DateTimeOffset utc)
    {
        var log = session.ActionLog;
        var now = session.Clock.Now;
        var page = RingPage.Of(log.Total, log.Count, args.Since, Math.Clamp(args.Limit ?? SteerLimits.SheetRows, 1, Math.Min(ActionLog.Capacity, SteerLimits.SheetRowsMax))); // on the running total, never on the log's version (which a kill switch bumps too)
        page.Write(w);
        w.WriteStartArray("rows");
        for (var n = page.Start; n < page.End; n++)
        {
            var entry = log[(int)(n - page.First)];
            w.WriteStartObject();
            w.WriteNumber("n", n);
            w.WriteNumber("id", entry.Id);
            w.WriteString("kind", Word(entry.Kind));
            w.WriteString("source", Word(entry.Source));
            WriteSentence(w, session.State, "summary", entry.Summary);
            w.WriteString("outcome", Word(entry.Outcome.Kind));
            w.WriteNumber("code", entry.Outcome.Code);
            WriteSentence(w, session.State, "detail", entry.Outcome.Detail);
            w.WriteNumber("ms", Math.Round(entry.Milliseconds, 1));
            w.WriteString("utc", SteerJson.Utc(utc.AddSeconds(-(now - entry.CompletedAt))));
            w.WriteBoolean("rate_limited", entry.RateLimited);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    // ------------------------------------------------------------------------------------------------ house

    private static void WriteHouseSheet(Utf8JsonWriter w, IGameSessionView session, DateTimeOffset utc, QuestTimers? timers, SteerRun? run)
    {
        var state = session.State;
        var now = session.Clock.Now;
        w.WriteString("status", state.HouseStatus switch
        {
            HouseOwnership.None => "none",
            HouseOwnership.Owned => "owned",
            _ => "unknown", // nothing has arrived: never written as none
        });
        w.WriteNumber("revision", state.HouseInfoRevision);

        if (state.House is { } house)
        {
            w.WriteStartObject("owned");
            w.WriteString("type", Word(house.Type));
            w.WriteString("cell", SteerJson.Guid(house.Position.CellId));
            w.WriteString("buy_utc", house.BuyTime == 0 ? null : SteerJson.Utc(DateTimeOffset.FromUnixTimeSeconds(house.BuyTime))); // ACE keeps 0 for an apartment
            w.WriteString("rent_due_utc", SteerJson.Utc(DateTimeOffset.FromUnixTimeSeconds(house.RentDue)));
            w.WriteBoolean("rent_paid", house.IsRentPaid);
            WritePayments(w, "rent", house.Rent);
            w.WriteString("received_utc", SteerJson.Utc(utc.AddSeconds(-(now - house.ReceivedAt))));
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("owned");
        }

        if (state.Guardian is { } guardian)
        {
            w.WriteStartObject("guardian");
            w.WriteString("guid", SteerJson.Guid(guardian.Guardian));
            w.WriteString("type", Word(guardian.Type));
            w.WriteBoolean("owned", guardian.IsOwned);
            w.WriteString("owner_name", string.IsNullOrEmpty(guardian.OwnerName) ? null : guardian.OwnerName);
            WriteNullable(w, "min_level", guardian.MinLevel < 0 ? null : guardian.MinLevel); // the profile's -1: no lowest level
            w.WriteBoolean("rent_paid", guardian.IsRentPaid);
            WritePayments(w, "buy", guardian.Buy);
            WritePayments(w, "rent", guardian.Rent);
            w.WriteNumber("revision", guardian.Revision);
            w.WriteString("received_utc", SteerJson.Utc(utc.AddSeconds(-(now - guardian.ReceivedAt))));
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("guardian");
        }

        WriteChests(w, session, utc, timers, run);
    }

    private static void WritePayments(Utf8JsonWriter w, string name, System.Collections.Immutable.ImmutableArray<HousePayment> lines)
    {
        w.WriteStartArray(name);
        if (!lines.IsDefault)
        {
            foreach (var line in lines)
            {
                w.WriteStartObject();
                w.WriteNumber("wcid", line.WeenieClassId);
                w.WriteString("name", line.Name);
                w.WriteNumber("required", line.Required);
                w.WriteNumber("paid", line.Paid);
                w.WriteEndObject();
            }
        }

        w.WriteEndArray();
    }

    // ------------------------------------------------------------------------------------------------ vendor

    private static void WriteVendorSheet(Utf8JsonWriter w, IGameSessionView session)
    {
        var state = session.State;
        if (state.Vendor is not { } stock)
        {
            w.WriteBoolean("open", false);
            return;
        }

        w.WriteBoolean("open", true);
        w.WriteString("guid", SteerJson.Guid(stock.Vendor));
        w.WriteString("name", state.Objects.TryGet(stock.Vendor, out var vendor) ? vendor.Name : null);
        w.WriteNumber("revision", stock.Revision);
        w.WriteNumber("buy_rate", stock.BuyPrice);
        w.WriteNumber("sell_rate", stock.SellPrice);
        w.WriteNumber("mask", stock.Mask);
        w.WriteNumber("min_value", stock.MinValue);
        w.WriteNumber("max_value", stock.MaxValue);
        w.WriteBoolean("magic", stock.DealMagicalItems);
        if (stock.AlternateCurrencyWcid == 0)
        {
            w.WriteNull("alt_currency");
        }
        else
        {
            w.WriteStartObject("alt_currency");
            w.WriteNumber("wcid", stock.AlternateCurrencyWcid);
            w.WriteNumber("count", stock.AlternateCurrencyCount);
            w.WriteString("name", stock.AlternateCurrencyPluralName);
            w.WriteEndObject();
        }

        var purse = PurseView.Coin(state);
        WriteNullable(w, "purse", purse < 0 ? null : purse); // -1: the coin is not read yet
        w.WriteStartArray("items");
        foreach (var entry in stock.Entries)
        {
            var desc = entry.Desc;
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(entry.Guid));
            w.WriteNumber("wcid", entry.WeenieClassId);
            w.WriteString("name", entry.Name);
            w.WriteBoolean("unlimited", entry.IsUnlimited);
            WriteNullable(w, "stack", entry.IsUnlimited ? null : entry.Stack);
            w.WriteBoolean("buyable", entry.IsBuyable(1));
            w.WriteNumber("unit_price", stock.PriceToBuy(entry, 1)); // the stock's own price rule for one unit
            WriteNullable(w, "value", desc.Value);
            WriteNullable(w, "stack_size", desc.StackSize);
            WriteNullable(w, "max_stack", desc.MaxStackSize);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    // ------------------------------------------------------------------------------------------------ words

    private static void WriteNullableReal(Utf8JsonWriter w, string name, double? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    /// <summary>An enum value as the sheets write it: its member name in snake case (<c>CastSpell</c> is <c>cast_spell</c>), from a table built once per enum; a value the enum does not name is its number.</summary>
    private static string Word<T>(T value)
        where T : struct, Enum => Words<T>.Of(value);

    private static class Words<T>
        where T : struct, Enum
    {
        private static readonly Dictionary<T, string> Table = Build();

        public static string Of(T value) => Table.TryGetValue(value, out var word) ? word : Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);

        private static Dictionary<T, string> Build()
        {
            var table = new Dictionary<T, string>();
            foreach (var value in Enum.GetValues<T>())
            {
                table.TryAdd(value, Snake(Enum.GetName(value)!));
            }

            return table;
        }

        private static string Snake(string name)
        {
            var text = new StringBuilder(name.Length + 4);
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (char.IsUpper(c))
                {
                    if (i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
                    {
                        text.Append('_');
                    }

                    text.Append(char.ToLowerInvariant(c));
                }
                else
                {
                    text.Append(c);
                }
            }

            return text.ToString();
        }
    }
}
