using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// The instruction registry (docs/instructions.md section 3): one row per kind an <c>instruct</c> item may name in its <c>do</c>. The rows are public because the MCP runs the same reading (<see cref="InstructBody.Read"/>) before it writes
/// an order. The built rows bind to the chat commands the runner takes (the command registry), so the chat and an instruction act by one path; the town errands (go, get, buy, equip, use, give) also carry their live halves
/// (<see cref="InstructionKind.Errand"/>). The hunt, villa, retrieve and discard rows bind their lines through their own binders (<see cref="Kinds.Hunt"/>, <see cref="Kinds.Villa"/>, <see cref="Kinds.Storage"/>) and have no
/// errand half: their live halves are the scenario's takes. The roles of retrieve and discard (<see cref="InstructionKind.Roles"/>) name one role: the owner's. No row is a stub now; a stub row (<see cref="InstructionKind.Todo"/>) would be refused <c>not-built</c> with its TODO.
/// The refusals a row lists are facts the order cannot run against; a risk an order runs past is a warning in its item's report, never a refusal (the owner's ruling 5, docs/instructions.md), and is not declared on the row.
/// </summary>
public static partial class InstructionKinds
{
    /// <summary>The registry's version: the live picture writes it (<c>registry.version</c>). Raised by hand when a row's name, arguments or binding change.</summary>
    public const int Version = 11;

    /// <summary>
    /// The refusals every job item may meet beside its own: the kill switch, a person's stop, the envelope's guard, the queue's cap, the same intent queued, a stub; and from M7 slice S4 the game's restart since the picture the
    /// order was written from (<c>guard-boot</c>) and the end of the order it waits for (<c>dependency-failed:&lt;id&gt;</c>, <c>dependency-unknown:&lt;id&gt;</c>).
    /// </summary>
    private static readonly string[] JobRefusals = ["bad-args", "kill-switch", "person-stopped", "guard-character", "guard-level", "guard-ground", "queue-full", "same-intent:<id>", "not-built", "guard-boot", "dependency-failed:<id>", "dependency-unknown:<id>"];

    /// <summary>The chat command that starts a quest at a step: an item of the quest row binds to it when it names <c>from_step</c>.</summary>
    private const string QuestStepCommand = "quest-step";

    /// <summary>The refusals of a scenario order (the run's <c>AskOrder</c>) and of the runner's default check (the dial must be running).</summary>
    private static readonly string[] OrderRefusals = ["not-running", "stopping", "busy"];

    private const InstructionRoles Directors = InstructionRoles.Director | InstructionRoles.Owner;

    private static readonly Lazy<IReadOnlyList<InstructionKind>> Rows = new(Build);

    private static readonly Lazy<Dictionary<string, InstructionKind>> ByName = new(static () => Rows.Value.ToDictionary(k => k.Name, StringComparer.Ordinal));

    private static readonly Lazy<Dictionary<string, InstructionKind>> ByCommand = new(static () => Rows.Value.GroupBy(k => k.Command, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));

    /// <summary>Every kind, built first, in the help's order.</summary>
    public static IReadOnlyList<InstructionKind> All => Rows.Value;

    /// <summary>The kind named <paramref name="name"/> (exactly, as an item's <c>do</c> names it), or null.</summary>
    /// <param name="name">The name.</param>
    public static InstructionKind? Find(string name) => ByName.Value.GetValueOrDefault(name ?? string.Empty);

    /// <summary>
    /// The row whose chat command is <paramref name="command"/> (<see cref="InstructionKind.Command"/>; <c>quest-step</c> is the quest row), or null (M7 slice S4: what a resumed entry reads first is its row's, found from its
    /// command's name).
    /// </summary>
    /// <param name="command">The chat command's name, aliases resolved (the command registry's <c>Spec.Name</c>).</param>
    public static InstructionKind? ForCommand(string command) => ByCommand.Value.GetValueOrDefault(command == QuestStepCommand ? "quest" : command ?? string.Empty);

