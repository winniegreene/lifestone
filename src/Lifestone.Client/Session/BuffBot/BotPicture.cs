using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>Where Koji carries an item.</summary>
public enum BotCarriedWhere
{
    /// <summary>In his main pack (a side pack or a focus sits there too).</summary>
    Main,

    /// <summary>In one of his side packs.</summary>
    Side,

    /// <summary>Worn or wielded.</summary>
    Worn,
}

/// <summary>What the server described an item with, which his examination of it does not carry: how it is drawn and where it is worn.</summary>
/// <param name="ItemType">Its ItemType.</param>
/// <param name="ValidLocations">The <c>EquipMask</c> bits it may be worn at, or 0.</param>
/// <param name="Priority">Its ClothingPriority (CoverageMask), or 0.</param>
/// <param name="IconId">Its icon, or 0.</param>
/// <param name="UnderlayId">Its icon underlay, or 0.</param>
/// <param name="OverlayId">Its icon overlay, or 0.</param>
/// <param name="UiEffects">Its UI effects word.</param>
public sealed record BotItemFace(uint ItemType, uint ValidLocations, uint Priority, uint IconId, uint UnderlayId, uint OverlayId, uint UiEffects);

/// <summary>One thing Koji carries, as his client's read model holds it.</summary>
/// <param name="Guid">Its object id.</param>
/// <param name="Wcid">Its weenie class id (0 when the read model has no description of it yet).</param>
/// <param name="Name">Its name, or null when the read model has no description of it yet.</param>
/// <param name="Stack">Its stack size (1 when it does not stack).</param>
/// <param name="Where">Where he carries it.</param>
/// <param name="Container">The side pack it is in (<see cref="BotCarriedWhere.Side"/>), else 0.</param>
/// <param name="IsPack">True for a side pack (a container): dropping or giving it would take everything in it.</param>
/// <param name="Burden">Its burden as the server described it, or null.</param>
/// <param name="Value">Its value in pyreals as the server described it, or null.</param>
/// <param name="Face">Its icon and where it is worn, or null while the read model has no description of it.</param>
public sealed record BotCarried(uint Guid, uint Wcid, string? Name, int Stack, BotCarriedWhere Where, uint Container, bool IsPack, int? Burden, long? Value, BotItemFace? Face = null);

/// <summary>The round in hand, for the picture.</summary>
/// <param name="For">The payer's name.</param>
/// <param name="Profile">The profile's key.</param>
/// <param name="Line">The line being cast (from 0).</param>
/// <param name="Lines">The profile's lines.</param>
public sealed record BotRoundView(string For, string Profile, int Line, int Lines);

/// <summary>One of his packs' item slots: the main pack (guid 0) or a side pack.</summary>
/// <param name="Guid">The side pack's object id, or 0 for the main pack.</param>
/// <param name="Name">Its name.</param>
/// <param name="Items">The items in it (a side pack or a focus in the main pack counts as one).</param>
/// <param name="Capacity">Its item slots (the server's ItemsCapacity), or null when it has not described it.</param>
public sealed record BotPackView(uint Guid, string Name, int Items, int? Capacity)
{
    /// <summary>Its free item slots, or null when its capacity is not known.</summary>
    public int? Free => Capacity is { } c ? Math.Max(0, c - Items) : null;
}

/// <summary>A vital's current and most.</summary>
/// <param name="Current">Now.</param>
/// <param name="Max">Its most.</param>
public readonly record struct BotVital(uint Current, uint Max);

