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
public sealed record McpOptions(string? RunDirectory, string? LogFile, McpRole Role, string? HideFile, string? BotDirectory = null, string? RunsRoot = null)
{
    /// <summary>Parses the command line, or returns why it cannot.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="options">The options, when parsed.</param>
    /// <returns>Null when parsed, else the refusal.</returns>
    public static string? TryParse(IReadOnlyList<string> args, out McpOptions? options)
    {
        ArgumentNullException.ThrowIfNull(args);
        options = null;
        string? run = null, root = null, log = null, hide = null, bot = null;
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
                case "--mcp-log":
                    log = value;
                    break;
                case "--mcp-hide-file":
                    hide = value;
                    break;
                case "--mcp-bot-dir":
                    bot = value;
                    break;
                case "--mcp-role":
                    if (!TryRole(value, out role))
                    {
                        return $"bad-role: --mcp-role takes observer, director or owner, not '{value}'";
                    }

                    break;
                default:
                    return $"unknown-option: {name} (the options are --mcp-run-dir, --mcp-runs-root, --mcp-log, --mcp-role, --mcp-hide-file and --mcp-bot-dir)";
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

        options = new McpOptions(hasRun ? run : null, string.IsNullOrWhiteSpace(log) ? null : log, role, string.IsNullOrWhiteSpace(hide) ? null : hide, string.IsNullOrWhiteSpace(bot) ? null : bot, hasRoot ? root : null);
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