    private static IReadOnlyList<InstructionKind> Build()
    {
        ArgSpec[] none = [];
        string[] trip = [.. JobRefusals, .. OrderRefusals];
        string[] task = [.. JobRefusals, "wrong-mode", "seat-rate", "task-refused"];
        return
        [
            // Built: each binds to the chat line its command takes; the runner's checks act on it.
            Job("trip", "logistics", none, "One logistics trip at the next safe point: home, the sale by the pack rules, the buys with the scroll plan, the supplies, and back.", trip, ResumeKind.Proof, "trip", _ => Line("trip")),
            Job("sell", "logistics", none, "A sell trip: the whole logistics trip (a sale-only visit is TODO(m6-cmd-sell-only)).", trip, ResumeKind.Proof, "sell", _ => Line("sell")),
            Job("restock", "logistics", none, "A restock: the whole logistics trip.", trip, ResumeKind.Proof, "restock", _ => Line("restock")),
            Job(
                "learn",
                "logistics",
                [
                    new("what", ArgType.Text, false, "'plan' (the default): a trip whose buys follow the scroll plan; one spell by name is TODO(m6-cmd-learn-spell)"),
                    new("school", ArgType.Choice, false, "buys every unknown spell of that school, every level (home scriveners on the walk, levels V and VI in the Town Network's towns), over as many trips as the pack's room and the towns need; all or nothing on the price: refused untrained when she has not trained the school and purse-short when her purse cannot pay for all of it; not with what", [.. SchoolLearnPlan.Words]),
                ],
                "A trip whose buys follow the scroll plan; with school, a trip order that buys and reads every unknown spell of one school, or is refused when she cannot pay for all of them.",
                [.. trip, "untrained", "purse-short"],
                ResumeKind.Proof,
                "learn",
                Learn),
            Job(
                "rebuff",
                "buffs",
                [new("target", ArgType.Choice, false, "self (the default): her own pass from her spell bar; bot: the buff bot's stop at home", ["self", "bot"])],
                "Her own buff pass at the next safe point, or the buff bot's stop.",
                [.. trip, "bot-off"],
                ResumeKind.Goal,
                "rebuff",
                item => Line("rebuff " + (Text(item, "target") ?? "self"))),
            Job(
                "quest",
                "quests",
                [new("key", ArgType.Key, true, "the quest's key (catalog kind=quests)"), new("from_step", ArgType.Integer, false, "the step to start at (1 is the first); absent: the whole quest")],
                "The quest's errand by the start-quest path, from home.",
                [.. trip, "unknown-quest", "level-out-of-band", "level-out-of-range", "done-once", "not-due", "not-selected", AutopilotQuestRule.SetAsideRefusal, AutopilotQuestRule.SupplyHeldRefusal, AutopilotQuestRule.NoGroundRefusal],
                ResumeKind.Goal,
                "quest",
                QuestLine),
            Job("home", "travel", none, "Recalls home and holds: the run ends cleanly at its next safe point and the game stays open.", [.. JobRefusals, "not-running"], ResumeKind.Goal, "home", _ => Line("home")),
            Job("ladder", "hunting", none, "Back to the ladder's normal loop: from another task by a re-seat (counts kept), from off or done by a start.", task, ResumeKind.Goal, "ladder", _ => Line("ladder")),
            Job("den", "hunting", none, "The den run, once, then the ladder.", task, ResumeKind.Proof, "den", _ => Line("den")),

            // The town errands: each binds its chat line through its kind's binder (which runs its catalog check over the line, LineRefusal) and carries its live halves (Errand). Their refusals name every fact their
            // checks refuse on; the risks they run past are warnings (Kinds.IErrandWarnings), not listed here.
            Errand(
                "go",
                "travel",
                [new("place", ArgType.Key, false, "a travel place's key (catalog kind=places); one of place or npc"), new("npc", ArgType.Key, false, "an NPC a catalog quest step names (catalog kind=targets); one of place or npc")],
                "Travels to a named place or NPC as part of a group whose next item acts there.",
                ["unknown-place", "unknown-target", "go-alone:no-purpose", "go-ground:use-hunt", "no-route:<place>", "portal-level:<edge>", "no-way-back:<place>", "no-way-home:<place>", "lever-door:<key>"],
                ResumeKind.Goal,
                Kinds.Go.Instance,
                Kinds.Go.Bind,
                Kinds.Go.LineRefusal),
            Errand(
                "get",
                "items",
                [new("wcid", ArgType.Wcid, true, "the item's weenie class id (catalog kind=items)"), new("have", ArgType.Integer, true, "how many she should hold (1 or more)"), new("from", ArgType.Choice, false, "where from: vendor, quest or ground; absent: the first that has it", ["vendor", "quest", "ground"])],
                "Gets an item until she holds the count: a vendor that sells it, a quest step that yields it, or a hunt on a ground whose creatures carry it.",
                ["unknown-item", "no-source:<wcid>", "no-route:<vendor>", "purse-unread", "pack-full", "pack-unread", "portal-level:<edge>", "no-way-back:<place>", "no-way-home:<place>", "lever-door:<key>"],
                ResumeKind.Goal,
                Kinds.Get.Instance,
                Kinds.Get.Bind,
                Kinds.Get.LineRefusal),
            Errand(
                "buy",
                "logistics",
                [new("wcid", ArgType.Wcid, true, "the item's weenie class id (catalog kind=items)"), new("have", ArgType.Integer, true, "how many she should hold (1 or more)"), new("vendor", ArgType.Key, false, "the vendor (catalog kind=vendors); absent: one that sells it, home first")],
                "Buys an item at a vendor until she holds the count.",
                ["no-vendor:<wcid>", "no-route:<vendor>", "purse-unread", "pack-full", "pack-unread", "portal-level:<edge>", "no-way-back:<place>", "no-way-home:<place>", "lever-door:<key>", "vendor-closed", "not-sold", "stock-short", "purse-short"],
                ResumeKind.Goal,
                Kinds.Buy.Instance,
                Kinds.Buy.Bind,
                Kinds.Buy.LineRefusal),
            Errand(
                "equip",
                "gear",
                [new("guid", ArgType.Guid, false, "a held item's guid; one of guid or wcid"), new("wcid", ArgType.Wcid, false, "a held item's weenie class id; one of guid or wcid"), new("pin", ArgType.Choice, false, "yes: pins the piece by its guid; a wcid with a pin is not built", ["yes", "no"]), new("until_level", ArgType.Integer, false, "with pin=yes: the pin ends once she reaches this level (above hers when the pin is made); absent with until_hours: forever"), new("until_hours", ArgType.Number, false, "with pin=yes: the pin ends after these hours of real time, from when it is made (above 0); not with until_level")],
                "Wears one held item by the one wear judge.",
                ["not-held", "not-wearable", "cant-wield:<req>", "pack-full", "slot-pinned", "bad-until"],
                ResumeKind.Goal,
                Kinds.Equip.Instance,
                Kinds.Equip.Bind,
                Kinds.Equip.LineRefusal),
            Errand(
                "use",
                "items",
                [new("target", ArgType.Key, true, "what to use: a target a catalog step names (catalog kind=targets)"), new("item", ArgType.Wcid, false, "a held item to use on it")],
                "Uses a catalog-named target, or a held item on it.",
                ["unknown-target", "no-route:<target>", "use:no-check", "not-held", "portal-level:<edge>", "no-way-back:<place>", "no-way-home:<place>", "lever-door:<key>"],
                ResumeKind.Uncertain,
                Kinds.Use.Instance,
                Kinds.Use.Bind,
                Kinds.Use.LineRefusal),
            Errand(
                "give",
                "items",
                [new("target", ArgType.Key, true, "the NPC: a target a catalog step names (catalog kind=targets)"), new("item", ArgType.Wcid, true, "the held item to give")],
                "Gives a held item to a catalog-named NPC.",
                ["unknown-target", "no-route:<target>", "not-held", "portal-level:<edge>", "no-way-back:<place>", "no-way-home:<place>", "lever-door:<key>"],
                ResumeKind.Uncertain,
                Kinds.Give.Instance,
                Kinds.Give.Bind,
                Kinds.Give.LineRefusal),

            // The hunt: its binder checks the line (the end, the ground's profile, a ground the fight can walk); the take refuses only for a fact (docs/instructions.md section 3, the hunt row). The gate and the level band
            // it runs past are warnings in its report (the owner's ruling 5), not listed here.
            Job(
                "hunt",
                "hunting",
                [
                    new("ground", ArgType.Key, true, "the ground's key (catalog kind=grounds)"),
                    new("until", ArgType.Choice, true, "what ends it: minutes of fight there from the first kill, kills there, her level, a held count of an item, or tapers: she sets off with the full keep of Prismatic Tapers and it ends once she holds under 25 there", ["minutes", "kills", "level", "item", "tapers"]),
                    new("n", ArgType.Integer, false, "the minutes, the kills, the level, or the count of the item (1 or more); required with every until but tapers, which takes none"),
                    new("wcid", ArgType.Wcid, false, "with until=item, and only then: the item's weenie class id"),
                    new("tries", ArgType.Integer, false, "how many failures of the ground end the order (1 to 10; absent: 1). After a failure she is home alive and goes back to the ground until that many have happened, then the order ends failed"),
                ],
                "Hunts a named ground until its end is met, then back to the ladder by her own rung; a cancel ends it at the next lull. With tries N she goes back to a ground that failed her until N failures have happened.",
                [.. JobRefusals, .. OrderRefusals, "until-required", "unknown", "unfightable", "not-level-up", "trial-steers", "level:unread", "portal", "portal:no-entry", "level:rung-quest:<rung>"],
                ResumeKind.Goal,
                "hunt",
                Kinds.Hunt.Bind) with { LineRefusal = Kinds.Hunt.LineRefusal },

            // The villa: its binder checks the end only; every villa fact is read live at the order's check (VillaOrderRule). A step not due holds it (held:villa-pace:<token>), so the schedule's
            // own tokens are named in the hold's detail, not listed here; a model's order whose next step is the purchase is refused not-built (a job refusal already).
            Job(
                "villa",
                "villa",
                [new("until", ArgType.Choice, true, "step: the villa schedule's next step; owned: every step until the house is hers", ["step", "owned"])],
                "Runs the villa schedule's next step now, or every step until the house is hers; a model's order never buys it. until:step may run one more due step after a restart (a step that ended before it is not read back); until:owned reads the house again.",
                [.. JobRefusals, .. OrderRefusals, "villa-off", "not-level-up", "no-villa"],
                ResumeKind.Proof,
                "villa",
                Kinds.Villa.Bind) with { LineRefusal = Kinds.Villa.LineRefusal },

            // Retrieve and discard: the owner role's alone (a model's from another role is refused owner-only, as a pin); the binder reads the pieces only, and where each one is, is read live at the order's check
            // (StorageOrderRule.Judge). Room is read at the take, never guessed early: no-room ends the item there.
            Job(
                "retrieve",
                "villa",
                [StorageItems],
                "Takes the named pieces out of her villa's chests at home and holds them, pinned, until an unpin ends it. The buff bot's pieces are not built (TODO(m7-retrieve-koji)).",
                [.. JobRefusals, .. OrderRefusals, .. StorageRefusals],
                ResumeKind.Goal,
                "retrieve",
                Kinds.Storage.Retrieve) with { Roles = InstructionRoles.Owner, LineRefusal = Kinds.Storage.LineRefusal },
            Job(
                "discard",
                "villa",
                [StorageItems],
                "Drops each named piece she carries (main pack, side pack or worn; a worn one is taken off first) where she stands at her next safe point, never mid-fight; takes each piece in her villa's chests out at home and holds it on the discard list, and her next town trip drops it at home to decay. A pinned piece she carries is refused until its unpin, and a quest material is never discarded; the buff bot's pieces go by his own drop order.",
                [.. JobRefusals, .. OrderRefusals, .. StorageRefusals, StorageOrderRule.KojiHolds, StorageOrderRule.QuestMaterial, .. CarriedRefusals],
                ResumeKind.Goal,
                "discard",
                Kinds.Storage.Discard) with { Roles = InstructionRoles.Owner, LineRefusal = Kinds.Storage.LineRefusal },
        ];
    }

