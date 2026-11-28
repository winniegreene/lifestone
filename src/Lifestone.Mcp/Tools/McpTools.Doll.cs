using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The gear page's doll (docs/gear-page.md, "The doll"): the <c>doll</c> and <c>examine</c> sheet sections, read through the <c>sheet</c> tool (examine
/// takes a piece's <c>guid</c> and <c>appraise</c>), and <c>doll_render</c>, the owner's order for a picture of her figure.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>The paper doll's layout and what each slot shows.</summary>
    public const string DollSection = "doll";

    /// <summary>One piece as the game's inspection window shows it.</summary>
    public const string ExamineSection = "examine";

    /// <summary>
    /// How long an examine with <c>appraise</c> waits for the desk: a sheet's own wait, plus the desk's one wait for the server's appraisal, which is
    /// bounded by the client's appraise timeout (<see cref="ActionPolicy.IdentifySeconds"/>, OrderDesk.Examine.cs).
    /// </summary>
    public static readonly TimeSpan AppraiseWait = SheetWait + TimeSpan.FromSeconds(ActionPolicy.IdentifySeconds);

    /// <summary>
    /// How long <c>doll_render</c> waits for the desk's report: the desk's own spacing of two renders (<see cref="OrderDesk.MinDollSeconds"/>), which
    /// covers its inbox poll and the frame it draws in. A render that ends later is still read: the order stands and its report comes.
    /// </summary>
    public static readonly TimeSpan DollRenderWait = TimeSpan.FromSeconds(OrderDesk.MinDollSeconds);

    /// <summary>The stances <c>doll_render</c> takes.</summary>
    public static IReadOnlyList<string> DollStances { get; } = ["combat", "rest"];

    /// <summary>The sections the sheet tool takes: the desk's, and the doll's two, named here until every desk build lists them.</summary>
    public static IReadOnlyList<string> SheetSections { get; } = [.. SteerPicture.AllSections.Union([DollSection, ExamineSection], StringComparer.Ordinal)];

    private const string SheetDollWords = "doll gives the paper doll's panel, the figure's rectangle and each slot's place, background and the piece it shows, as the game's layout gives them, and gear, a hash of what she wears. examine (guid required) gives one piece as the game's inspection window shows it: its window, title, icon and lines with their colours; appraised false with no lines until the server appraises it, which appraise=true asks for first.";

    private static readonly string[] DollRenderArgs = ["why", "stance"];

    [GeneratedRegex("^0x[0-9A-Fa-f]{8}$")]
    private static partial Regex PieceGuid();

    // The examine arguments: guid and appraise belong to examine only, and examine needs a guid.
    private static (string? Guid, bool Appraise, ToolAnswer? Refusal) ExamineArgs(string section, JsonObject args)
    {
        if (section != ExamineSection)
        {
            return args["guid"] is not null || args["appraise"] is not null
                ? (null, false, ToolAnswer.Refused("bad-args: guid and appraise belong to section examine"))
                : (null, false, null);
        }

        if (Arg(args, "guid") is not { } guid || !PieceGuid().IsMatch(guid))
        {
            return (null, false, ToolAnswer.Refused("bad-args: examine needs guid, the piece's id (0x and eight hex digits)"));
        }

        return TryBool(args, "appraise", out var appraise)
            ? (guid, appraise, null)
            : (null, false, ToolAnswer.Refused("bad-args: appraise is true or false"));
    }

    // True when an examine sheet's text names a piece other than guid (or none): such a sheet is never answered as that piece's.
    private static bool OtherPiece(string text, string guid)
    {
        try
        {
            return JsonNode.Parse(text) is not JsonObject sheet || Str(sheet["guid"]) is not { } named || !string.Equals(named, guid, StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return true;
        }
    }

    private ToolSpec DollRenderTool() => new(
        "doll_render",
        string.Create(CultureInfo.InvariantCulture, $"Asks the game to draw her figure alone, as the paper doll draws it, in a stance ({string.Join(" or ", DollStances)}, default combat), into the run folder's shots/doll-<stance>.png; the game draws at most one every {OrderDesk.MinDollSeconds:0} s and refuses a stance her motion table lacks (no-stance). why is required. Answers within {DollRenderWait.TotalSeconds:0} s: {{id, state, name, detail, evidence}}, the evidence holding the file, its size, when it was drawn and gear, the hash the doll sheet's gear is compared with; or state {NotTakenState} when the desk has not answered yet (follow it with wait). The owner's alone; it spends no budget."),
        Schema(("why", Text("Why, for her log (required)."), true), ("stance", Enum(DollStances), false)),
        false,
        DollRenderOrder);

    private async Task<ToolAnswer> DollRenderOrder(JsonObject args, CancellationToken cancel)
    {
        // Defence in depth: the tool is listed for the owner's role only; were it reached by another, it refuses.
        if (_role != McpRole.Owner)
        {
            return ToolAnswer.Refused($"not-allowed: doll_render is the owner's alone; this server's role is {_by}");
        }

        if (UnknownArg(args, "doll_render", DollRenderArgs) is { } unknown)
        {
            return unknown;
        }

        var why = SteerEnvelope.CleanWhy(Arg(args, "why"));
        if (why.Length == 0)
        {
            return ToolAnswer.Refused("bad-args: why is required: a few words on why she is drawn (her log keeps it)");
        }

        var body = new JsonObject();
        if (args["stance"] is not null)
        {
            if (Arg(args, "stance") is not { } stance || !DollStances.Contains(stance))
            {
                return ToolAnswer.Refused($"bad-args: stance is {string.Join(" or ", DollStances)}");
            }

            body["stance"] = stance;
        }

        var sent = await _writer.SendAsync(SteerKinds.DollRender, body, why, _by, false, InboxWriter.TakeBySeconds, null, null, cancel).ConfigureAwait(false);
        if (sent.Refusal is { } notSent)
        {
            return ToolAnswer.Refused(notSent);
        }

        var id = sent.Id!;
        JsonObject? report;
        var cancelled = false;
        try
        {
            (report, var _) = await _writer.WaitAsync(id, IsFinal, DollRenderWait, Poll, cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            (report, cancelled) = (null, true);
        }

        var answer = SentFields(id, report, InboxWriter.TakeBySeconds, cancelled);
        answer["evidence"] = report?["evidence"]?.DeepClone();
        return new ToolAnswer(CleanTree(answer));
    }
}
