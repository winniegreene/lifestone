using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// The equip row (docs/instructions.md section 16, S5 item 6): wears one held item, named by its guid (<c>equip 0x&lt;guid&gt;</c>, the named copy on the compiled step) or its weenie (<c>equip &lt;wcid&gt;</c>: the first held unworn copy,
/// logged with its guid, <c>TODO(m7-equip-best-copy)</c>). <c>equip 0x&lt;guid&gt; pin</c> (<c>pin=yes</c>) also pins the piece: the runner claims the pin at the item's ask (<see cref="PinOf"/>). <c>best</c> is
/// <c>TODO(m7-instr-equip-best)</c> (the gear pass's choice) and a weenie with a pin <c>TODO(m7-instr-pin-wcid)</c>: both refused not built.
/// <list type="bullet">
/// <item>Before, at the take, the facts in order: <c>not-held</c>; <c>not-wearable</c> (no valid location and not a caster); <c>cant-wield:&lt;token&gt;</c>, a wield requirement ACE refuses (<see cref="SelfEquipJudge.WieldUnmetNamed"/>);
/// <c>slot-pinned</c> (a model's order that would take off a pinned piece) and <c>pack-full</c> (more take-offs than the main pack's free slots), both <see cref="CompiledWearGuard.Judge"/>'s, the quest station's one guard, read again
/// at the wear step.</item>
/// <item>The risks (the owner's ruling 5: an order may order anything; each is a warning on the item's result, <see cref="Warnings"/>): <c>cant-wield:unappraised</c> and <c>cant-wield:unread</c> (a requirement not read: the server
/// answers the wield); <c>slot-pinned:0x&lt;guid&gt;</c> for a pinned take-off of a person's line (<see cref="ErrandItem.Person"/>: a person's wear wins); <c>keeps-great-cantrip:0x&lt;guid&gt;</c> for each take-off the great-cantrip
/// rule would keep on, named with its cantrips; <c>held-back</c> (a caster whose wield did not land earlier this run). An unmet activation requirement is a note in the plan (worn, its spells stay off).</item>
/// <item>Already and the proof: the guid is worn, or any held copy of the weenie is.</item>
/// <item>The plan: one wear, its held copy named (<see cref="ErrandStepPlan.ItemGuid"/>); a weenie no copy of which is held (an earlier buy or get of the order brings it, <see cref="BroughtBy"/>) is a wear of no named copy, whose step
/// wears the first held unworn copy and reads its wield requirements and the guard there, by the take's rules (<see cref="CompiledWearGuard.WieldOf"/>).</item>
/// </list>
/// </summary>
public sealed class Equip : IErrandKind, IErrandWarnings
{
    /// <summary>The one instance.</summary>
    public static Equip Instance { get; } = new();

    /// <summary>The line word that pins the piece an equip wears (<c>equip 0x&lt;guid&gt; pin</c>).</summary>
    public const string PinWord = "pin";

    /// <summary>
    /// The equip row's binder: <c>{"do":"equip","guid":"0x..."}</c> to <c>equip 0x...</c>, <c>{"do":"equip","wcid":W}</c> to <c>equip W</c>, with <c>pin=yes</c> the word <c>pin</c> after it, then the line's check (a weenie with a
    /// pin is not built).
    /// </summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        var guid = InstructionKinds.Text(item, "guid");
        var wcid = item.TryGetProperty("wcid", out var w) && w.ValueKind != JsonValueKind.Null;
        if ((guid is null) == !wcid)
        {
            return InstructionKinds.Bad("equip names one of guid or wcid");
        }

        var word = guid is not null && InstructionKinds.GuidArg(guid) is { } g ? string.Create(CultureInfo.InvariantCulture, $"0x{g:X8}") : guid ?? Buy.Word(item, "wcid");
        var pin = InstructionKinds.Text(item, "pin") == "yes";
        var (until, fault) = UntilOf(item);
        if (fault is not null || (!until.Forever && !pin))
        {
            return new InstructionBind(null, fault is null ? "bad-args" : PinAsk.BadUntil, fault ?? "until_level and until_hours are a pin's lifetime: they take pin=yes");
        }