    /// <summary>The retrieve and discard rows' one argument.</summary>
    private static readonly ArgSpec StorageItems = new("items", ArgType.Text, true, "the pieces: hex guids joined by commas (0x80001234,0x80005678), 1 to 26 (a chest's slots), none twice");

    /// <summary>A discard's refusals and failures of a piece she carries: pinned, in neither her packs nor a villa, and the drop's own ends.</summary>
    private static readonly string[] CarriedRefusals =
        [StorageOrderRule.Pinned, StorageOrderRule.NotHeld, StorageOrderRule.Kept, StorageOrderRule.Attuned, StorageOrderRule.Unappraised, StorageOrderRule.TakeOffRefused, StorageOrderRule.DropRefused];

    /// <summary>The refusals and failures retrieve and discard share: a model's from another role than the owner's, the house, the walk, a piece no chest lists, and the take's own ends.</summary>
    private static readonly string[] StorageRefusals =
        ["owner-only", StorageOrderRule.NoVilla, StorageOrderRule.WalkMissing, StorageOrderRule.NotInStorage, StorageOrderRule.NotInChest, StorageOrderRule.NoRoom, StorageOrderRule.TakeRefused];

    private static InstructionKind Job(string name, string group, IReadOnlyList<ArgSpec> args, string help, IReadOnlyList<string> refusals, ResumeKind resume, string command, Func<JsonElement, InstructionBind> bind) =>
        new(name, InstructionLane.Job, group, args, help, refusals, Directors, resume, command, item => ArgRefusal(name, item, args) ?? bind(item));