/// <summary>Everything Koji's picture shows, read from his client once (<see cref="BotPicture"/>).</summary>
/// <param name="Self">His object id.</param>
/// <param name="Name">His name.</param>
/// <param name="Level">His level.</param>
/// <param name="AtUtc">When it was read.</param>
/// <param name="BootUtc">When his brain started (a new value means a new run).</param>
/// <param name="Stage">The brain's stage (start, post, idle, round, give, upkeep, order).</param>
/// <param name="Phase">The desk's phase (Idle, Busy, Leaving, Away).</param>
/// <param name="Rounds">Rounds completed in this run.</param>
/// <param name="Cell">The cell he stands in.</param>
/// <param name="MetresOffPost">How far he stands from his post.</param>
/// <param name="Health">His health, or null when unread.</param>
/// <param name="Stamina">His stamina, or null when unread.</param>
/// <param name="Mana">His mana, or null when unread.</param>
/// <param name="Round">The round in hand, or null.</param>
/// <param name="Ledger">His ledger: the materials counted from his pack and the payers' credits.</param>
/// <param name="Bank">His bank's notebook.</param>
/// <param name="MainFree">His main pack's free item slots.</param>
/// <param name="MainCapacity">His main pack's item slots.</param>
/// <param name="Items">Everything he carries.</param>
/// <param name="OrdersWaiting">Orders waiting for him to be free.</param>
/// <param name="OrderInHand">The order acting now, or null.</param>
/// <param name="Moving">How he is moving, in words (walking back to his post, being placed there), or null while he stands.</param>
/// <param name="Packs">His packs' item slots (the main pack first), or null when not read.</param>
/// <param name="Appraisals">His appraisal of each item he has examined, by object id (an item missing here is not appraised yet), or null.</param>
/// <param name="SpellName">A spell's name from the dat spell table, for the stats' spell lists, or null (the names are then null).</param>
public sealed record BotSnapshot(
    uint Self,
    string Name,
    int Level,
    DateTimeOffset AtUtc,
    DateTimeOffset BootUtc,
    string Stage,
    string Phase,
    int Rounds,
    uint Cell,
    double MetresOffPost,
    BotVital? Health,
    BotVital? Stamina,
    BotVital? Mana,
    BotRoundView? Round,
    BuffBotLedger Ledger,
    BotBank Bank,
    int MainFree,
    int MainCapacity,
    IReadOnlyList<BotCarried> Items,
    int OrdersWaiting,
    string? OrderInHand,
    string? Moving = null,
    IReadOnlyList<BotPackView>? Packs = null,
    IReadOnlyDictionary<uint, Lifestone.Client.Session.Contracts.Appraisal>? Appraisals = null,
    Func<uint, string?>? SpellName = null)
{
    // Count his own supplies from the live pack. The ledger can still describe the previous login.
    internal int OwnCount(uint wcid) => Items.Where(i => i.Wcid == wcid && Bank.OfItem(i.Guid) is null).Sum(i => i.Stack);

    internal int? OpeningTapers { get; init; }
}

/// <summary>
/// Koji's two picture files (docs/bot-orders.md section 4): <see cref="StatusFile"/>, written every <see cref="BotOrderDesk.PictureSeconds"/> while his desk is open, and <see cref="InventoryFile"/>, written when what he
/// carries changes (its <c>version</c> rises, and the status names it). Both are text built here; the host writes them.
/// </summary>
public static class BotPicture
{
    /// <summary>The status file's name in his desk folder.</summary>
    public const string StatusFile = "status.json";

    /// <summary>The inventory file's name in his desk folder.</summary>
    public const string InventoryFile = "inventory.json";

