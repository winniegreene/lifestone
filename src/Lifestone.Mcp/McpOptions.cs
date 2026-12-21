namespace Lifestone.Mcp;

/// <summary>The MCP server's role: what its tools may do. It comes from the command line, never from the model.</summary>
public enum McpRole
{
    /// <summary>Reads only. Its desk probes (sheet) go through the inbox without the writer lock, which only a director's or the owner's act call takes.</summary>
    Observer,

    /// <summary>The model's own role: may queue instructions (slice S3).</summary>
    Director,

    /// <summary>The owner's role: everything the director may, and the owner-only kinds (slice S3).</summary>
    Owner,
}

/// <summary>
/// The MCP server's options (registered in <c>src/Lifestone.Client/Options/OptionCatalog.Mcp.cs</c>). Unknown options and
/// bad values are refused by name, so a typo never starts a server bound to the wrong folder.
/// </summary>
/// <param name="RunDirectory">The character's run folder (the steer desk's <c>--autopilot-steer-dir</c>), or null with <paramref name="RunsRoot"/>.</param>
/// <param name="LogFile">The game's log file, or null when the log tools answer <c>no-log</c>.</param>
/// <param name="Role">The role.</param>
/// <param name="HideFile">A file of names to hide (one a line), or null.</param>
/// <param name="BotDirectory">The buff bot's desk folder (docs/bot-orders.md), or null when the server has no bot tools.</param>
/// <param name="RunsRoot">A folder of run folders (cache/avatar): each call reads the one whose status.json was written last; null with <paramref name="RunDirectory"/>.</param>
/// <param name="WebPort">The gear page's port on 127.0.0.1 (docs/gear-page.md), or null when the server serves no page.</param>
/// <param name="WebOnly">True: the page alone, with no stdio protocol; the process lives until it is stopped.</param>
/// <param name="LiveScript">The script that captures her game window for the page's live view (tools/live-view.ps1), or null: the page has none.</param>
/// <param name="LiveMatch">The text her game's command line holds, which names the window <paramref name="LiveScript"/> captures; set with it.</param>
public sealed record McpOptions(string? RunDirectory, string? LogFile, McpRole Role, string? HideFile, string? BotDirectory = null, string? RunsRoot = null, int? WebPort = null, bool WebOnly = false, string? LiveScript = null, string? LiveMatch = null)
{
    internal IReadOnlyList<string>? WebRunRoots { get; init; }

    /// <summary>Parses the command line, or returns why it cannot.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="options">The options, when parsed.</param>
    /// <returns>Null when parsed, else the refusal.</returns>
    public static string? TryParse(IReadOnlyList<string> args, out McpOptions? options)
    {
        ArgumentNullException.ThrowIfNull(args);
        options = null;
        string? run = null, root = null, log = null, hide = null, bot = null, liveScript = null, liveMatch = null;
        int? webPort = null;
        var webOnly = false;
        var webRunRoots = new List<string>();
        var role = McpRole.Observer;
        foreach (var arg in args)
        {
            var eq = arg.IndexOf('=', StringComparison.Ordinal);
            var name = eq < 0 ? arg : arg[..eq];
            var value = eq < 0 ? null : arg[(eq + 1)..];
            switch (name)
            {
                case "--mcp-run-dir":
                    run = value;
                    break;
                case "--mcp-runs-root":
                    root = value;
                    break;
                case "--mcp-web-run-root":
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        return "bad-args: --mcp-web-run-root needs a directory";
                    }

                    webRunRoots.Add(value);
                    break;
                case "--mcp-log":
                    log = value;
                    break;
                case "--mcp-hide-file":
                    hide = value;
                    break;
                case "--mcp-bot-dir":
                    bot = value;
                    break;
                case "--mcp-web":
                    if (!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
                    {
                        return $"bad-port: --mcp-web takes a port from 1 to 65535, not '{value}'";
                    }

                    webPort = port;
                    break;
                case "--mcp-web-only":
                    if (value is not null)
                    {
                        return "bad-args: --mcp-web-only takes no value";
                    }

                    webOnly = true;
                    break;
                case "--mcp-live-script":
                    liveScript = value;
                    break;
                case "--mcp-live-match":
                    liveMatch = value;
                    break;
                case "--mcp-role":
                    if (!TryRole(value, out role))
                    {
                        return $"bad-role: --mcp-role takes observer, director or owner, not '{value}'";
                    }

                    break;
                default:
                    return $"unknown-option: {name} (the options are --mcp-run-dir, --mcp-runs-root, --mcp-log, --mcp-role, --mcp-hide-file, --mcp-bot-dir, --mcp-web, --mcp-web-only, --mcp-web-run-root, --mcp-live-script and --mcp-live-match)";
            }
        }

        var hasRun = !string.IsNullOrWhiteSpace(run);
        var hasRoot = !string.IsNullOrWhiteSpace(root);
        if (hasRun == hasRoot)
        {
            return hasRun
                ? "two-run-options: give --mcp-run-dir=DIR (one run) or --mcp-runs-root=DIR (whichever run under it was written last), not both"
                : "no-run-dir: --mcp-run-dir=DIR (the run's steer folder, cache/avatar/<run>) or --mcp-runs-root=DIR (cache/avatar: whichever run under it was written last) is required";
        }

        if (webOnly && webPort is null)
        {
            return "web-only-needs-port: --mcp-web-only serves the gear page alone, so it needs --mcp-web=<port>";
        }

        if (webRunRoots.Count > 0 && (!webOnly || !hasRoot))
        {
            return "web-run-root-needs-discovery: --mcp-web-run-root needs --mcp-web-only and --mcp-runs-root";
        }

        // The page acts as the owner (docs/gear-page.md): a server of another role serves none.
        if (webPort is not null && role != McpRole.Owner)
        {
            return "web-needs-owner: --mcp-web serves the owner's gear page, so it needs --mcp-role=owner";
        }

        var hasScript = !string.IsNullOrWhiteSpace(liveScript);
        var hasMatch = !string.IsNullOrWhiteSpace(liveMatch);
        if (hasScript != hasMatch)
        {
            return "live-needs-both: --mcp-live-script (the capture script) and --mcp-live-match (the text her game's command line holds) go together";
        }

        if (hasScript && webPort is null)
        {
            return "live-needs-port: the live view is part of the gear page, so --mcp-live-script needs --mcp-web=<port>";
        }

        options = new McpOptions(hasRun ? run : null, string.IsNullOrWhiteSpace(log) ? null : log, role, string.IsNullOrWhiteSpace(hide) ? null : hide, string.IsNullOrWhiteSpace(bot) ? null : bot, hasRoot ? root : null, webPort, webOnly,
            hasScript ? liveScript : null, hasMatch ? liveMatch : null)
        {
            WebRunRoots = webRunRoots.Count > 0 ? webRunRoots.ToArray() : null,
        };
        return null;
    }

    private static bool TryRole(string? value, out McpRole role)
    {
        switch (value)
        {
            case "observer":
                role = McpRole.Observer;
                return true;
            case "director":
                role = McpRole.Director;
                return true;
            case "owner":
                role = McpRole.Owner;
                return true;
            default:
                role = McpRole.Observer;
                return false;
        }
    }
}