    /// <summary>A town errand's row: a job of its own command whose binding checks the declared arguments, then runs its kind's binder; with its catalog check over the chat line, its live halves and the order's refusals.</summary>
    private static InstructionKind Errand(string name, string group, IReadOnlyList<ArgSpec> args, string help, IReadOnlyList<string> refusals, ResumeKind resume, IErrandKind errand, Func<JsonElement, InstructionBind> bind, Func<IReadOnlyList<string>, InstructionBind?> line) =>
        Job(name, group, args, help, [.. JobRefusals, .. OrderRefusals, .. refusals], resume, name, bind) with { LineRefusal = line, Errand = errand };

    /// <summary>A bound chat line.</summary>
    /// <param name="line">The line.</param>
    internal static InstructionBind Line(string line) => new(line, null, "binds to /" + line);

    /// <summary>A <c>bad-args</c> refusal.</summary>
    /// <param name="detail">Why, in words.</param>
    internal static InstructionBind Bad(string detail) => new(null, "bad-args", detail);

    private static InstructionBind Learn(JsonElement item)
    {
        var what = Text(item, "what");
        if (Text(item, "school") is { } school)
        {
            return what is not null
                ? Bad("learn takes school or what, not both: school buys every unknown spell of one school, what names the scroll plan")
                : Line("learn school " + school);
        }

        if (what is null)
        {
            return Line("learn");
        }

        return what.Equals("plan", StringComparison.OrdinalIgnoreCase) // as the runner reads /learn's argument
            ? Line("learn plan")
            : new InstructionBind(null, "not-built", "TODO(m6-cmd-learn-spell): one spell's scroll by name is not built; learn with what=plan (or none) runs a trip whose buys follow the scroll plan");
    }

