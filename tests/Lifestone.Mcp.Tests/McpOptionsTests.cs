namespace Lifestone.Mcp.Tests;

/// <summary>The command line: the run folder is required, unknown options and roles are refused by name, the role defaults to observer.</summary>
public sealed class McpOptionsTests
{
    [Fact]
    public void A_full_command_line_parses()
    {
        Assert.Null(McpOptions.TryParse(["--mcp-run-dir=cache/avatar/r1", "--mcp-log=x.log", "--mcp-role=director", "--mcp-hide-file=h.txt"], out var options));
        Assert.Equal(new McpOptions("cache/avatar/r1", "x.log", McpRole.Director, "h.txt"), options);
    }

    [Fact]
    public void The_role_defaults_to_observer_and_the_log_is_optional()
    {
        Assert.Null(McpOptions.TryParse(["--mcp-run-dir=r"], out var options));
        Assert.Equal(McpRole.Observer, options!.Role);
        Assert.Null(options.LogFile);
    }

    [Fact]
    public void The_standalone_gear_page_can_search_several_worktrees_or_pin_one_run()
    {
        string[] web = ["--mcp-web-only", "--mcp-web=8787", "--mcp-role=owner"];
        Assert.Null(McpOptions.TryParse([.. web, "--mcp-runs-root=cache/avatar", "--mcp-web-run-root=cache/avatar", "--mcp-web-run-root=linked tree/cache/avatar"], out var discovery));
        Assert.Equal("cache/avatar", discovery!.RunsRoot);
        Assert.Equal(["cache/avatar", "linked tree/cache/avatar"], discovery.WebRunRoots);

        Assert.Null(McpOptions.TryParse([.. web, "--mcp-run-dir=linked tree/cache/avatar/daily"], out var pinned));
        Assert.Equal("linked tree/cache/avatar/daily", pinned!.RunDirectory);
        Assert.Null(pinned.WebRunRoots);
    }

    [Theory]
    [InlineData("no-run-dir")]
    [InlineData("unknown-option", "--mcp-run-dir=r", "--run-dir=r")]
    [InlineData("bad-role", "--mcp-run-dir=r", "--mcp-role=admin")]
    [InlineData("web-run-root-needs-discovery", "--mcp-runs-root=r", "--mcp-web-run-root=other")]
    [InlineData("web-run-root-needs-discovery", "--mcp-run-dir=r", "--mcp-web-only", "--mcp-web=8787", "--mcp-role=owner", "--mcp-web-run-root=other")]
    public void Bad_command_lines_are_refused_by_name(string token, params string[] args)
    {
        Assert.StartsWith(token, McpOptions.TryParse(args, out var options), StringComparison.Ordinal);
        Assert.Null(options);
    }
}
