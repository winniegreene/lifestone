using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The gear page's JSON endpoints (docs/gear-page.md, "Endpoints"). Each one calls the server's own tools in this process, the same
/// <see cref="ToolSpec"/> list the stdio protocol serves, so the page has the tools' roles, checks, budgets and redactor and no path of its
/// own. A sheet is read whole (<see cref="ToolSpec.Whole"/>): its pages are for a model's context. Every call is recorded in the call log as the
/// protocol's are; the page's own looks (<see cref="LookAsync"/>) without their answers.
/// </summary>
public sealed partial class GearApi
{
    /// <summary>The <c>why</c> every order from the page carries.</summary>
    public const string Why = "the owner's gear page";

    /// <summary>How long one <c>/api/wait</c> waits for an order to end, in seconds.</summary>
    public const int WaitSeconds = 10;

    /// <summary>Pages of the storage list read at most for one state.</summary>
    public const int StoragePages = 20;

    /// <summary>The shortest time between two pictures of her the page asks for, whichever of its tabs asks.</summary>
    public static readonly TimeSpan DollRenderEvery = TimeSpan.FromMinutes(1);

    private readonly IReadOnlyDictionary<string, ToolSpec> _tools;
    private readonly CallLog? _calls;
    private readonly TimeProvider _clock;
    private readonly Lock _pictureGate = new();
    /// <summary>The newest outbox reports read for a picture of her when this process has seen none.</summary>
    public const int OutboxReportsRead = 50;

    /// <summary>The longest a read of her skills is used again: they say only how she holds the skill a cantrip raises.</summary>
    public static readonly TimeSpan SkillsKept = TimeSpan.FromMinutes(1);

    /// <summary>The longest her game's judgement of Koji's pieces is used again while he holds the same ones and she wears the same; also the shortest time between two asks that fail.</summary>
    public static readonly TimeSpan AwayKept = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How often the page looks at her armour with nobody asking, so a piece is seen while her game still knows it. m6r7 sent 332 appraisals in the
    /// 39 minutes from 15:05 UTC 2026-12-08 (its log), against the 256 the game keeps: a piece lasts many looks.
    /// </summary>
    public static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(1);

    private readonly GearSeen _seen = new();
    private readonly Func<string?> _runDirectory;
    private (DateTimeOffset At, JsonObject Sheet)? _skills;
    private (DateTimeOffset At, string Held, string Worn, Dictionary<string, JsonObject> Rows)? _away;
    private DateTimeOffset? _renderAsked;
    private JsonObject? _picture;
    private string? _pendingRender; // a doll_render not final when its call answered: its report is read from the outbox later
    private string? _scannedRun;    // the run whose outbox was read for its last picture
    private JsonObject? _window;    // the inspection window's layout as her game last gave it
    private string? _wornGuid;      // a piece she wears, to ask her game for that layout

    /// <summary>Creates the endpoints.</summary>
    /// <param name="tools">The server's tools.</param>
    /// <param name="calls">The call log, or null.</param>
    /// <param name="clock">The clock of <see cref="DollRenderEvery"/>; null: the system's.</param>
    /// <param name="runDirectory">The run folder read now, whose outbox holds the pictures' reports; null: none.</param>
    public GearApi(IReadOnlyList<ToolSpec> tools, CallLog? calls, TimeProvider? clock = null, Func<string?>? runDirectory = null)
    {
        _runDirectory = runDirectory ?? (() => null);
        ArgumentNullException.ThrowIfNull(tools);
        _tools = tools.ToDictionary(t => t.Name, StringComparer.Ordinal);
        _calls = calls;
        _clock = clock ?? TimeProvider.System;
    }

    [GeneratedRegex("^0x[0-9A-Fa-f]{8}$")]
    private static partial Regex GuidPattern();