    private static InstructionBind QuestLine(JsonElement item)
    {
        var key = Text(item, "key")!;
        if (QuestCatalog.All.FirstOrDefault(q => q.Key == key) is not { } quest)
        {
            return new InstructionBind(null, "unknown-quest", $"'{key}' is no quest of the catalog");
        }

        if (!item.TryGetProperty("from_step", out var from) || from.ValueKind == JsonValueKind.Null)
        {
            return Line("quest " + key);
        }

        var step = from.GetInt64();
        return step < 1 || step > quest.Steps.Count
            ? Bad(string.Create(CultureInfo.InvariantCulture, $"from_step must be 1 to {quest.Steps.Count} for {quest.Key}"))
            : Line(string.Create(CultureInfo.InvariantCulture, $"quest-step {key} {step}"));
    }

    /// <summary>A present string argument (its type already checked), or null when absent.</summary>
    internal static string? Text(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The checks every row makes from its declared arguments alone: an object, no argument it does not declare, every required one present, each of its type.</summary>
    private static InstructionBind? ArgRefusal(string kind, JsonElement item, IReadOnlyList<ArgSpec> args)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return Bad("an item must be an object");
        }

        foreach (var property in item.EnumerateObject())
        {
            if (property.Name != "do" && args.All(a => a.Name != property.Name))
            {
                return Bad($"'{property.Name}' is no argument of {kind}; it takes {(args.Count == 0 ? "none" : string.Join(", ", args.Select(a => a.Name)))}");
            }
        }