    /// <summary>The kind of an item, as the inventory names it.</summary>
    /// <param name="item">The item.</param>
    /// <param name="bank">His notebook.</param>
    public static string KindOf(BotCarried item, BotBank bank)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(bank);
        return item.Where == BotCarriedWhere.Worn ? "worn"
            : item.IsPack ? "pack"
            : bank.OfItem(item.Guid) is not null ? "banked"
            : item.Wcid is BuffBotWire.TaperWcid or BuffBotWire.FeeWcid or BotKit.PyrealWcid or BotKit.NoteWcid ? "material"
            : "other";
    }

    /// <summary>The status file's text.</summary>
    /// <param name="s">The snapshot.</param>
    /// <param name="open">True while the desk takes orders; false in the last picture of a run.</param>
    /// <param name="closedWhy">Why it closed, when it did.</param>
    /// <param name="inventoryVersion">The inventory file's version.</param>
    public static string Status(BotSnapshot s, bool open, string? closedWhy, long inventoryVersion)
    {
        ArgumentNullException.ThrowIfNull(s);
        return SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("v", BotOrders.Version);
            w.WriteString("at_utc", SteerJson.Utc(s.AtUtc));
            w.WriteString("boot_utc", SteerJson.Utc(s.BootUtc));
            w.WriteNumber("process_id", Environment.ProcessId);
            w.WriteStartObject("desk");
            w.WriteBoolean("open", open);
            if (closedWhy is not null)
            {
                w.WriteString("closed_why", closedWhy);
            }

            w.WriteStartArray("kinds");
            foreach (var k in BotOrderKinds.All)
            {
                w.WriteStringValue(k);
            }

            w.WriteEndArray();
            w.WriteNumber("waiting", s.OrdersWaiting);
            if (s.OrderInHand is null)
            {
                w.WriteNull("in_hand");
            }
            else
            {
                w.WriteString("in_hand", s.OrderInHand);
            }

            w.WriteEndObject();
            w.WriteStartObject("character");
            w.WriteString("guid", SteerJson.Guid(s.Self));
            w.WriteString("name", s.Name);
            w.WriteNumber("level", s.Level);
            w.WriteEndObject();
            w.WriteString("stage", s.Stage);
            w.WriteString("doing", Doing(s));
            w.WriteString("phase", s.Phase);
            w.WriteNumber("rounds", s.Rounds);
            if (s.Moving is null)
            {
                w.WriteNull("moving");
            }
            else
            {
                w.WriteString("moving", s.Moving);
            }
            w.WriteStartObject("place");
            w.WriteString("cell", SteerJson.Guid(s.Cell));
            if (double.IsFinite(s.MetresOffPost))
            {
                w.WriteNumber("metres_off_post", Math.Round(s.MetresOffPost, 1));
            }
            else
            {
                w.WriteNull("metres_off_post"); // no position read yet
            }
            w.WriteEndObject();
            w.WriteStartObject("vitals");
            Vital(w, "health", s.Health);
            Vital(w, "stamina", s.Stamina);
            Vital(w, "mana", s.Mana);
            w.WriteEndObject();
            if (s.Round is { } r)
            {
                w.WriteStartObject("round");
                w.WriteString("for", r.For);
                w.WriteString("profile", r.Profile);
                w.WriteNumber("line", r.Line);
                w.WriteNumber("lines", r.Lines);
                w.WriteEndObject();
            }
            else
            {
                w.WriteNull("round");
            }

            w.WriteStartObject("ledger");
            w.WriteNumber("tapers", s.Ledger.Tapers);
            w.WriteNumber("scarabs", s.Ledger.Scarabs);
            w.WriteNumber("pyreals", s.Ledger.Pyreals);

            // His kit's own lines (BuffBotWire): under RestockUnder tapers he walks to the shop and buys up to RestockTo; ScarabKeep scarabs are his own keep; a round costs a credit from FeeLevel.
            w.WriteNumber("tapers_restock_under", BuffBotWire.RestockUnder);
            w.WriteNumber("tapers_restock_to", BuffBotWire.RestockTo);
            w.WriteNumber("opening_tapers", s.OpeningTapers ?? s.OwnCount(BuffBotWire.TaperWcid));
            w.WriteNumber("kit_notes", s.OwnCount(BotKit.NoteWcid));
            w.WriteNumber("kit_notes_target", BotKit.NoteCount);
            w.WriteBoolean("tapers_low", s.Ledger.Tapers < BuffBotWire.RestockUnder);
            w.WriteNumber("scarab_keep", BuffBotWire.ScarabKeep);
            w.WriteNumber("fee_level", BuffBotWire.FeeLevel);
            w.WriteStartArray("payers");
            foreach (var p in s.Ledger.Payers.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Guid))
            {
                w.WriteStartObject();
                w.WriteString("guid", SteerJson.Guid(p.Guid));
                w.WriteString("name", p.Name);
                w.WriteNumber("credits", p.Credits);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteStartObject("bank");
            w.WriteNumber("held", s.Bank.Count);
            w.WriteStartArray("by_giver");
            foreach (var giver in s.Bank.Entries.GroupBy(e => e.Giver).OrderBy(g => g.Key))
            {
                w.WriteStartObject();
                w.WriteString("guid", SteerJson.Guid(giver.Key));
                w.WriteString("name", giver.OrderByDescending(e => e.GivenUtc).First().GiverName);
                w.WriteNumber("pieces", giver.Count());
                w.WriteStartArray("held");
                foreach (var e in giver.OrderBy(e => e.Number))
                {
                    w.WriteStartObject();
                    w.WriteNumber("number", e.Number);
                    w.WriteString("name", e.Name);
                    w.WriteString("item", SteerJson.Guid(e.Item));
                    w.WriteString("inscription", e.Inscription);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteStartObject("pack");
            w.WriteNumber("main_free", s.MainFree);
            w.WriteNumber("main_capacity", s.MainCapacity);
            w.WriteNumber("items", s.Items.Count);
            w.WriteNumber("burden", s.Items.Sum(i => (long)(i.Burden ?? 0)));
            w.WriteNumber("inventory_version", inventoryVersion);
            w.WritePropertyName("packs");
            WritePacks(w, s);
            w.WriteEndObject();
            w.WriteEndObject();
        });
    }

    /// <summary>What he is doing, in a few words: the round in hand and for whom, an order, a give, a walk, his own upkeep, or idle at his post.</summary>
    /// <param name="s">The snapshot.</param>
    public static string Doing(BotSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var c = System.Globalization.CultureInfo.InvariantCulture;
        if (s.Round is { } r)
        {
            return string.Create(c, $"buffing {r.For}: '{r.Profile}', line {Math.Min(r.Line + 1, r.Lines)} of {r.Lines}");
        }

        if (s.Moving is { } moving)
        {
            return moving;
        }

        return s.Stage switch
        {
            "order" => "acting on an order: " + (s.OrderInHand ?? "?"),
            "give" => "giving a banked piece back",
            "upkeep" => "renewing his own buffs",
            "start" => "starting",
            "done" => "his run has ended",
            _ => s.Phase switch
            {
                "Leaving" or "Away" => "away from his post",
                _ => "idle at his post",
            },
        };
    }

    private static void WritePacks(Utf8JsonWriter w, BotSnapshot s)
    {
        w.WriteStartArray();
        foreach (var p in s.Packs ?? [new BotPackView(0, "main pack", s.MainCapacity - s.MainFree, s.MainCapacity)])
        {
            w.WriteStartObject();
            if (p.Guid == 0)
            {
                w.WriteNull("guid");
            }
            else
            {
                w.WriteString("guid", SteerJson.Guid(p.Guid));
            }

            w.WriteString("name", p.Name);
            w.WriteNumber("items", p.Items);
            if (p.Capacity is { } capacity)
            {
                w.WriteNumber("capacity", capacity);
                w.WriteNumber("free", p.Free!.Value);
            }
            else
            {
                w.WriteNull("capacity");
                w.WriteNull("free");
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>The inventory's items as text, without a time, so two reads of an unchanged pack compare equal.</summary>
    /// <param name="s">The snapshot.</param>
    public static string Items(BotSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return SteerJson.Text(w => WriteItems(w, s));
    }

    /// <summary>
    /// What the inventory file says, in brief: each item's id, name, stack, place, kind, bank entry, appraisal's sequence and face, and the packs' slots. It changes exactly when the file's text would (but its time), and is far
    /// cheaper than the file, so the desk builds the file only when it changes.
    /// </summary>
    /// <param name="s">The snapshot.</param>
    public static string Signature(BotSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var b = new System.Text.StringBuilder(s.Items.Count * 48);
        foreach (var i in s.Items)
        {
            var seq = s.Appraisals is { } a && a.TryGetValue(i.Guid, out var appraisal) ? appraisal.Sequence : -1;
            var e = s.Bank.OfItem(i.Guid);
            b.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i.Guid:X8}|{i.Wcid}|{i.Name}|{i.Stack}|{i.Where}|{i.Container:X8}|{i.IsPack}|{i.Burden}|{i.Value}|{e?.Number}|{e?.Giver}|{seq}|{i.Face?.GetHashCode()};");
        }

        foreach (var p in s.Packs ?? [])
        {
            b.Append(System.Globalization.CultureInfo.InvariantCulture, $"P{p.Guid:X8}|{p.Name}|{p.Items}|{p.Capacity};");
        }

        return b.Append(System.Globalization.CultureInfo.InvariantCulture, $"M{s.MainFree}|{s.MainCapacity}").ToString();
    }

    /// <summary>The inventory file's text.</summary>
    /// <param name="s">The snapshot.</param>
    /// <param name="version">The inventory's version (it rises when the items change).</param>
    public static string Inventory(BotSnapshot s, long version)
    {
        ArgumentNullException.ThrowIfNull(s);
        return SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("v", BotOrders.Version);
            w.WriteString("at_utc", SteerJson.Utc(s.AtUtc));
            w.WriteNumber("version", version);
            w.WriteStartObject("character");
            w.WriteString("guid", SteerJson.Guid(s.Self));
            w.WriteString("name", s.Name);
            w.WriteEndObject();
            w.WritePropertyName("packs");
            WritePacks(w, s);
            w.WriteStartObject("totals");
            w.WriteNumber("items", s.Items.Count);
            w.WriteNumber("burden", s.Items.Sum(i => (long)(i.Burden ?? 0)));
            w.WriteNumber("tapers", s.Items.Where(i => i.Wcid == BuffBotWire.TaperWcid).Sum(i => i.Stack));
            w.WriteNumber("scarabs", s.Items.Where(i => i.Wcid == BuffBotWire.FeeWcid).Sum(i => i.Stack));
            w.WriteNumber("pyreals", s.Items.Where(i => i.Wcid == BotKit.PyrealWcid).Sum(i => (long)i.Stack));
            w.WriteNumber("banked", s.Items.Count(i => s.Bank.OfItem(i.Guid) is not null));
            w.WriteNumber("appraised", s.Items.Count(i => s.Appraisals?.ContainsKey(i.Guid) == true));
            w.WriteEndObject();
            w.WritePropertyName("items");
            WriteItems(w, s);
            w.WriteEndObject();
        });
    }

    private static void WriteItems(Utf8JsonWriter w, BotSnapshot s)
    {
        w.WriteStartArray();
        foreach (var i in s.Items.OrderBy(i => i.Where).ThenBy(i => i.Container).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Guid))
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(i.Guid));
            if (i.Name is null)
            {
                w.WriteNull("name");
            }
            else
            {
                w.WriteString("name", i.Name);
            }

            w.WriteNumber("wcid", i.Wcid);
            w.WriteNumber("stack", i.Stack);
            w.WriteString("where", i.Where switch { BotCarriedWhere.Worn => "worn", BotCarriedWhere.Side => "side", _ => "main" });
            if (i.Container != 0)
            {
                w.WriteString("container", SteerJson.Guid(i.Container));
            }

            w.WriteString("kind", KindOf(i, s.Bank));
            if (i.Burden is { } burden)
            {
                w.WriteNumber("burden", burden);
            }

            if (i.Value is { } value)
            {
                w.WriteNumber("value", value);
            }

            if (i.Face is { } face)
            {
                w.WriteNumber("item_type", face.ItemType);
                w.WriteNumber("valid_locations", face.ValidLocations);
                w.WriteNumber("priority", face.Priority);
                w.WriteStartObject("icon");
                w.WriteNumber("id", face.IconId);
                w.WriteNumber("underlay", face.UnderlayId);
                w.WriteNumber("overlay", face.OverlayId);
                w.WriteNumber("type", face.ItemType);
                w.WriteNumber("effects", face.UiEffects);
                w.WriteEndObject();
            }

            if (s.Bank.OfItem(i.Guid) is { } e)
            {
                w.WriteStartObject("banked");
                w.WriteNumber("number", e.Number);
                w.WriteString("giver", e.GiverName);
                w.WriteString("giver_guid", SteerJson.Guid(e.Giver));
                w.WriteString("given_utc", SteerJson.Utc(new DateTimeOffset(DateTime.SpecifyKind(e.GivenUtc, DateTimeKind.Utc))));
                w.WriteString("inscription", e.Inscription);
                w.WriteEndObject();
            }

            if (s.Appraisals is { } appraisals && appraisals.TryGetValue(i.Guid, out var appraisal))
            {
                w.WriteBoolean("appraised", true);
                w.WritePropertyName("stats");
                BotItemStats.Write(w, appraisal, s.SpellName ?? (_ => null));
            }
            else
            {
                w.WriteBoolean("appraised", false); // he has not examined it yet: his client does, one item at a time, while he is idle
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void Vital(Utf8JsonWriter w, string name, BotVital? v)
    {
        if (v is not { } value)
        {
            w.WriteNull(name);
            return;
        }

        w.WriteStartArray(name);
        w.WriteNumberValue(value.Current);
        w.WriteNumberValue(value.Max);
        w.WriteEndArray();
    }
}