    /// <summary>Reads the armour sheet and remembers what its examined rows hold (<see cref="GearSeen"/>).</summary>
    /// <param name="cancel">Ends the read.</param>
    public async Task LookAsync(CancellationToken cancel)
    {
        var armour = Sheet(await CallAsync("sheet", new JsonObject { ["section"] = "armour" }, cancel).ConfigureAwait(false));
        NoteWorn(armour as JsonObject);
        _seen.Apply(armour as JsonObject, null, null, _clock.GetUtcNow());
    }

    private void NoteWorn(JsonObject? armour)
    {
        if ((armour?["worn"] as JsonArray ?? []).OfType<JsonObject>().Select(p => Text(p["guid"])).FirstOrDefault(g => g is not null && GuidPattern().IsMatch(g)) is { } guid)
        {
            lock (_pictureGate)
            {
                _wornGuid = guid;
            }
        }
    }

    /// <summary>
    /// Everything the page draws, in one answer: the armour and equipped sheets, her name, level, pins and discards from status, the storage list, and
    /// <c>cantrips</c> (<see cref="GearCantrips"/>), from those and her skills sheet. A piece her game no longer knows is filled from an earlier look
    /// (<see cref="GearSeen"/>). A game whose armour sheet lists no cantrips on her is asked for its buffs sheet too.
    /// </summary>
    /// <param name="cancel">Ends the reads.</param>
    public async Task<JsonObject> StateAsync(CancellationToken cancel)
    {
        var armour = CallAsync("sheet", new JsonObject { ["section"] = "armour" }, cancel);
        var equipped = CallAsync("sheet", new JsonObject { ["section"] = "equipped" }, cancel);
        var status = CallAsync("status", [], cancel);
        var storage = StorageAsync(cancel);
        await Task.WhenAll(armour, equipped, status, storage).ConfigureAwait(false);

        var armourSheet = Sheet(await armour.ConfigureAwait(false));
        NoteWorn(armourSheet as JsonObject);
        var storageList = await storage.ConfigureAwait(false);
        var buffs = armourSheet is JsonObject read && read["missing"] is null && read["cantrips_in_effect"] is null
            ? Sheet(await CallAsync("sheet", new JsonObject { ["section"] = "buffs" }, cancel).ConfigureAwait(false)) as JsonObject
            : null;
        var skills = await SkillsAsync(cancel).ConfigureAwait(false);
        GearKoji.Judge(storageList["items"] as JsonArray, skills);
        await JudgeAwayAsync(armourSheet as JsonObject, storageList["items"] as JsonArray, cancel).ConfigureAwait(false);
        _seen.Apply(armourSheet as JsonObject, storageList["items"] as JsonArray, skills, _clock.GetUtcNow());
        var cantrips = GearCantrips.Of(armourSheet as JsonObject, storageList["items"] as JsonArray, buffs, skills);

        var state = new JsonObject
        {
            ["cantrips"] = cantrips,
            ["armour"] = armourSheet,
            ["equipped"] = Sheet(await equipped.ConfigureAwait(false)),
            ["storage"] = storageList,
            ["slots"] = new JsonArray([.. GamePaperDoll.SlotTable.Select(s => (JsonNode)new JsonObject { ["name"] = s.Name, ["mask"] = s.Mask, ["side"] = s.Side, ["armour"] = s.Armour })]),
        };
        var answer = await status.ConfigureAwait(false);
        if (answer.Body is JsonObject picture)
        {
            foreach (var key in new[] { "character", "level", "orders", "vitals", "burden", "capacity", "free_slots", "xp", "pyreals" })
                state[key] = picture[key]?.DeepClone();
            if (picture["autopilot_reload"] is JsonObject reload)
            {
                state["autopilot_reload"] = reload.DeepClone();
            }

            if (picture["run_tally"] is JsonObject tally)
            {
                var current = new JsonObject();
                foreach (var key in new[] { "started_utc", "seconds", "kills", "deaths", "xp_gained", "trips" })
                    current[key] = tally[key]?.DeepClone();
                state["run_tally"] = current;
            }
            state["policy"] = picture["queue"]?["policy"]?.DeepClone();
            state["offline"] = picture["offline"]?.DeepClone();
            state["at_utc"] = picture["at_utc"]?.DeepClone();
            if (picture["workshop"] is JsonObject workshop)
            {
                state["workshop"] = workshop.DeepClone();
                if (workshop["paired"] is JsonValue flag && flag.TryGetValue<bool>(out var paired) && paired &&
                    workshop["wren"] is JsonObject summary && Text(summary["guid"]) is { } owner)
                {
                    var sheet = await CallAsync("sheet", new JsonObject { ["section"] = "wren" }, cancel).ConfigureAwait(false);
                    if (Sheet(sheet) is JsonObject report && report["wren"] is JsonObject wren &&
                        Text(wren["guid"]) == owner)
                        state["wren"] = wren.DeepClone();
                }
            }
            else if (picture["character"]?["guid"] is not null)
            {
                // A running game from before the workshop report still knows the contents of her packs.
                var inventory = await CallAsync("sheet", new JsonObject { ["section"] = "inventory" }, cancel).ConfigureAwait(false);
                state["workshop"] = GearWorkshop.FromBags(Sheet(inventory) as JsonObject, storageList);
            }
        }
        else
        {
            state["status_missing"] = answer.Refusal ?? "no answer";
        }

        return state;
    }