        foreach (var arg in args)
        {
            var present = item.TryGetProperty(arg.Name, out var value) && value.ValueKind != JsonValueKind.Null;
            if (!present)
            {
                if (arg.Required)
                {
                    return Bad($"{kind} needs {arg.Name} ({arg.Help})");
                }

                continue;
            }

            if (TypeFault(arg, value) is { } fault)
            {
                return Bad($"{kind}'s {arg.Name} must be {fault}");
            }
        }

        return null;
    }

    private static string? TypeFault(ArgSpec arg, JsonElement value) => arg.Type switch
    {
        ArgType.Text => value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? null : "a non-empty string",
        ArgType.Integer => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _) ? null : "a whole number",
        ArgType.Number => value.ValueKind == JsonValueKind.Number ? null : "a number",
        ArgType.Key => value.ValueKind == JsonValueKind.String && KeyPattern().IsMatch(value.GetString()!) ? null : "a catalog key (1 to 64 letters, digits, '_', '.' or '-')",
        ArgType.Wcid => value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var wcid) && wcid > 0 ? null : "a weenie class id (a whole number from 1)",
        ArgType.Guid => value.ValueKind == JsonValueKind.String && IsGuid(value.GetString()!) ? null : "a guid, 0x50000A12",
        ArgType.Choice => value.ValueKind == JsonValueKind.String && (arg.Choices ?? []).Contains(value.GetString(), StringComparer.Ordinal) ? null : "one of " + string.Join(", ", arg.Choices ?? []),
        _ => "a type this build reads", // a row declared a type the reader does not know: refused, never let through
    };

    private static bool IsGuid(string text) =>
        text.Length is > 2 and <= 10 && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);

    /// <summary>M7 S5: a chat line's weenie class id (a whole number from 1, as <see cref="ArgType.Wcid"/>), or null.</summary>
    /// <param name="text">The word.</param>
    internal static uint? WcidArg(string? text) => uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var wcid) && wcid > 0 ? wcid : null;

    /// <summary>M7 S5: a chat line's count to hold (a whole number from 1), or null.</summary>
    /// <param name="text">The word.</param>
    internal static int? HaveArg(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var have) && have >= 1 ? have : null;

    /// <summary>M7 S5: a chat line's guid (<c>0x50000A12</c>, as <see cref="ArgType.Guid"/>), or null.</summary>
    /// <param name="text">The word.</param>
    internal static uint? GuidArg(string? text) =>
        text is not null && IsGuid(text) && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var guid) && guid != 0 ? guid : null;

    /// <summary>M7 S5: true when <paramref name="text"/> is a catalog key an argument of type <see cref="ArgType.Key"/> takes (1 to 64 letters, digits, <c>_</c>, <c>.</c> or <c>-</c>, a letter or digit first): the stands' and the sources' keys are checked against it.</summary>
    /// <param name="text">The text.</param>
    internal static bool IsKey(string text) => text is not null && KeyPattern().IsMatch(text);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
