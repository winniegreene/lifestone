using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Mcp.Run;

/// <summary>One run folder under the runs root, as its status.json's last write shows it.</summary>
/// <param name="Name">The folder's name (the run's name, status.run).</param>
/// <param name="Directory">The folder.</param>
/// <param name="Written">When its status.json was last written.</param>
/// <param name="AgeSeconds">Seconds since then, on the picker's clock.</param>
/// <param name="Live">True when that is within <see cref="RunPicker.LiveSeconds"/>: a desk is writing it now.</param>
public sealed record RunSeen(string Name, string Directory, DateTimeOffset Written, double AgeSeconds, bool Live)
{
    internal string? Character { get; init; }
}

/// <summary>
/// Picks the run a server started with <c>--mcp-runs-root</c> reads (docs/instructions.md section 7, "Starting and rebuilding the server"):
/// of the root's subfolders that hold a status.json, the one written last (the owner's ruling of 2026-11-24: each call reads whatever runs now;
/// two characters running at once are read in turn, whichever wrote last). A folder is listed by its status.json's write time alone, so a scan
/// costs one stat a subfolder, and the scan is kept for <see cref="Rescan"/>.
/// </summary>
public sealed class RunPicker
{
    /// <summary>
    /// Seconds of silence after which a run is not live. The desk writes status.json every 2 s and at once on a change (OrderDesk.StatusSeconds),
    /// so a status older than this is a closed desk or a stopped game.
    /// </summary>
    public const double LiveSeconds = 30;

    /// <summary>How long a scan of the root stands before the next call scans again.</summary>
    public static readonly TimeSpan Rescan = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly IReadOnlyList<string> _roots;
    private readonly bool _gearDiscovery;
    private IReadOnlyList<RunSeen>? _scan;
    private DateTimeOffset _scanned;

    /// <summary>Creates a picker over a root folder; nothing is read until a call asks.</summary>
    /// <param name="root">The folder whose subfolders are run folders (cache/avatar).</param>
    /// <param name="clock">The clock; null: the system's.</param>
    public RunPicker(string root, TimeProvider? clock = null)
        : this(root, null, clock)
    {
    }

    internal RunPicker(string root, IReadOnlyList<string>? webRunRoots, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
        _clock = clock ?? TimeProvider.System;
        _gearDiscovery = webRunRoots is not null;
        _roots = webRunRoots is null ? [Root] : webRunRoots
            .Prepend(Root)
            .Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
            .Distinct(PathComparer)
            .ToArray();
    }

    internal static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal string SelectionMode => _gearDiscovery
        ? "linked worktrees: prefers a live Qwinnie run, otherwise the newest status.json"
        : "--mcp-runs-root: each call reads the run whose status.json was written last (runs lists them)";

    /// <summary>The root folder.</summary>
    public string Root { get; }

    /// <summary>Every run folder under the root that holds a status.json, the newest first.</summary>
    public IReadOnlyList<RunSeen> List()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            if (_scan is not null && now - _scanned < Rescan)
            {
                return _scan;
            }

            var found = new List<RunSeen>();
            foreach (var root in _roots)
            {
                foreach (var dir in RunDirectories(root))
                {
                    var status = Path.Combine(dir, SteerSpool.StatusFile);
                    if (!File.Exists(status))
                    {
                        continue;
                    }

                    var written = new DateTimeOffset(File.GetLastWriteTimeUtc(status), TimeSpan.Zero);
                    var age = Math.Max(0, (now - written).TotalSeconds);
                    var character = _gearDiscovery ? ReadCharacter(status) : null;
                    if (!_gearDiscovery || character is not null)
                    {
                        found.Add(new RunSeen(Path.GetFileName(dir), dir, written, Math.Round(age, 1), age <= LiveSeconds) { Character = character });
                    }
                }
            }

            _scan = [.. found.OrderByDescending(r => r.Written)];
            _scanned = now;
            return _scan;
        }
    }

    /// <summary>The run to read now, and why: the newest status.json under the root; null when no folder under the root holds one.</summary>
    public (RunSeen? Run, string Why) Current()
    {
        var runs = List();
        if (runs.Count == 0)
        {
            return (null, "no-run: no folder under the runs root holds a status.json yet (the desk writes one 5 s after she is in the world, with --autopilot-steer-dir)");
        }

        var newest = runs[0];
        if (_gearDiscovery && newest.Live && !IsQwinnie(newest) && runs.FirstOrDefault(r => r.Live && IsQwinnie(r)) is { } qwinnie)
        {
            return (qwinnie, "the newest live Qwinnie run under the linked worktrees");
        }

        if (_gearDiscovery)
        {
            return (newest, newest.Live ? "the newest status.json under the linked worktrees" : "the newest status.json under the linked worktrees (not live)");
        }

        return (newest, newest.Live ? "the newest status.json under the root" : "the newest status.json under the root (not live: no desk is writing under the root now)");
    }

    private static bool IsQwinnie(RunSeen run) => string.Equals(run.Character, "Qwinnie", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<string> RunDirectories(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        if (!_gearDiscovery)
        {
            return Directory.EnumerateDirectories(root);
        }

        try
        {
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            {
                return [];
            }

            return Directory.GetDirectories(root, "*", options);
        }
        catch (IOException)
        {
            return []; // A linked worktree can be removed while the page is open.
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string? ReadCharacter(string status)
    {
        try
        {
            if ((File.GetAttributes(status) & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            using var stream = new FileStream(status, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("character", out var character) && character.ValueKind == JsonValueKind.Object
                && character.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