    // Koji's pieces as her game judges them (the away sheet), written over the facts of his own record: a banked piece then says all a carried one does. While her
    // game cannot judge (not running, or a build with no such section), the last judgement made against what she wears now stands, else his record alone.
    private async Task JudgeAwayAsync(JsonObject? armour, JsonArray? stored, CancellationToken cancel)
    {
        var banked = (stored ?? []).OfType<JsonObject>().Where(r => Text(r["where"]) == "koji" && Text(r["guid"]) is not null).ToList();
        if (banked.Count == 0)
        {
            return;
        }

        var held = Key(banked);
        var worn = Key((armour?["worn"] as JsonArray ?? []).OfType<JsonObject>());
        var now = _clock.GetUtcNow();
        (DateTimeOffset At, string Held, string Worn, Dictionary<string, JsonObject> Rows)? kept;
        lock (_pictureGate)
        {
            kept = _away;
        }

        if (kept is not { } last || now - last.At >= AwayKept || last.Held != held || last.Worn != worn)
        {
            var answer = await CallAsync("sheet", new JsonObject { ["section"] = "away" }, cancel).ConfigureAwait(false);
            var rows = (answer.Body as JsonObject)?["pieces"] is JsonArray pieces
                ? pieces.OfType<JsonObject>().Where(p => Text(p["guid"]) is not null).ToDictionary(p => Text(p["guid"])!, p => (JsonObject)p.DeepClone(), StringComparer.OrdinalIgnoreCase)
                : kept is { } before && before.Worn == worn ? before.Rows : [];
            kept = (now, held, worn, rows);
            lock (_pictureGate)
            {
                _away = kept;
            }
        }

        foreach (var row in banked)
        {
            if (kept.Value.Rows.TryGetValue(Text(row["guid"])!, out var judged) && judged["examined"] is JsonValue seen && seen.TryGetValue<bool>(out var examined) && examined)
            {
                foreach (var key in Judged)
                {
                    row[key] = judged[key]?.DeepClone();
                }
            }
        }

        static string Key(IEnumerable<JsonObject> pieces) => string.Join(',', pieces.Select(p => Text(p["guid"])).OfType<string>().Order(StringComparer.OrdinalIgnoreCase));
    }

    // What an away row says that a banked piece's row takes from it; its icon, place and name stay Koji's.
    private static readonly string[] Judged = ["coverage", "slot", "al", "protections", "protections_base", "spells", "spell_ids", "cantrips", "wearable", "activates", "if_worn"];

