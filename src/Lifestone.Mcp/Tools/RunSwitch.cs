using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The tools of a server started with <c>--mcp-runs-root</c> (docs/instructions.md section 7, "Starting and rebuilding the server"): each call
/// goes to the run <see cref="RunPicker"/> picks now. Every run read gets its own <see cref="McpTools"/> over its own <see cref="RunFolder"/>, so
/// its writer lock, its order ids, its budgets and its digest's since_last stay with that run. The tool list is the role's, the same for every
/// run, with <c>runs</c> added.
/// </summary>
public sealed class RunSwitch : IDisposable
{
    private readonly RunPicker _picker;
    private readonly Func<RunFolder, McpTools> _make;
    private readonly Dictionary<string, (RunFolder Folder, McpTools Tools)> _open = new(RunPicker.PathComparer);
    private readonly Lock _gate = new();
    private readonly RunFolder _template;
    private readonly TextWriter? _note;
    private RunSeen? _lastRead;

    /// <summary>Creates the switch.</summary>
    /// <param name="picker">Picks the run.</param>
    /// <param name="make">Makes a run's tools over its folder (the role, the log, the redactor and the bot are the server's).</param>
    /// <param name="note">Where a change of run is noted (the server's stderr), or null.</param>
    public RunSwitch(RunPicker picker, Func<RunFolder, McpTools> make, TextWriter? note = null)
    {
        _picker = picker ?? throw new ArgumentNullException(nameof(picker));
        _make = make ?? throw new ArgumentNullException(nameof(make));
        _note = note;

        // The tool list is the same for every run: it is read once from tools over the root, which no call ever reaches.
        _template = new RunFolder(picker.Root);
        var tools = new List<ToolSpec>();
        var template = make(_template);
        GearReload = template.GearReload with
        {
            Run = (args, cancel) =>
            {
                var (run, why) = _picker.Current();
                return run is null ? Task.FromResult(ToolAnswer.Refused(why)) : ToolsOf(run).GearReload.Run(args, cancel);
            },
        };
        foreach (var spec in template.All)
        {
            if (spec.Name == "help")
            {
                tools.Add(RunsTool());
            }

            tools.Add(spec with
            {
                Run = (args, cancel) => Call(spec.Name, args, false, cancel),
                Whole = spec.Whole is null ? null : (args, cancel) => Call(spec.Name, args, true, cancel),
            });
        }

        All = tools;
    }

    /// <summary>The tools, as the server lists them.</summary>
    public IReadOnlyList<ToolSpec> All { get; }
    internal ToolSpec GearReload { get; }

    /// <summary>The folder of the run every call reads now, or null when the root holds none (the gear page's picture of her is read from it).</summary>
    public string? CurrentDirectory => _picker.Current().Run?.Directory;

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var (folder, _) in _open.Values)
            {
                folder.Dispose();
            }

            _open.Clear();
        }

        _template.Dispose();
    }

    private async Task<ToolAnswer> Call(string name, JsonObject args, bool whole, CancellationToken cancel)
    {
        var (run, why) = _picker.Current();
        if (run is null)
        {
            return ToolAnswer.Refused(why);
        }

        var tool = ToolsOf(run).All.Single(t => t.Name == name);
        var answer = await (whole ? tool.Whole! : tool.Run)(args, cancel).ConfigureAwait(false);
        if (name == "help" && answer.Body is JsonObject help)
        {
            help["run"] = new JsonObject { ["name"] = run.Name, ["live"] = run.Live, ["picked"] = why, ["mode"] = _picker.SelectionMode };
            if (help["tools"] is JsonArray listed)
            {
                listed.Add(new JsonObject { ["name"] = "runs", ["does"] = RunsDescription });
            }
        }

        return answer;
    }

    private McpTools ToolsOf(RunSeen run)
    {
        lock (_gate)
        {
            if (!_open.TryGetValue(run.Directory, out var open))
            {
                var folder = new RunFolder(run.Directory);
                open = (folder, _make(folder));
                _open[run.Directory] = open;
            }

            if (_lastRead is null || !RunPicker.PathComparer.Equals(_lastRead.Directory, run.Directory))
            {
                _note?.WriteLine($"lifestone-mcp: reading run {run.Name}{(_lastRead is null ? string.Empty : " (was " + _lastRead.Name + ")")}");
                _lastRead = run;
            }

            return open.Tools;
        }
    }

    private const string RunsDescription = "The runs in the server's search, the newest first: each folder's name, how many seconds ago its status.json was written, and whether a desk is writing it now (live). current is the run every other tool reads now, checked at every call.";

    private ToolSpec RunsTool() => new(
        "runs",
        RunsDescription,
        new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false },
        true,
        (_, _) =>
        {
            var (current, why) = _picker.Current();
            var runs = _picker.List();
            return Task.FromResult(new ToolAnswer(new JsonObject
            {
                ["current"] = current is null ? null : new JsonObject { ["name"] = current.Name, ["live"] = current.Live, ["status_age_s"] = current.AgeSeconds, ["picked"] = why },
                ["live_seconds"] = RunPicker.LiveSeconds,
                ["runs"] = new JsonArray([.. runs.Take(50).Select(r => (JsonNode)new JsonObject
                {
                    ["name"] = r.Name,
                    ["status_age_s"] = r.AgeSeconds,
                    ["status_utc"] = r.Written.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                    ["live"] = r.Live,
                })]),
                ["count"] = runs.Count,
            }));
        });
}