        string[] words = pin ? [word, PinWord, .. until.LineWords] : [word];
        return LineRefusal(words) ?? InstructionKinds.Line("equip " + string.Join(' ', words));
    }

    /// <summary>A pin's lifetime as an equip item names it (<c>until_level</c>, <c>until_hours</c>), forever when neither, or the fault in words.</summary>
    private static (PinAsk Ask, string? Fault) UntilOf(JsonElement item)
    {
        var hasLevel = item.TryGetProperty("until_level", out var level) && level.ValueKind != JsonValueKind.Null;
        var hasHours = item.TryGetProperty("until_hours", out var hours) && hours.ValueKind != JsonValueKind.Null;
        if (hasLevel && (level.ValueKind != JsonValueKind.Number || !level.TryGetInt32(out _)))
        {
            return (default, "until_level must be a whole number");
        }

        if (hasHours && hours.ValueKind != JsonValueKind.Number)
        {
            return (default, "until_hours must be a number");
        }

        var ask = new PinAsk(hasLevel ? level.GetInt32() : null, hasHours ? hours.GetDouble() : null);
        return ask.Fault() is { } fault ? (default, fault) : (ask, null);
    }

    /// <summary>
    /// The equip row's check over a chat line's arguments (one guid or weenie class id, a guid with <c>pin</c> after it and a lifetime after that, <c>until level N</c> or <c>for N h</c>; <c>best</c> and a weenie with <c>pin</c> are
    /// not built), or null. Whether it is held is live: the take's; whether the level is above hers is read when the pin is claimed.
    /// </summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args is ["best"])
        {
            return new InstructionBind(null, "not-built", "TODO(m7-instr-equip-best): the best held piece is the gear pass's to choose; name a held guid or a weenie class id; nothing was done");
        }

        if (args is [var named, var pin, ..] && string.Equals(pin, PinWord, StringComparison.OrdinalIgnoreCase) && InstructionKinds.GuidArg(named) is null && InstructionKinds.WcidArg(named) is not null)
        {
            return new InstructionBind(null, "not-built", "TODO(m7-instr-pin-wcid): a weenie names no one copy, and which copy is worn is known only at the step; pin a held guid; nothing was done");
        }

        if (args is [var g, var p, ..] && string.Equals(p, PinWord, StringComparison.OrdinalIgnoreCase) && InstructionKinds.GuidArg(g) is not null && PinAsk.Read(Tail(args)).Fault is { } fault)
        {
            return new InstructionBind(null, PinAsk.BadUntil, fault + "; nothing was done");
        }

        return (args is [var one] && (InstructionKinds.GuidArg(one) is not null || InstructionKinds.WcidArg(one) is not null)) || PinOf(args) is not null
            ? null
            : InstructionKinds.Bad("equip takes one held item: its guid (0x80001234) or its weenie class id; a guid may be followed by pin, and pin by until level N or for N h");
    }

    /// <summary>
    /// The guid an equip line pins (<c>equip 0x&lt;guid&gt; pin</c>: its words <c>[0x&lt;guid&gt;, pin]</c>), or null for any other words. The runner claims the pin from it at the item's ask (docs/instructions.md section 4, "Pins and keeps"),
    /// so it never reads the take's code. A weenie class id with <c>pin</c> names no one copy, so it pins nothing.
    /// </summary>
    /// <param name="args">The words after the command.</param>
    public static uint? PinOf(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args is [var guid, var word, ..] && string.Equals(word, PinWord, StringComparison.OrdinalIgnoreCase) && PinAsk.Read(Tail(args)).Fault is null ? InstructionKinds.GuidArg(guid) : null;
    }

    /// <summary>The lifetime an equip line's pin asks (<c>equip 0x&lt;guid&gt; pin until level 60</c>, <c>... pin for 6 h</c>); forever for a pin with none, and for every other line.</summary>
    /// <param name="args">The words after the command.</param>
    public static PinAsk PinUntilOf(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return PinOf(args) is not null ? PinAsk.Read(Tail(args)).Ask : default;
    }

    /// <summary>The words after an equip line's guid and <c>pin</c>.</summary>
    private static string[] Tail(IReadOnlyList<string> args) => [.. args.Skip(2)];

    /// <inheritdoc />
    public ErrandRefusal? Before(OrderTurn turn, ErrandItem item) => Judge(turn, item).Refusal;

    /// <inheritdoc />
    /// <remarks>Read after <see cref="Before"/> passed; none when it refuses.</remarks>
    public IReadOnlyList<string> Warnings(OrderTurn turn, ErrandItem item) => Judge(turn, item) is { Refusal: null } judged ? judged.Warnings : [];

    /// <summary>
    /// The earlier item of the order's segment that brings the weenie an <c>equip &lt;wcid&gt;</c> line names (a buy or a get of it), or null: then the take leaves the equip's <c>not-held</c> to its wear step, which wears the first
    /// held unworn copy and stops <c>wear:not-held</c> when none came. An equip by guid names one held copy: it must be held at the take (null). The rule of every row is <see cref="Buy.BroughtBy"/>.
    /// </summary>
    /// <param name="item">The equip item.</param>
    /// <param name="earlier">The items before it in its segment, in order.</param>
    public static string? BroughtBy(ErrandItem item, IEnumerable<ErrandItem> earlier)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Do == "equip" ? Buy.BroughtBy(item, earlier) : null;
    }

    /// <summary>The take's one read (see the class): the first fact that refuses, else the risks the order runs past.</summary>
    private static (ErrandRefusal? Refusal, IReadOnlyList<string> Warnings) Judge(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        var c = CultureInfo.InvariantCulture;
        if (Buy.AsRefusal(LineRefusal(item.Args)) is { } bad)
        {
            return (bad, []);
        }

        if (Worn(turn, item, "already") is not null)
        {
            return (null, []);
        }

        var state = turn.State;
        if (Piece(state, item.Args) is not { } guid || !state.Self.Inventory.Contains(guid) || !state.Objects.TryGet(guid, out var piece))
        {
            return (new ErrandRefusal("not-held", $"she holds no {item.Args[0]} (PlayerInventory.Find: the main pack, the side packs, the worn pieces)"), []);
        }

        var name = string.Create(c, $"'{piece.Name}' 0x{guid:X8}");
        var valid = piece.Weenie.ValidLocations ?? 0;
        var caster = (piece.ItemType & SelfEquipJudge.CasterType) != 0;
        if (valid == 0 && !caster)
        {
            return (new ErrandRefusal("not-wearable", $"{name} names no valid location and is no caster: nothing to wear"), []);
        }

        var warnings = new List<string>();
        var wield = CompiledWearGuard.WieldOf(state, guid, name); // the wear step's one wield read, read at the take
        if (wield.Refusal is { } cant)
        {
            return (new ErrandRefusal(cant, wield.Detail!), []);
        }

        if (wield.Warning is { } unread)
        {
            warnings.Add(unread);
        }

        var guard = CompiledWearGuard.Judge(state, turn.Ground, turn.Context.Spells, guid, personWear: item.Person); // the wear step's one guard, read at the take
        if (guard.Refusal is { } refused)
        {
            return (new ErrandRefusal(refused, guard.Why), []);
        }

        warnings.AddRange(guard.PinWarnings);
        warnings.AddRange(guard.KeptWarnings());
        if (caster && Wardrobe.For(state).HeldBack.IsHeldBack(guid, out var why))
        {
            warnings.Add($"held-back: {name} is held back for the run (its wield did not land before: {why}); it is wielded as the order asks");
        }

        return (null, warnings);
    }

    /// <inheritdoc />
    public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => Worn(turn, item, "already");

    /// <inheritdoc />
    public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        var state = turn.State;
        var c = CultureInfo.InvariantCulture;
        if (Piece(state, item.Args) is not { } guid || !state.Objects.TryGet(guid, out var piece))
        {
            if (item.Args is [var word] && InstructionKinds.GuidArg(word) is null && InstructionKinds.WcidArg(word) is { } brought)
            {
                // no copy held at the take: an earlier item of the order brings it (BroughtBy); the step wears the first held unworn copy and reads the guard there
                var ware = new QuestThing(brought, ItemSources.NameOf(brought) ?? string.Create(c, $"weenie {brought}"));
                return [new ErrandStepPlan(QuestStepKind.Wear, $"wear {ware.Name}", null, null, ware, null, Go.Nothing, string.Create(c, $"weenie {brought}: no copy held at the take, so the step wears the first held unworn copy (TODO(m7-equip-best-copy): copies of one weenie are not ranked)"))];
            }

            return [];
        }


        var wcid = piece.Weenie.WeenieClassId;
        var fact = InstructionKinds.GuidArg(item.Args[0]) is not null
            ? string.Create(c, $"the held guid 0x{guid:X8}, its weenie class {wcid} read from the inventory at the take")
            : string.Create(c, $"the first held unworn copy of weenie {wcid}, 0x{guid:X8} (TODO(m7-equip-best-copy): copies of one weenie are not ranked)");
        if (state.Appraisals.TryGet(guid, out var appraisal) && !appraisal.IsNotFound && SelfEquipJudge.ActivationUnmet(appraisal, new QualitiesSkills(state.Self.Qualities)) is { } off)
        {
            fact += $"; a note: {off} (worn, its spells stay off)";
        }

        var thing = new QuestThing(wcid, piece.Name ?? "?");
        return [new ErrandStepPlan(QuestStepKind.Wear, string.Create(c, $"wear {thing.Name} (0x{guid:X8})"), null, null, thing, null, Go.Nothing, fact, ItemGuid: guid)];
    }

    /// <inheritdoc />
    public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => Worn(turn, item, "done");

    /// <summary>The held copy the line names: its guid, or the first held unworn copy of its weenie (the main pack, the side packs, in their order), or null.</summary>
    private static uint? Piece(GameState state, IReadOnlyList<string> args)
    {
        if (args.Count != 1 && PinOf(args) is null)
        {
            return null;
        }

        if (InstructionKinds.GuidArg(args[0]) is { } guid)
        {
            return guid;
        }

        if (InstructionKinds.WcidArg(args[0]) is not { } wcid)
        {
            return null;
        }

        var held = new List<uint>();
        GearInventory.Collect(state, held);
        foreach (var g in held)
        {
            if (state.Objects.TryGet(g, out var o) && o.Weenie.WeenieClassId == wcid && state.Self.Inventory.Find(g).Kind != InventoryPlaceKind.Equipped)
            {
                return g;
            }
        }

        return null;
    }

    /// <summary>The evidence that the line's piece is worn (its guid, or any held copy of its weenie), or null.</summary>
    private static ErrandEvidence? Worn(OrderTurn turn, ErrandItem item, string name)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        var state = turn.State;
        var c = CultureInfo.InvariantCulture;
        if (item.Args.Count != 1 && PinOf(item.Args) is null)
        {
            return null;
        }

        if (InstructionKinds.GuidArg(item.Args[0]) is { } guid)
        {
            return state.Self.Inventory.TryGetEquipped(guid, out var worn) && worn.Location != 0 ? new ErrandEvidence(name, string.Create(c, $"0x{guid:X8} is worn at 0x{worn.Location:X8}")) : null;
        }

        if (InstructionKinds.WcidArg(item.Args[0]) is not { } wcid)
        {
            return null;
        }

        foreach (var e in state.Self.Inventory.Equipped)
        {
            if (e.Location != 0 && state.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == wcid)
            {
                return new ErrandEvidence(name, string.Create(c, $"a copy of weenie {wcid}, 0x{e.Guid:X8}, is worn at 0x{e.Location:X8}"));
            }
        }

        return null;
    }
}