    // Her skills sheet, read at most once in SkillsKept; null while it cannot be read.
    private async Task<JsonObject?> SkillsAsync(CancellationToken cancel)
    {
        var now = _clock.GetUtcNow();
        lock (_pictureGate)
        {
            if (_skills is { } kept && now - kept.At < SkillsKept)
            {
                return kept.Sheet;
            }
        }

        if (Sheet(await CallAsync("sheet", new JsonObject { ["section"] = "skills" }, cancel).ConfigureAwait(false)) is not JsonObject sheet || sheet["skills"] is not JsonArray)
        {
            return null;
        }

        lock (_pictureGate)
        {
            _skills = (now, sheet);
        }

        return sheet;
    }

    /// <summary>The Stats tab: the <c>career</c> tool's answer as it stands, or <c>{missing}</c> with its refusal.</summary>
    /// <param name="cancel">Ends the read.</param>
    public async Task<JsonObject> StatsAsync(CancellationToken cancel)
    {
        var answer = await CallAsync("career", [], cancel).ConfigureAwait(false);
        return answer.Body is JsonObject body ? (JsonObject)body.DeepClone() : new JsonObject { ["missing"] = answer.Refusal ?? "no answer" };
    }

    /// <summary>
    /// The doll view: the <c>doll</c> sheet as <c>sheet</c>, or <c>{missing}</c> with its refusal, and <c>picture</c>, the last picture of her this page
    /// saw drawn (its render report's file, stance, size, time and gear), or null before the first. A render that ended after its call answered is
    /// read from the run's outbox here, and so is the run's last drawn picture when this process has seen none.
    /// </summary>
    /// <param name="cancel">Ends the read.</param>
    public async Task<JsonObject> DollAsync(CancellationToken cancel)
    {
        var sheet = Sheet(await CallAsync("sheet", new JsonObject { ["section"] = "doll" }, cancel).ConfigureAwait(false));
        SettlePicture();
        lock (_pictureGate)
        {
            return new JsonObject { ["sheet"] = sheet, ["picture"] = _picture?.DeepClone() };
        }
    }

    /// <summary>One piece as the inspection window shows it: the <c>examine</c> sheet, asking the server to appraise it first when <paramref name="appraise"/>.</summary>
    /// <param name="guid">The piece's id, as the doll sheet gave it.</param>
    /// <param name="appraise">Ask for the appraisal first.</param>
    /// <param name="cancel">Ends the read.</param>
    public async Task<(int Status, JsonObject Body)> ExamineAsync(string? guid, bool appraise, CancellationToken cancel)
    {
        if (guid is null || !GuidPattern().IsMatch(guid))
        {
            return (400, Refusal("guid is the piece's id (0x and eight hex digits)"));
        }

        var args = new JsonObject { ["section"] = "examine", ["guid"] = guid };
        if (appraise)
        {
            args["appraise"] = true;
        }

        var answer = await CallAsync("sheet", args, cancel).ConfigureAwait(false);
        if (answer.Body is not JsonObject body || body["pages"] is not null)
        {
            return (200, new JsonObject { ["ok"] = false, ["refused"] = answer.Refusal ?? Text((answer.Body as JsonObject)?["stale"]) ?? "the examination on file could not be read" });
        }

        var sheet = (JsonObject)body.DeepClone();
        await FrameAsync(sheet, cancel).ConfigureAwait(false);
        return (200, new JsonObject { ["ok"] = true, ["answer"] = sheet });
    }

