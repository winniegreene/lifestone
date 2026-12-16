using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Housing;
using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// Slice S3's tools (docs/instructions.md sections 3, 4 and 7). <c>queue</c> and <c>wait</c> read only and serve every role. <c>instruct</c>,
/// <c>queue_edit</c> and <c>policy</c> act, and exist only for a director or the owner (<c>exit</c>, the owner's way out, for the owner alone): each reads its body first with the game's own reader
/// (<see cref="InstructBody"/>, <see cref="QueueEditBody"/>, <see cref="PolicyBody"/>: the catalogs only, never live state), so a refusal answers
/// before any file is written; then the <see cref="InboxWriter"/> refuses a stale desk or an order too large for the desk to read, the budget is
/// spent (this server process's own count), one order is written and the tool waits a few seconds for the desk's report. A desk refusal is a normal
/// answer (its state and name), never a tool error: the game is the judge. None of them ever waits on a safe point, and a cancel after the write
/// answers the order's id: it stands.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>
    /// <c>TODO(m7-mcp-instruct-wait)</c>: how long an act tool waits for the desk's report before it answers (the order stands either way, and
    /// <c>wait</c> follows it). Not one of decision 6's numbers.
    /// </summary>
    public static readonly TimeSpan InstructWait = TimeSpan.FromSeconds(5);

    /// <summary><c>TODO(m7-mcp-poll-ms)</c>: how often a wait reads the reports and the events (the owner's decision 6: 250 ms).</summary>
    public const int PollMilliseconds = 250;

    /// <summary><c>TODO(m7-mcp-wait-cap)</c>: the longest a <c>wait</c> waits, whatever <c>timeout_s</c> asks (decision 6: 100 s, under a client's call limit).</summary>
    public const int WaitCapSeconds = 100;

    /// <summary>What an act tool answers for an order the desk has not answered within <see cref="InstructWait"/>: it is in the inbox and stands.</summary>
    public const string NotTakenState = "sent";

    /// <summary>The name beside <see cref="NotTakenState"/>.</summary>
    public const string NotTakenName = "not-taken-yet";

    /// <summary>
    /// The name beside <see cref="NotTakenState"/> when the client cancelled the call after the order's file was in the inbox: the order stands and acts,
    /// so the answer is its id and that it was sent, never that it was cancelled (M7 slice S3 review, mcp#6).
    /// </summary>
    public const string StandsName = "stands-call-cancelled";

    // The desk's refusal of an order written onto the picture of a game that has since restarted (M7 slice S4: its guard.boot, which this writer stamps from
    // status.boot, is not the desk's own boot); every job kind lists it among its refusals (InstructionKinds), and the tests hold the two names equal.
    private const string GuardBoot = "guard-boot";

    // What a budget is, for the act tools' descriptions and the help (M7 slice S3 review, mcp#2): this server process's own count.
    private const string BudgetScope = "this server's own count, kept in its process: another server (or a client that starts this one again) starts with a full budget, and the game counts none";

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(PollMilliseconds);

    private static readonly string[] InstructArgs = ["items", "why", "on_fail", "after", "life_s", "dry_run", "position"];
    private static readonly string[] InstructBodyArgs = ["on_fail", "after", "life_s", "position"];
    private static readonly string[] QueueEditArgs = ["op", "ids", "to", "expect_version"];
    private static readonly string[] PolicyArgs = ["set", "value", "have", "until_level", "until_hours", "why"];
    private static readonly string[] PolicyBodyArgs = ["set", "value", "have", "until_level", "until_hours"];
    private static readonly string[] ExitArgs = ["why", "dry_run"];
    private static readonly string[] WaitArgs = ["ids", "cursor", "until", "timeout_s"];
    private static readonly string[] QueueArgs = ["history"];

    private ToolSpec QueueTool() => new(
        "queue",
        "The whole queue as the desk last wrote it (queue.json, rewritten when the queue moves): its version and edit version, the active entry, a pause, the queued entries and the held ones by why; with history=true the ended entries too. No round trip to the game; status.queue has it in brief.",
        Schema(("history", Boolean("Also the ended entries (default false)."), false)),
        true,
        (a, _) => Task.FromResult(QueueAnswer(a)));

    private ToolSpec WaitTool() => new(
        "wait",
        string.Create(CultureInfo.InvariantCulture, $"Waits until something happens, then answers at once. ids: orders or items (an item is <order id>.<n>); until=final ends when every one has a final report, until=change when any one's state or name moves or, with cursor (from events or an earlier wait), when a new event comes. timeout_s is capped at {WaitCapSeconds}; it looks every {PollMilliseconds} ms, and a cancel ends it. Answers {{matched, items, events, cursor}} or {{timed_out, timeout_s, items, events, cursor}}: either way events holds every event read after the cursor (at most {MaxEvents}) and cursor is after them, so carrying on from it loses none."),
        Schema(("ids", Array("Order or item ids, at most " + InstructionLimits.QueueCap.ToString(CultureInfo.InvariantCulture) + "."), false), ("cursor", Text("An events cursor; new events after it count as a change and are answered."), false), ("until", Enum(["change", "final"]), true), ("timeout_s", Integer(string.Create(CultureInfo.InvariantCulture, $"Seconds to wait, from 0; at most {WaitCapSeconds} are waited.")), true)),
        true,
        Wait);

    private IEnumerable<ToolSpec> ActTools()
    {
        var built = InstructionKinds.All.Where(k => k.Built).Select(k => k.Name).ToList();
        var stubs = InstructionKinds.All.Where(k => !k.Built).Select(k => k.Name).ToList();
        var notBuilt = stubs.Count == 0 ? string.Empty : $"; listed and not built yet: {string.Join(", ", stubs)} (help)";
        var life =(long)InstructionLimits.DefaultItemLife.TotalSeconds;
        var most = (long)InstructionLimits.MaxItemLife.TotalSeconds;
        var items = new JsonObject
        {
            ["type"] = "array",
            ["minItems"] = 1,
            ["maxItems"] = InstructionLimits.QueueCap,
            ["description"] = "The group, in order: each item is {\"do\": <kind>, ...its args}; each kind's args are its card in catalog kind=instructions.",
            ["items"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["do"] = Enum(built) },
                ["required"] = new JsonArray("do"),
            },
        };

        yield return new(
            "instruct",
            string.Create(CultureInfo.InvariantCulture, $"Queues one group of instructions for her, in order and all or none. Built kinds: {string.Join(", ", built)}{notBuilt}. The group is read here first with the game's own reader (a refusal writes nothing), then the desk judges it live and she takes each item at her next safe point. Answers within {InstructWait.TotalSeconds:0} s: {{id, state, name, detail, items[{{id, do, state, name}}], queue_version, edit_version}}; follow it with wait. why is required. on_fail: {InstructBody.StopGroup} (the default) or {InstructBody.Next}. life_s: each item's life, 1 to {most} s (default {life}). after names an order the group waits for: each item is held {CommandRunner.HeldPrefix}{CommandRunner.AfterPrefix}<id> until it ends done. position front is the owner role's only. dry_run: every check, no act. A desk answer refused:{GuardBoot} means the game restarted since the status you read: read it again. Budget: {Budget.InstructsPerWindow} instructs and {Budget.ItemsPerWindow} items an hour ({BudgetScope}). A call cancelled after its order was written answers its id and state {NotTakenState} ({StandsName}): the order stands."),
            Schema(
                ("items", items, true),
                ("why", Text("Why, for her log (required)."), true),
                ("on_fail", Enum([InstructBody.StopGroup, InstructBody.Next]), false),
                ("after", Text($"An order id (a lone order, an instruction, or one of its items) the group waits for: its items are held {CommandRunner.HeldPrefix}{CommandRunner.AfterPrefix}<id> until it ends done; refused {CommandRunner.DependencyFailedPrefix}<id> if it ended any other way, {CommandRunner.DependencyUnknownPrefix}<id> if none is known."), false),
                ("life_s", Integer("Each item's life in seconds."), false),
                ("dry_run", Boolean("Every check, no act; the desk answers checked."), false),
                ("position", Enum(["end", "front"]), false)),
            false,
            Instruct);

        yield return new(
            "queue_edit",
            string.Create(CultureInfo.InvariantCulture, $"Edits the queue at once; it never queues. op: {string.Join(", ", QueueEditBody.Ops)}. cancel takes ids, move one id and to (a place from 0, the head), the others no ids. A director edits only its own items; a person's items are never a model's to edit. expect_version is status.queue.edit_version (also in the instruct and queue answers): an edit against a queue that moved since is refused stale-queue. stop ends the run at her next safe point and takes her home: a hunt (a quest's hunt-until or kill step) is cut at its next point between kills, and what it gathered stays in her packs. pause and resume wait for her next safe point: their order's take-by is {InboxWriter.PauseTakeBySeconds} s (the game's own longest wait for a safe point), and one not taken by then ends expired; every other op's is {InboxWriter.TakeBySeconds} s. Answers the desk's report: {{id, state, name, detail, evidence}}. Budget: {Budget.EditsPerWindow} edits, queue_edit and policy together, in {Budget.EditWindow.TotalMinutes:0} minutes ({BudgetScope})."),
            Schema(("op", Enum(QueueEditBody.Ops), true), ("ids", Array("Item ids (<order id>.<n>)."), false), ("to", Integer("For move: the queue place, from 0."), false), ("expect_version", Integer("status.queue.edit_version as last read."), true)),
            false,
            QueueEdit);

        yield return new(
            "policy",
            string.Create(CultureInfo.InvariantCulture, $"Sets a standing rule, stored at once: set=default value={PolicyBody.Ladder} is the built default (hold-home is not built yet: help). set=pin or unpin takes value, a held piece's guid (unpin also takes all, carried or worn: every pin, those of the pieces she does not wear, or those she wears); set=keep or unkeep takes value, a weenie class id; have, for keep only, is the count its report names (from 1, default 1: the sale keeps every stack). A pin stands forever unless it names until_level (a whole number above her level now: it ends once she reaches it) or until_hours (a number above 0: it ends after that much real time from when it is stored), never both (refused {PinAsk.BadUntil}); a new claimant of a standing pin joins with its own lifetime, and the pin ends once no claim stands; status.queue.policy shows each pin's until and ends_in. Pins and keeps are the owner role's alone: the desk refuses a director's owner-only. A pin or keep is saved in her order book at once (done:stored, or done:already when nothing changes) and is in force once status.queue.policy.read_revision reaches its revision, at her next safe point; it stays through every stop, exit and clear. why is required. Answers the desk's report: {{id, state, name, detail, evidence}}. Budget: shared with queue_edit ({BudgetScope})."),
            Schema(("set", Text("The rule: default, pin, unpin, keep or unkeep."), true), ("value", Text("Its value: for default, " + PolicyBody.Ladder + "; for pin and unpin, a held piece's guid (0x80001234); for keep and unkeep, a weenie class id, as text."), false), ("have", Integer("For keep only: the count its report names, from 1 (default 1)."), false), ("until_level", Integer("For pin only: the pin ends once she reaches this level, above hers now. Not with until_hours; neither: forever."), false), ("until_hours", Number("For pin only: the pin ends after this many hours of real time from when it is stored, above 0. Not with until_level; neither: forever."), false), ("why", Text("Why, for her log (required)."), true)),
            false,
            PolicyOrder);
    }

    /// <summary>
    /// The owner's way out (M7 slice S3, the owner's ruling of 2026-11-22): the one tool that ends the run, listed for the owner's role alone. A director and an observer never see it, so to them it does not exist.
    /// </summary>
    private ToolSpec ExitTool() => new(
        "exit",
        string.Create(CultureInfo.InvariantCulture, $"Logs her off and closes the game, and the run then ends. While the autopilot runs she stops at her next safe point, recalls home, logs off and the game quits (the stop file's way out); a hunt (a quest's hunt-until or kill step) is cut at its next point between kills, and what it gathered stays in her packs; while it is off or done she logs off where she stands. The models' queued orders end first, named exited-by-owner; a person's stay as they are. A person's stop, the kill switch, or a way out already under way refuses it by name: the stop file stays a person's way out. why is required. dry_run: every check, no act. Answers within {InstructWait.TotalSeconds:0} s: {{id, state, name, detail}}; running:asked while she goes home, done:leaving once the game's end is set (follow it with wait). Budget: one of the {Budget.EditsPerWindow} edits in {Budget.EditWindow.TotalMinutes:0} minutes ({BudgetScope})."),
        Schema(("why", Text("Why the run ends, for her log (required)."), true), ("dry_run", Boolean("Every check, no act; the desk answers checked."), false)),
        false,
        ExitOrder);

    private Task<ToolAnswer> ExitOrder(JsonObject args, CancellationToken cancel)
    {
        // Defence in depth: the tool is listed for the owner's role only; were it reached by another, it refuses.
        if (_role != McpRole.Owner)
        {
            return Task.FromResult(ToolAnswer.Refused($"not-allowed: exit is the owner's alone; this server's role is {_by}"));
        }

        if (UnknownArg(args, "exit", ExitArgs) is { } unknown)
        {
            return Task.FromResult(unknown);
        }

        var why = SteerEnvelope.CleanWhy(Arg(args, "why"));
        if (why.Length == 0)
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: why is required: a few words on why the run ends (her log keeps it)"));
        }

        if (!TryBool(args, "dry_run", out var dryRun))
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: dry_run is true or false"));
        }

        return SendEdit(InboxWriter.Exit, new JsonObject(), why, InboxWriter.TakeBySeconds, cancel, dryRun, evidence: false);
    }

    private async Task<ToolAnswer> Instruct(JsonObject args, CancellationToken cancel)
    {
        if (ActRefusal(args, "instruct", InstructArgs) is { } refused)
        {
            return refused;
        }

        var why = SteerEnvelope.CleanWhy(Arg(args, "why"));
        if (why.Length == 0)
        {
            return ToolAnswer.Refused("bad-args: why is required: a few words on what the group is for (her log keeps it)");
        }

        if (!TryBool(args, "dry_run", out var dryRun))
        {
            return ToolAnswer.Refused("bad-args: dry_run is true or false");
        }

        // The body as the desk reads it: iv is this server's, the rest is the call's, passed as written so the one reader judges it.
        var body = new JsonObject { ["iv"] = InstructBody.Version, ["items"] = args["items"]?.DeepClone() };
        foreach (var name in InstructBodyArgs)
        {
            if (args[name] is { } value)
            {
                body[name] = value.DeepClone();
            }
        }

        var read = InstructBody.Read(Element(body), _by);
        if (read.Refusal is { } refusal)
        {
            return ToolAnswer.Refused(refusal + ": " + read.Detail);
        }

        long ticket = 0;
        var sent = await _writer.SendAsync(InboxWriter.Instruct, body, why, _by, dryRun, InboxWriter.TakeBySeconds, () => _budget.TakeInstruct(read.Items.Count, out ticket), () => _budget.Release(ticket), cancel).ConfigureAwait(false);
        if (sent.Refusal is { } notSent)
        {
            return ToolAnswer.Refused(notSent);
        }

        // Any report will do: the envelope answers running:accepted while its items run, and this tool never waits on a safe point.
        var id = sent.Id!;
        var (report, cancelled) = await ReportOrStands(id, _ => true, cancel).ConfigureAwait(false);
        return new ToolAnswer(CleanTree(GroupAnswer(id, report, read.Items, InboxWriter.TakeBySeconds, cancelled)));
    }

    // The desk's report for an order already in the inbox, waited for up to InstructWait. A cancel from the client now ends only the wait: the order stands and
    // acts, so the call answers its id and state sent (StandsName), never a cancelled call that would withhold the id (M7 slice S3 review, mcp#6).
    private async Task<(JsonObject? Report, bool Cancelled)> ReportOrStands(string id, Func<JsonObject, bool> enough, CancellationToken cancel)
    {
        try
        {
            var (report, _) = await _writer.WaitAsync(id, enough, InstructWait, Poll, cancel).ConfigureAwait(false);
            return (report, false);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return (null, true);
        }
    }

    private Task<ToolAnswer> QueueEdit(JsonObject args, CancellationToken cancel)
    {
        if (ActRefusal(args, "queue_edit", QueueEditArgs) is { } refused)
        {
            return Task.FromResult(refused);
        }

        var body = Body(args, QueueEditArgs);
        var read = QueueEditBody.Read(Element(body));
        if (read.Refusal is { } refusal)
        {
            return Task.FromResult(ToolAnswer.Refused(refusal + ": " + read.Detail));
        }

        // A pause or resume waits for her safe point and lives by its take-by (OrderDesk.TickCommands), so it carries the runner's own wait (mcp#5).
        var takeBy = read.Op is "pause" or "resume" ? InboxWriter.PauseTakeBySeconds : InboxWriter.TakeBySeconds;
        return SendEdit(InboxWriter.QueueEdit, body, "the model's queue edit: " + read.Op, takeBy, cancel);
    }

    private Task<ToolAnswer> PolicyOrder(JsonObject args, CancellationToken cancel)
    {
        if (ActRefusal(args, "policy", PolicyArgs) is { } refused)
        {
            return Task.FromResult(refused);
        }

        var why = SteerEnvelope.CleanWhy(Arg(args, "why"));
        if (why.Length == 0)
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: why is required: a few words on what the rule is for (her log keeps it)"));
        }

        var body = Body(args, PolicyBodyArgs);
        var read = PolicyBody.Read(Element(body));
        if (read.Refusal is { } refusal)
        {
            return Task.FromResult(ToolAnswer.Refused(refusal + ": " + read.Detail));
        }

        return SendEdit(InboxWriter.Policy, body, why, InboxWriter.TakeBySeconds, cancel);
    }

    // A queue_edit, policy or exit order: one edit spent, the order written, then its report waited for until it is final (a queue_edit and a policy are answered at
    // once by the desk; an exit while she runs stays running:asked on her way home, and that report is the answer when the wait ends first).
    private async Task<ToolAnswer> SendEdit(string kind, JsonObject body, string why, int takeBy, CancellationToken cancel, bool dryRun = false, bool evidence = true)
    {
        long ticket = 0;
        var sent = await _writer.SendAsync(kind, body, why, _by, dryRun, takeBy, () => _budget.TakeEdit(out ticket), () => _budget.Release(ticket), cancel).ConfigureAwait(false);
        if (sent.Refusal is { } notSent)
        {
            return ToolAnswer.Refused(notSent);
        }

        var id = sent.Id!;
        var (report, cancelled) = await ReportOrStands(id, IsFinal, cancel).ConfigureAwait(false);
        var answer = SentFields(id, report, takeBy, cancelled);
        if (evidence)
        {
            answer["evidence"] = report?["evidence"]?.DeepClone();
        }

        return new ToolAnswer(CleanTree(answer));
    }

    // An answer's head: the desk's report, else that the order was sent and stands (not answered in time, or the call was cancelled after the write).
    private static JsonObject SentFields(string id, JsonObject? report, int takeBy, bool cancelled) => new()
    {
        ["id"] = id,
        ["state"] = report is null ? NotTakenState : report["state"]?.DeepClone(),
        ["name"] = report is null ? cancelled ? StandsName : NotTakenName : report["name"]?.DeepClone(),
        ["detail"] = report is null ? NotTakenDetail(id, takeBy, cancelled) : report["detail"]?.DeepClone(),
    };

    // The envelope's answer: its report, and each item by its own report (outbox/<id>.<n>.json), else as the envelope's evidence lists it, else
    // unknown (null): the desk has written nothing for it yet. The versions are the evidence's, else the live picture's.
    private JsonObject GroupAnswer(string id, JsonObject? report, IReadOnlyList<InstructItem> items, int takeBy, bool cancelled)
    {
        var evidence = report?["evidence"] as JsonObject;
        var listed = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var row in (evidence?["items"] as JsonArray ?? []).OfType<JsonObject>())
        {
            listed.TryAdd(S(row["id"]), row);
        }

        var rows = new JsonArray();
        foreach (var item in items)
        {
            var itemId = string.Create(CultureInfo.InvariantCulture, $"{id}.{item.N}");
            var seen = _run.Report(itemId) ?? listed.GetValueOrDefault(itemId);
            rows.Add(new JsonObject { ["id"] = itemId, ["do"] = item.Do, ["state"] = seen?["state"]?.DeepClone(), ["name"] = seen?["name"]?.DeepClone() });
        }

        var status = evidence is null || evidence["queue_version"] is null || evidence["edit_version"] is null ? _run.Status() : null;
        var answer = SentFields(id, report, takeBy, cancelled);
        answer["items"] = rows;
        answer["queue_version"] = evidence?["queue_version"]?.DeepClone() ?? F(status, "queue", "version")?.DeepClone();
        answer["edit_version"] = evidence?["edit_version"]?.DeepClone() ?? F(status, "queue", "edit_version")?.DeepClone();
        return answer;
    }

    private static string NotTakenDetail(string id, int takeBy, bool cancelled) => cancelled
        ? string.Create(CultureInfo.InvariantCulture, $"the call was cancelled after the order was written: it is in the desk's inbox, stands until its take-by ({takeBy} s) and acts; follow it with wait ids=[\"{id}\"], or take it off with queue_edit")
        : string.Create(CultureInfo.InvariantCulture, $"the desk has not answered within {InstructWait.TotalSeconds:0} s; the order is in its inbox and stands until its take-by ({takeBy} s): wait ids=[\"{id}\"]");

    private ToolAnswer QueueAnswer(JsonObject args)
    {
        if (UnknownArg(args, "queue", QueueArgs) is { } unknown)
        {
            return unknown;
        }

        if (!TryBool(args, "history", out var history))
        {
            return ToolAnswer.Refused("bad-args: history is true or false");
        }

        if (_run.Queue() is not { } queue)
        {
            return ToolAnswer.Refused("desk-stale: no queue.json yet (the desk writes it when the queue moves; status.queue has the queue in brief)");
        }

        var answer = (JsonObject)CleanTree(queue)!;
        if (!history)
        {
            answer.Remove("history");
        }

        return new ToolAnswer(answer);
    }

    private async Task<ToolAnswer> Wait(JsonObject args, CancellationToken cancel)
    {
        if (UnknownArg(args, "wait", WaitArgs) is { } unknown)
        {
            return unknown;
        }

        var until = Arg(args, "until");
        if (until is not ("change" or "final"))
        {
            return ToolAnswer.Refused("bad-args: until is change or final");
        }

        if (LongArg(args, "timeout_s") is not { } asked || asked < 0)
        {
            return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: timeout_s is a whole number of seconds from 0 (at most {WaitCapSeconds} are waited)"));
        }

        var ids = new List<string>();
        if (args["ids"] is { } idsNode)
        {
            if (idsNode is not JsonArray list || list.Count > InstructionLimits.QueueCap)
            {
                return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: ids is an array of at most {InstructionLimits.QueueCap} order or item ids"));
            }

            foreach (var node in list)
            {
                if (node is not JsonValue v || !v.TryGetValue<string>(out var id) || !SteerOrder.IsId(id))
                {
                    return ToolAnswer.Refused("bad-args: every id is an order or item id, as an answer gave it (an order id, or <order id>.<item>)");
                }

                ids.Add(id);
            }
        }

        var cursor = Arg(args, "cursor");
        if ((args["cursor"] is not null && cursor is null) || (cursor is not null && !TryCursor(cursor, out _, out _)))
        {
            return ToolAnswer.Refused("bad-args: cursor is one an answer gave (g<generation>:<line>)");
        }

        if (ids.Count == 0 && cursor is null)
        {
            return ToolAnswer.Refused("bad-args: wait needs ids, a cursor, or both");
        }

        if (until == "final" && ids.Count == 0)
        {
            return ToolAnswer.Refused("bad-args: until=final needs ids (an events cursor never ends)");
        }

        var seconds = Math.Min(asked, WaitCapSeconds);
        var deadline = _clock.GetUtcNow() + TimeSpan.FromSeconds(seconds);
        var start = States(ids);
        while (true)
        {
            var now = States(ids);
            var read = cursor is null ? default : ReadEvents(cursor, null, MaxEvents, fromNewest: false);
            var matched = until == "final"
                ? now.TrueForAll(s => IsFinalState(s.State))
                : !now.SequenceEqual(start) || (cursor is not null && (read.Events.Count > 0 || read.NewGeneration));
            if (matched || _clock.GetUtcNow() >= deadline)
            {
                // The items' fields are cleaned here; the events were redacted as they were read (a second pass is not a no-op).
                var answer = new JsonObject();
                if (matched)
                {
                    answer["matched"] = true;
                }
                else
                {
                    answer["timed_out"] = true;
                    answer["timeout_s"] = seconds;
                }

                // The events read after the caller's cursor go out in a timed-out answer too, since the cursor answered is after them: until=final never
                // counts them as a match, and dropping them would lose them for any call that carries on from it (M7 slice S3 review, mcp#0).
                answer["items"] = CleanTree(new JsonArray([.. now.Select(s => (JsonNode)new JsonObject { ["id"] = s.Id, ["state"] = s.State, ["name"] = s.Name })]));
                answer["events"] = new JsonArray([.. (read.Events ?? []).Select(e => (JsonNode)e)]);
                answer["cursor"] = cursor is null ? NewestCursor() : read.Cursor;
                return new ToolAnswer(answer);
            }

            await Task.Delay(Poll, _clock, cancel).ConfigureAwait(false);
        }
    }

    // Each id's report as (state, name); null fields while the desk has written none.
    private List<ItemState> States(List<string> ids) => [.. ids.Select(id => _run.Report(id) is { } r ? new ItemState(id, Str(r["state"]), Str(r["name"])) : new ItemState(id, null, null))];

    private readonly record struct ItemState(string Id, string? State, string? Name);

    // The events cursor of the newest line, for a wait given none.
    private string NewestCursor()
    {
        var (lines, generation) = _events.Scan();
        return string.Create(CultureInfo.InvariantCulture, $"g{generation}:{lines}");
    }

    private static bool IsFinal(JsonObject report) => IsFinalState(Str(report["state"]));

    // Every report state but running is final (SteerState).
    private static bool IsFinalState(string? state) => state is not null && state != SteerState.Running;

    // Defence in depth: an act tool is listed only for a director or the owner, so an observer cannot reach it; were it reached, it refuses.
    private ToolAnswer? ActRefusal(JsonObject args, string tool, IReadOnlyCollection<string> allowed) =>
        CanAct ? UnknownArg(args, tool, allowed) : ToolAnswer.Refused($"not-allowed: {tool} is a director's or the owner's; this server's role is {_by}");

    private static ToolAnswer? UnknownArg(JsonObject args, string tool, IReadOnlyCollection<string> allowed)
    {
        foreach (var (key, _) in args)
        {
            if (!allowed.Contains(key))
            {
                return ToolAnswer.Refused($"bad-args: '{key}' is no argument of {tool}; it takes {string.Join(", ", allowed)}");
            }
        }

        return null;
    }

    // The call's own fields of a body, passed as written (null and absent alike are left out) for the one reader to judge.
    private static JsonObject Body(JsonObject args, IEnumerable<string> names)
    {
        var body = new JsonObject();
        foreach (var name in names)
        {
            if (args[name] is { } value)
            {
                body[name] = value.DeepClone();
            }
        }

        return body;
    }

    // A boolean argument: absent or null is false; anything but true or false fails.
    private static bool TryBool(JsonObject args, string name, out bool value)
    {
        value = false;
        if (args[name] is not { } node)
        {
            return true;
        }

        switch (node.GetValueKind())
        {
            case JsonValueKind.True:
                value = true;
                return true;
            case JsonValueKind.False:
                return true;
            default:
                return false;
        }
    }

    private static JsonElement Element(JsonNode node)
    {
        using var document = JsonDocument.Parse(node.ToJsonString());
        return document.RootElement.Clone();
    }

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    // What later slices bring, generated from the registry and from the readers' own refusals (each names its TODO and its slice), so the help
    // never keeps a second list of what is not built.
    private static string NotBuilt()
    {
        var hunts = InstructionKinds.All.Where(k => k.Built && CommandRegistry.Default.Find(k.Command)?.Action == CommandAction.Hunt).Select(k => k.Name).ToList();
        var villas = InstructionKinds.All.Where(k => k.Built && CommandRegistry.Default.Find(k.Command)?.Action == CommandAction.Villa).Select(k => k.Name).ToList();
        var storage = InstructionKinds.All.Where(k => k.Built && CommandRegistry.Default.Find(k.Command)?.Action is CommandAction.Retrieve or CommandAction.Discard).Select(k => k.Name).ToList();
        var built = InstructionKinds.All.Where(k => k.Built && k.Errand is null && !hunts.Contains(k.Name) && !villas.Contains(k.Name) && !storage.Contains(k.Name)).Select(k => k.Name);
        var errands = InstructionKinds.All.Where(k => k.Built && k.Errand is not null).Select(k => k.Name);
        var stubs = InstructionKinds.All.Where(k => !k.Built).Select(k => $"{k.Name} TODO({k.Todo})").ToList();
        var kinds = stubs.Count == 0 ? "" : $"the kinds {string.Join(", ", stubs)}; ";
        string[] later =
        [
            "policy default hold-home: " + Later(PolicyBody.Read(Element(new JsonObject { ["set"] = "default", ["value"] = "hold-home" })).Detail),
        ];
        return "The S2 status fields (boot, audit_done, place with landblock, place and ground, free_slots, the desk's waiting orders, queue, threat, sec, cursors, registry) and the S2 sheets (queue, gear, spellbar, nearby, chat, actions, house, vendor, with since and limit) are built. "
            + $"Slice S3 built the instructions: instruct with the kinds {string.Join(", ", built)}; queue; queue_edit ({string.Join(", ", QueueEditBody.Ops)}); policy (default {PolicyBody.Ladder}); wait; the roles and the budgets; and exit, the owner's way out (she logs off and the game closes). "
            + $"Not built yet, each refused by name with its TODO: {kinds}{string.Join("; ", later)}. "
            + $"Slice S4 built the saved queue: her queue is kept per character across a restart, and each item not yet final keeps its id and comes back {CommandRunner.HeldPrefix}{CommandRunner.ResumeHold} until her start checks, then reads the world first (done:{CommandRunner.AlreadyName} when it already holds); an item cut while taken is taken again once, then ends failed:<token>{CommandRunner.CutAgainSuffix} (the token is trip, rebuff, rebuff-bot, quest:<key> or den); after ({CommandRunner.HeldPrefix}{CommandRunner.AfterPrefix}<id>, refused {CommandRunner.DependencyFailedPrefix}<id> or {CommandRunner.DependencyUnknownPrefix}<id>); and the order's guard.boot, read by the desk (refused:{GuardBoot}: the game restarted since the status the order was written from). "
            + $"Slice S5 built the town errands, the kinds {string.Join(", ", errands)}: the adjacent errand items of a group are one compiled quest, taken at home at her next safe point; each item reads the world first (already true: done:{CommandRunner.AlreadyName}, it leaves the plan), is refused by name only for a fact it cannot run against (not held, no room, a wield the server refuses, a portal's level, a purse that cannot pay), and ends by its own proof read live; an order's risks (a great-cantrip piece it takes off, a wield requirement not read, a held-back caster, a buy into the trip's reserve) come back as warnings in the item's report, never refusals. "
            + $"Slice S6 built the kind {string.Join(", ", hunts)}: a hunt of a named ground until its end (minutes of fight there from the first kill, kills there, her level, or a held count of an item); her rung choice steers there and back, tries N (1 to 10, default 1) sends her back to a ground that failed her until N failures have happened, the hunt survives the rung moves and a restart with its progress saved, a cancel ends it at the next lull ({CommandRunner.AtLull}), and the digest's lease line shows it; it is refused only for a fact (no profile, the entry portal's level range, a ground the fight cannot walk), and a shut safety gate or a level outside the ground's band comes back as a warning in its report. "
            + "Slice S7 built pins and keeps: policy pin and unpin (a held piece's guid) and keep and unkeep (a weenie class id, with have), the owner's alone, each saved in her order book at once (done:stored), in force at her next safe point (status.queue.policy, the digest's policy line) and kept through every stop, exit and clear. "
            + "A pinned piece is never taken off by her own gear choices or a model's order (an equip that would is refused slot-pinned; a person's own wear wins, warned), and a pinned piece not worn is never sold, dropped for room or banked, nor is a kept weenie; an order's buy and get, and a hunt until an item, keep what they fetch; equip with pin=yes pins its piece (a guid only), the owner's or a person's alone: a director's is refused owner-only. "
            + $"Pin lifetimes: policy pin and equip with pin=yes take until_level (she reaches the level) or until_hours (real hours from when the pin is stored), never both ({PinAsk.BadUntil}); neither is forever. A pin ends once none of its claims stands, checked at her safe points, named in her log (pin-ended) and on the HUD. "
            + $"Slice S8 built the kind {string.Join(", ", villas)}: the villa schedule's next step (until step) or each step in turn until the house is hers (until owned), taken at home at her next safe point at the schedule's own pace; a step not due holds it by name ({CommandRunner.HeldPrefix}{VillaOrderRule.PacePrefix}<token>), read again at every change; a step never chains into the next; a model's order never buys the villa: at the purchase it ends refused:{VillaOrderRule.PurchaseToken} with TODO({VillaOrderRule.PurchaseTodo}) in its detail, and only a person's own /villa or her own climb buys it. "
            + $"The kinds {string.Join(" and ", storage)} take named pieces (items: hex guids joined by commas, 1 to 26) out of her villa's chests at home at her next safe point, the owner role's alone (a director's is refused owner-only): retrieve holds them pinned until an unpin ({StorageOrderRule.RetrievedPrefix}<n>); discard holds them on the discard list (status.queue.policy.discards) and her next town trip drops them at home ({StorageOrderRule.HeldToDiscard}); a piece no chest lists is refused {StorageOrderRule.NotInStorage}, a discard of the buff bot's piece {StorageOrderRule.KojiHolds} (his own drop order) and of a quest material {StorageOrderRule.QuestMaterial}; a retrieve of the buff bot's piece is not built (TODO({StorageOrderRule.KojiTodo})); a piece left in the chest ends the item {StorageOrderRule.NotInChest} or {StorageOrderRule.NoRoom}. "
            + "The capture tool is not this server's yet (TODO(m7-mcp-capture)). "
            + "Each instruction kind and its args: catalog kind=instructions. The chat commands and which are built: catalog kind=commands.";
    }

    // A reader's refusal detail without its closing words.
    private static string Later(string detail) => detail.EndsWith("; nothing was done", StringComparison.Ordinal) ? detail[..^"; nothing was done".Length] : detail;
}
