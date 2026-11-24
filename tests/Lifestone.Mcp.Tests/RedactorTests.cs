namespace Lifestone.Mcp.Tests;

/// <summary>The redactor (docs/instructions.md section 6): nothing private leaves the server, and the game's own words stay readable.</summary>
public sealed class RedactorTests
{
    private readonly Redactor _redact = new(["Hidden Person"]);

    [Theory]
    [InlineData(@"wrote C:\Somewhere\deep\file.txt now", "wrote [path] now")]
    [InlineData(@"share \\box\share\x.txt", "share [path]")]
    [InlineData("from /var/tmp/x", "from [path]")]
    [InlineData("peer 192.0.2.7:9000 up", "peer [address] up")] // a documentation address (RFC 5737), so the repository's own scan allows it
    [InlineData("peer fe80::1ff:fe23:4567:890a%eth0 up", "peer [address] up")]
    [InlineData("loopback ::1 and 2001:0db8:0000:0000:0000:ff00:0042:8329", "loopback [address] and [address]")]
    [InlineData("mail someone@example.com today", "mail [email] today")]
    [InlineData("see https://example.org/a?b=c and more", "see [url] and more")]
    [InlineData("host box.tail1234.ts.net answered", "host [host] answered")]
    [InlineData("password=hunter2 next", "password=[hidden] next")]
    [InlineData("account: someone next", "account: [hidden] next")]
    [InlineData("said by Hidden Person today", "said by [hidden] today")]
    public void Private_text_is_replaced(string raw, string expected) => Assert.Equal(expected, _redact.Clean(raw));

    [Theory]
    [InlineData("2026-11-21T10:12:09.123Z INFO  [autopilot] cycle n=3 at 12:30:45")]
    [InlineData("Lifestone.Net.Session failed in System.Net.Sockets")]
    [InlineData("cell 0x5C4300F1 level=24 rung=cave ground=tusker-cave")]
    [InlineData("lifestone.log rolled rolls=2")]
    public void The_games_own_words_are_kept(string text) => Assert.Equal(text, _redact.Clean(text));

    [Theory]
    [InlineData(@"read server\runtime\secrets.json")]
    [InlineData("the mariadb process started")]
    [InlineData("Authorization: Bearer x")]
    public void A_line_naming_a_secret_store_is_dropped_whole(string line) => Assert.Null(_redact.Line(line));

    [Fact]
    public void A_long_line_is_cut_and_marked()
    {
        var shown = _redact.Line(new string('a', Redactor.MaxLine + 50));
        Assert.NotNull(shown);
        Assert.EndsWith("...[cut]", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void The_hide_file_is_read_and_a_missing_one_hides_nothing()
    {
        var file = Path.Combine(Path.GetTempPath(), "lifestone-mcp-hide-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllLines(file, ["# a comment", "", "Secret Name"]);
        try
        {
            Assert.Equal("[hidden] waved", Redactor.FromFile(file).Clean("Secret Name waved"));
            Assert.Equal("Secret Name waved", Redactor.FromFile(file + ".missing").Clean("Secret Name waved"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