    // The game's sheet of a piece carries the inspection window's layout. A piece her game does not hold (one in Koji's bank) has none, so it is given the
    // layout the game gave for a piece of hers, asked for once, under its own title.
    private async Task FrameAsync(JsonObject sheet, CancellationToken cancel)
    {
        if (sheet["window"] is JsonObject own)
        {
            lock (_pictureGate)
            {
                _window = (JsonObject)own.DeepClone();
            }

            return;
        }

        if (sheet["held_by"] is null)
        {
            return;
        }

        JsonObject? layout;
        string? worn;
        lock (_pictureGate)
        {
            (layout, worn) = (_window, _wornGuid);
        }

        if (layout is null && worn is not null)
        {
            var asked = await CallAsync("sheet", new JsonObject { ["section"] = "examine", ["guid"] = worn }, cancel).ConfigureAwait(false);
            if (asked.Body is JsonObject given && given["window"] is JsonObject window)
            {
                layout = (JsonObject)window.DeepClone();
                lock (_pictureGate)
                {
                    _window = layout;
                }
            }
        }

        if (layout is not null)
        {
            var frame = (JsonObject)layout.DeepClone();
            frame["title"] = sheet["name"]?.DeepClone();
            sheet["window"] = frame;
        }
    }

    /// <summary>An examine order from the page: <c>{guid, appraise:true}</c>.</summary>
    /// <param name="body">The request's body.</param>
    /// <param name="cancel">Ends the call.</param>
    public Task<(int Status, JsonObject Body)> ExaminePostAsync(byte[] body, CancellationToken cancel)
    {
        if (ReadBody(body) is not { } args)
        {
            return Task.FromResult((400, Refusal("the body is not a JSON object")));
        }

        foreach (var (key, _) in args)
        {
            if (key is not ("guid" or "appraise"))
            {
                return Task.FromResult((400, Refusal($"'{key}' is not part of an examine: give guid and appraise")));
            }
        }

        if (args["appraise"] is not JsonValue a || a.GetValueKind() != JsonValueKind.True)
        {
            return Task.FromResult((400, Refusal("appraise is true: a look at the piece without one is GET /api/examine")));
        }

        return ExamineAsync(Guid(args), true, cancel);
    }

    /// <summary>
    /// A picture of her from the page: the <c>doll_render</c> tool, at most once in <see cref="DollRenderEvery"/> (<c>too-soon</c>); a drawn picture's
    /// report is kept as the doll's <c>picture</c>.
    /// </summary>
    /// <param name="body">The request's body: <c>{}</c> or <c>{stance}</c>.</param>
    /// <param name="cancel">Ends the call.</param>
    public async Task<(int Status, JsonObject Body)> DollRenderAsync(byte[] body, CancellationToken cancel)
    {
        if (ReadBody(body) is not { } read)
        {
            return (400, Refusal("the body is not a JSON object"));
        }

        var args = new JsonObject { ["why"] = Why };
        foreach (var (key, value) in read)
        {
            if (key != "stance" || value is not JsonValue v || !v.TryGetValue<string>(out var stance) || stance is not ("combat" or "rest"))
            {
                return (400, Refusal("a picture takes nothing, or stance combat or rest"));
            }

            args["stance"] = stance;
        }

        var now = _clock.GetUtcNow();
        lock (_pictureGate)
        {
            if (_renderAsked is { } asked && now - asked < DollRenderEvery)
            {
                var ago = (now - asked).TotalSeconds;
                return (200, new JsonObject { ["ok"] = false, ["refused"] = string.Create(CultureInfo.InvariantCulture, $"too-soon: the page asked for a picture {ago:0} s ago; it asks at most once in {DollRenderEvery.TotalSeconds:0} s") });
            }

            _renderAsked = now;
        }

        var answer = await CallAsync("doll_render", args, cancel, keepAnswer: true).ConfigureAwait(false);
        if (answer.Body is JsonObject drawn)
        {
            var said = drawn["state"] is JsonValue state && state.TryGetValue<string>(out var text) ? text : null;
            lock (_pictureGate)
            {
                if (said == "done")
                {
                    _picture = Picture(drawn);
                    _pendingRender = null;
                }
                else if (said is "running" or McpTools.NotTakenState && drawn["id"] is JsonValue idNode && idNode.TryGetValue<string>(out var id) && SteerOrder.IsId(id))
                {
                    _pendingRender = id;
                }
            }
        }

        return (200, Answer(answer));
    }

