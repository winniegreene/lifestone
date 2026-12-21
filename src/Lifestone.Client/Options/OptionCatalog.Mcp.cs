namespace Lifestone.Client.Options;

public static partial class OptionCatalog
{
    /// <summary>
    /// The Lifestone MCP server's options (M7 slice S1, docs/instructions.md section 7; parsed by src/Lifestone.Mcp/McpOptions.cs). A model client
    /// starts the server over stdio; the server reads one character's run folder and the game's log, and writes only the desk's inbox.
    /// </summary>
    public static OptionGroup Mcp() => new("MCP server", "dotnet Lifestone.Mcp.dll",
    [
        new("--mcp-run-dir", "DIR", "The character's run folder, the steer desk's --autopilot-steer-dir (cache/avatar/<run>). This or --mcp-runs-root is required."),
        new("--mcp-runs-root", "DIR", "A folder of run folders (cache/avatar): each call reads the run whose status.json was written last, and the runs tool lists them. In place of --mcp-run-dir."),
        new("--mcp-log", "FILE", "The game's log file (lifestone.log under the run's user data). Without it the log tool answers no-log."),
        new("--mcp-role", "observer|director|owner", "What the server's tools may do (default observer). It comes from the command line, never from the model."),
        new("--mcp-hide-file", "FILE", "Names to hide in everything the server returns, one a line (keep the file out of the repository). Each whole-word match reads [hidden]."),
        new("--mcp-bot-dir", "DIR", "The buff bot's desk folder, server/runtime/buffbot/desk (docs/bot-orders.md). With it the server lists bot_status, bot_inventory and bot_report, and for the owner role bot_order."),
        new("--mcp-web", "PORT", "Also serves the owner's gear page on http://127.0.0.1:PORT/ (docs/gear-page.md). It binds 127.0.0.1 only, and needs --mcp-role=owner."),
        new("--mcp-web-only", null, "Serves the gear page alone, with no stdio protocol; the process lives until it is stopped. Needs --mcp-web."),
        new("--mcp-web-run-root", "DIR", "Adds a linked worktree's cache/avatar to gear-page discovery and prefers a live Qwinnie run. Repeatable. Needs --mcp-web-only and --mcp-runs-root."),
        new("--mcp-live-script", "FILE", "The script that captures her game window for the gear page's live view, tools/live-view.ps1 (docs/gear-page.md, \"The live view\"). Needs --mcp-web and --mcp-live-match."),
        new("--mcp-live-match", "TEXT", "The text her game's command line holds, which names the window the live view captures, such as account=qwinnie. Needs --mcp-live-script."),
    ]);
}
