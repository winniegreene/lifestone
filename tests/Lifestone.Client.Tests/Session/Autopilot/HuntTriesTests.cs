using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The tries of a hunt order (docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle"; docs/commands.md, <c>/hunt</c>): the one parser every route reads them with, and the lease's own count of the
/// failures of its ground. The routes that carry them to the lease (a chat line, a model's item) are proved in <see cref="AutopilotHostTests"/>; the failures themselves, over the scripted world, in <see cref="GroundFailureTests"/>.
/// </summary>
public sealed class HuntTriesTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;

    private static HuntLease Lease(int tries, LeaseProgress? saved = null) => new("o1", "tusker-armory", new HuntUntil(HuntUntilKind.Kills, 200), At, saved, tries);

    [Theory]
    [InlineData("kills 200", HuntUntilKind.Kills, 200, null, 1, "kills 200", "kills|200|")]
    [InlineData("kills 200 tries 1", HuntUntilKind.Kills, 200, null, 1, "kills 200", "kills|200|")] // one is the default: it reads as no tries
    [InlineData("kills 200 tries 3", HuntUntilKind.Kills, 200, null, 3, "kills 200 tries 3", "kills|200||tries|3")]
    [InlineData("minutes 45 TRIES 10", HuntUntilKind.Minutes, 45, null, 10, "minutes 45 tries 10", "minutes|45||tries|10")]
    [InlineData("item 5 1234 tries 2", HuntUntilKind.Item, 5, 1234u, 2, "item 5 1234 tries 2", "item|5|1234|tries|2")]
    [InlineData("level 30 tries 4", HuntUntilKind.Level, 30, null, 4, "level 30 tries 4", "level|30||tries|4")]
    [InlineData("tapers tries 2", HuntUntilKind.Tapers, 0, null, 2, "tapers tries 2", "tapers|||tries|2")]
    [InlineData("tapers", HuntUntilKind.Tapers, 0, null, 1, "tapers", "tapers||")]
    public void The_one_parser_reads_the_end_and_its_tries(string words, HuntUntilKind kind, int n, uint? wcid, int tries, string said, string key)
    {
        var line = HuntLine.Parse(words.Split(' '), out var refusal);

        Assert.Null(refusal);
        Assert.Equal((new HuntUntil(kind, n, wcid), tries), (line!.Until, line.Tries));
        Assert.Equal((said, key), (line.Words, line.Key));
        Assert.Equal(line, HuntLine.Parse(line.Words.Split(' '), out _)); // what it says reads back as it was
    }

    [Theory]
    [InlineData("kills 5 tries 0", "bad-args")] // from 1 to HuntLine.MaxTries, by name
    [InlineData("kills 5 tries 11", "bad-args")]
    [InlineData("kills 5 tries -1", "bad-args")]
    [InlineData("kills 5 tries +2", "bad-args")]
    [InlineData("kills 5 tries 2.5", "bad-args")]
    [InlineData("kills 5 tries three", "bad-args")]
    [InlineData("kills 5 tries 99999999999", "bad-args")]
    [InlineData("kills 5 tries", "bad-args")] // no number
    [InlineData("kills tries 3 5", "bad-args")] // tries goes last
    [InlineData("tries 3 kills 5", "bad-args")]
    [InlineData("kills 5 tries 3 4", "bad-args")]
    [InlineData("kills 5 tries 2 tries 3", "bad-args")]
    [InlineData("tapers tries 0", "bad-args")]
    [InlineData("tries 3", "until-required")] // tries is no end
    [InlineData("", "until-required")]
    [InlineData("kills tries 3", "bad-args")] // the end's own count is missing
    [InlineData("item 5 tries 3", "bad-args")] // an item with no wcid
    public void A_bad_tries_is_refused_by_name_as_every_other_argument_of_the_order_is(string words, string token)
    {
        var line = HuntLine.Parse(words.Length == 0 ? [] : words.Split(' '), out var refusal);

        Assert.Null(line);
        Assert.StartsWith(token + ": ", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lease_counts_the_failures_of_its_ground_and_asks_its_end_at_the_last_try_only()
    {
        var log = new RecordingLog();
        var lease = Lease(3);

        Assert.False(lease.TryFailed("fight-retreat", log)); // tries left: the lease goes on
        Assert.Equal((1, 2, true, true), (lease.FailedTries, lease.TriesLeft, lease.Retrying, lease.Steers));
        Assert.False(lease.TryFailed("death", log));
        Assert.Equal((2, 1, " (try 2 of 3)"), (lease.FailedTries, lease.TriesLeft, lease.TriesNote));
        Assert.True(lease.TryFailed("lost-race", log)); // the third is the last
        Assert.Equal((3, 0, false), (lease.FailedTries, lease.TriesLeft, lease.Retrying));

        Assert.Equal(
            ["autopilot order: o1 hunt tusker-armory: try 1 of 3 failed (fight-retreat)", "autopilot order: o1 hunt tusker-armory: try 2 of 3 failed (death)", "autopilot order: o1 hunt tusker-armory: try 3 of 3 failed (lost-race)"],
            log.Lines);

        Assert.True(lease.TryFailed("fight-retreat", log)); // a failure past the last is no new try, and is not counted or logged
        Assert.Equal((3, 3), (lease.FailedTries, log.Lines.Count));
    }

    [Fact]
    public void An_order_with_one_try_is_ended_by_its_first_failure_and_names_no_tries()
    {
        var log = new RecordingLog();
        var lease = Lease(1);

        Assert.True(lease.TryFailed("walk-gave-up", log));
        Assert.Equal((1, 0, false, string.Empty, "kills 200"), (lease.FailedTries, lease.TriesLeft, lease.Retrying, lease.TriesNote, lease.Words));
        Assert.Equal(["autopilot order: o1 hunt tusker-armory: try 1 of 1 failed (walk-gave-up)"], log.Lines);
        Assert.Equal(1, lease.Progress.TriesFailed);
    }

    [Fact]
    public void A_lease_that_ended_or_has_an_end_asked_counts_nothing_more()
    {
        var log = new RecordingLog();
        var asked = Lease(5);
        asked.AskEnd("cancelled:at-lull", "a person's cancel");

        Assert.True(asked.TryFailed("fight-retreat", log)); // its end is on its way: no new try
        Assert.Equal(0, asked.FailedTries);

        var ended = Lease(5);
        ended.End("done:hunt:tusker-armory:kills", "kills 200 of 200", log);
        log.Lines.Clear();

        Assert.True(ended.TryFailed("fight-retreat", log));
        Assert.Equal((0, 0), (ended.FailedTries, log.Lines.Count));
    }

    [Fact]
    public void The_failed_tries_are_the_leases_own_progress_and_a_restart_keeps_them()
    {
        var first = Lease(3);
        first.TryFailed("fight-retreat", NullLogSink.Instance);
        first.TryFailed("death", NullLogSink.Instance);
        var saved = first.Progress;
        Assert.Equal(2, saved.TriesFailed);
        Assert.Null(Lease(3).Progress.TriesFailed); // none failed: nothing saved

        var back = Lease(3, saved); // the order's line says the tries again; the book says how many were lost
        Assert.Equal((2, 1, true), (back.FailedTries, back.TriesLeft, back.Retrying));
        Assert.True(back.TryFailed("lost-race", NullLogSink.Instance)); // the third failure after the restart is the last

        Assert.Equal((0, 0), (Lease(2, new LeaseProgress(0, 0, null, At, null, null, -4)).FailedTries, Lease(2, new LeaseProgress(0, 0, null, At, null)).FailedTries)); // a count under 0 reads as none
        Assert.Throws<ArgumentOutOfRangeException>(() => Lease(0));
    }

    [Fact]
    public void The_sentences_the_hud_says_for_a_try_lost_and_for_the_last_one_read_plain()
    {
        var retry = AutopilotPlain.OrderTryFailed("the hunt at Tusker Armory", 1, 3);
        var used = AutopilotPlain.OrderTriesUsed("the hunt at Tusker Armory", 3, 45);
        var way = AutopilotPlain.OrderTryFailed("the way to Tusker Armory", 2, 3);

        Assert.Equal("Could not finish the hunt at Tusker Armory. You asked for 3 tries, so she goes back to it (1 of 3 used).", retry);
        Assert.Equal("Could not finish the hunt at Tusker Armory in the 3 tries you asked for. She hunts elsewhere and weighs it again in 45 minutes.", used);
        Assert.StartsWith("Could not finish the way to Tusker Armory. ", way, StringComparison.Ordinal);
        Assert.EndsWith("1 minute.", AutopilotPlain.OrderTriesUsed("the hunt at Tusker Armory", 2, 1), StringComparison.Ordinal);
        foreach (var text in new[] { retry, used, way, AutopilotPlain.OrderTriesUsed("the hunt at Tusker Armory", 2, 1) })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon in: {text}");
        }
    }

    /// <summary>A log that keeps each line's message.</summary>
    private sealed class RecordingLog : ILogSink
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => Lines.Add(message);
    }
}