    /// <summary>Answers one order from the page: the tool's answer, or the page's own refusal of a bad body (400).</summary>
    /// <param name="path">The endpoint: /api/wear, /api/pin, /api/unpin or /api/discard.</param>
    /// <param name="body">The request's body.</param>
    /// <param name="cancel">Ends the call.</param>
    public async Task<(int Status, JsonObject Body)> PostAsync(string path, byte[] body, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (ReadBody(body) is not { } args)
        {
            return (400, Refusal("the body is not a JSON object"));
        }

        if (path is "/api/autopilot/check" or "/api/autopilot/reload")
        {
            if (args.Count != 2 || Guid(args) is null || !long.TryParse(Text(args["boot"]), NumberStyles.None, CultureInfo.InvariantCulture, out var boot) || boot <= 0)
            {
                return (400, Refusal("the displayed character and game session are required"));
            }

            args["preview"] = path == "/api/autopilot/check";
            return (200, Answer(await CallAsync("gear_reload", args, cancel, keepAnswer: true).ConfigureAwait(false)));
        }

        var (tool, call, problem) = path switch
        {
            "/api/wear" => Wear(args),
            "/api/pin" => Pin(args),
            "/api/unpin" => Unpin(args),
            "/api/discard" => Discard(args),
            _ => (null, null, "no such order"),
        };
        if (problem is not null)
        {
            return (path is "/api/wear" or "/api/pin" or "/api/unpin" or "/api/discard" ? 400 : 404, Refusal(problem));
        }

        return (200, Answer(await CallAsync(tool!, call!, cancel, keepAnswer: true).ConfigureAwait(false)));
    }

    /// <summary>Follows one order: the <c>wait</c> tool until it is final, for up to <see cref="WaitSeconds"/>.</summary>
    /// <param name="id">The order's or item's id, as an answer gave it.</param>
    /// <param name="cancel">Ends the wait.</param>
    public async Task<(int Status, JsonObject Body)> WaitAsync(string? id, CancellationToken cancel)
    {
        if (id is null || !SteerOrder.IsId(id))
        {
            return (400, Refusal("id is an order's id, as an answer gave it"));
        }

        var args = new JsonObject { ["ids"] = new JsonArray(id), ["until"] = "final", ["timeout_s"] = WaitSeconds };
        return (200, Answer(await CallAsync("wait", args, cancel, keepAnswer: true).ConfigureAwait(false)));
    }

    /// <summary>The <c>instruct</c> call of a wear: one <c>equip</c> item, with <c>pin=yes</c> and its lifetime when the body asks to keep it on.</summary>
    /// <param name="body">{guid, pin?: {level?|hours?}}.</param>
    internal static (string? Tool, JsonObject? Args, string? Problem) Wear(JsonObject body)
    {
        if (Guid(body) is not { } guid)
        {
            return (null, null, "guid is the piece's id (0x and eight hex digits)");
        }

        var item = new JsonObject { ["do"] = "equip", ["guid"] = guid };
        if (body["pin"] is { } pinNode)
        {
            if (pinNode is not JsonObject pin)
            {
                return (null, null, "pin is {} (forever), {\"level\":n} or {\"hours\":h}");
            }

            if (Until(pin, item) is { } problem)
            {
                return (null, null, problem);
            }

            item["pin"] = "yes";
        }

        return ("instruct", new JsonObject { ["items"] = new JsonArray(item), ["why"] = Why }, null);
    }

    /// <summary>The <c>policy</c> call of a pin: forever, or until a level or for some hours.</summary>
    /// <param name="body">{guid, level?|hours?}.</param>
    internal static (string? Tool, JsonObject? Args, string? Problem) Pin(JsonObject body)
    {
        if (Guid(body) is not { } guid)
        {
            return (null, null, "guid is the piece's id (0x and eight hex digits)");
        }

        var args = new JsonObject { ["set"] = "pin", ["value"] = guid, ["why"] = Why };
        var lifetime = new JsonObject();
        foreach (var name in new[] { "level", "hours" })
        {
            if (body[name] is { } value)
            {
                lifetime[name] = value.DeepClone();
            }
        }

        return Until(lifetime, args) is { } problem ? (null, null, problem) : ("policy", args, null);
    }

    /// <summary>The <c>policy</c> call of an unpin.</summary>
    /// <param name="body">{guid}.</param>
    internal static (string? Tool, JsonObject? Args, string? Problem) Unpin(JsonObject body) =>
        Guid(body) is { } guid
            ? ("policy", new JsonObject { ["set"] = "unpin", ["value"] = guid, ["why"] = Why }, null)
            : (null, null, "guid is the piece's id (0x and eight hex digits)");

    /// <summary>The <c>storage_order</c> call of a discard, which routes each piece by where it is.</summary>
    /// <param name="body">{guids: [...]}.</param>
    internal static (string? Tool, JsonObject? Args, string? Problem) Discard(JsonObject body)
    {
        if (body["guids"] is not JsonArray list || list.Count is 0 or > McpTools.StorageOrderMax)
        {
            return (null, null, string.Create(CultureInfo.InvariantCulture, $"guids lists 1 to {McpTools.StorageOrderMax} pieces"));
        }

        var guids = new JsonArray();
        foreach (var node in list)
        {
            if (node is not JsonValue v || !v.TryGetValue<string>(out var text) || !GuidPattern().IsMatch(text))
            {
                return (null, null, "each of guids is a piece's id (0x and eight hex digits)");
            }

            guids.Add(text);
        }

        return ("storage_order", new JsonObject { ["op"] = "discard", ["items"] = guids, ["why"] = Why }, null);
    }

    // A pin's lifetime, written onto the tool's args: none is forever; level is a whole number from 1 (until_level); hours a number over 0 (until_hours).
    private static string? Until(JsonObject pin, JsonObject args)
    {
        foreach (var (key, _) in pin)
        {
            if (key is not ("level" or "hours"))
            {
                return $"'{key}' is not part of a pin: give level or hours, or neither for forever";
            }
        }

        var level = pin["level"];
        var hours = pin["hours"];
        if (level is not null && hours is not null)
        {
            return "a pin ends by a level or after some hours, not both";
        }

        if (level is not null)
        {
            if (level is not JsonValue lv || lv.GetValueKind() != JsonValueKind.Number || !lv.TryGetValue<int>(out var n) || n < 1)
            {
                return "level is a whole number from 1";
            }

            args["until_level"] = n;
        }

        if (hours is not null)
        {
            if (hours is not JsonValue hv || hv.GetValueKind() != JsonValueKind.Number || !hv.TryGetValue<double>(out var h) || !(h > 0) || double.IsInfinity(h))
            {
                return "hours is a number over 0";
            }

            args["until_hours"] = h;
        }

        return null;
    }

    // The picture's facts from a doll_render report or answer: its evidence's file, stance, size, time and gear.
    private static JsonObject Picture(JsonObject report)
    {
        var evidence = report["evidence"] as JsonObject ?? report;
        var picture = new JsonObject();
        foreach (var key in new[] { "file", "stance", "width", "height", "utc", "gear" })
        {
            picture[key] = evidence[key]?.DeepClone();
        }

        return picture;
    }

    // The pending render's report once it is final, and the run's last drawn picture when this process has seen none, both read from the outbox.
    private void SettlePicture()
    {
        if (_runDirectory() is not { } run)
        {
            return;
        }

        var outbox = Path.Combine(run, "outbox");
        string? pending;
        bool scan;
        lock (_pictureGate)
        {
            pending = _pendingRender;
            scan = _picture is null && pending is null && !string.Equals(_scannedRun, run, StringComparison.OrdinalIgnoreCase);
            if (scan)
            {
                _scannedRun = run;
            }
        }

        if (pending is not null && ReadReport(Path.Combine(outbox, pending + ".json")) is { } report && report["state"] is JsonValue s && s.TryGetValue<string>(out var state) && state != "running")
        {
            lock (_pictureGate)
            {
                if (_pendingRender == pending)
                {
                    _pendingRender = null;
                    if (state == "done")
                    {
                        _picture = Picture(report);
                    }
                }
            }

            return;
        }

        if (!scan || !Directory.Exists(outbox))
        {
            return;
        }

        FileInfo[] newest;
        try
        {
            newest = [.. new DirectoryInfo(outbox).EnumerateFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Take(OutboxReportsRead)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var file in newest)
        {
            if (ReadReport(file.FullName) is { } found && Text(found["kind"]) == SteerKinds.DollRender && Text(found["state"]) == "done"
                && found["evidence"] is JsonObject evidence && Text(evidence["stance"]) == "combat")
            {
                lock (_pictureGate)
                {
                    _picture ??= Picture(found);
                }

                return;
            }
        }
    }

    private static JsonObject? ReadReport(string path)
    {
        try
        {
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static JsonObject? ReadBody(byte[] body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Guid(JsonObject body) => body["guid"] is JsonValue v && v.TryGetValue<string>(out var s) && GuidPattern().IsMatch(s) ? s : null;

    // Every page of the storage list (where=all), joined; the notes of the first page.
    private async Task<JsonObject> StorageAsync(CancellationToken cancel)
    {
        var items = new JsonArray();
        JsonNode? notes = null;
        for (var page = 1; page <= StoragePages; page++)
        {
            var answer = await CallAsync("storage", new JsonObject { ["where"] = "all", ["page"] = page }, cancel).ConfigureAwait(false);
            if (answer.Body is not JsonObject body)
            {
                return new JsonObject { ["missing"] = answer.Refusal ?? "no answer", ["items"] = items };
            }

            notes ??= body["notes"]?.DeepClone();
            foreach (var item in body["items"] as JsonArray ?? [])
            {
                items.Add(item?.DeepClone());
            }

            if (body["pages"] is not JsonValue pages || !pages.TryGetValue<int>(out var count) || page >= count)
            {
                break;
            }
        }

        return new JsonObject { ["notes"] = notes, ["items"] = items };
    }

    // One tool call, recorded in the call log with the page as its source. A read's answer is not recorded: an open page reads every
    // few seconds, and a sheet is tens of thousands of characters.
    private async Task<ToolAnswer> CallAsync(string name, JsonObject args, CancellationToken cancel, bool keepAnswer = false)
    {
        if (!_tools.TryGetValue(name, out var tool))
        {
            return ToolAnswer.Refused($"not-listed: this server lists no {name} tool");
        }

        var started = Stopwatch.GetTimestamp();
        var request = new JsonObject { ["via"] = "gear-page", ["name"] = name, ["arguments"] = args.DeepClone() }.ToJsonString();
        ToolAnswer answer;
        try
        {
            answer = await (tool.Whole ?? tool.Run)(args, cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            answer = ToolAnswer.Refused("error: " + e.GetType().Name);
        }

        var text = answer.Refusal is { } refused ? "refused:" + refused : !keepAnswer ? "(not kept: a read)" : answer.Body?.ToJsonString() ?? "null";
        _calls?.Record(request, text, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return answer;
    }

    // Read whole, a sheet still comes as text when it is an earlier order's (stale says why) or is not JSON.
    private static JsonNode Sheet(ToolAnswer answer) => answer.Body is JsonObject body && body["pages"] is null
        ? body.DeepClone()
        : new JsonObject { ["missing"] = answer.Refusal ?? Text((answer.Body as JsonObject)?["stale"]) ?? "the sheet on file could not be read" };

    private static JsonObject Answer(ToolAnswer answer) => answer.Refusal is { } refused
        ? new JsonObject { ["ok"] = false, ["refused"] = refused }
        : new JsonObject { ["ok"] = true, ["answer"] = answer.Body?.DeepClone() };

    private static JsonObject Refusal(string why) => new() { ["ok"] = false, ["refused"] = "bad-request: " + why };
}
