using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The process's pins and keeps (<see cref="OrderPolicy"/>; docs/instructions.md section 4, "Pins and keeps"): a pin and an unpin, a keep and an unkeep, each answering already when nothing moves; the cap on each list; one claimant's
/// withdraw from a keep with two; the revision at every change, a restore, a bind and a clear and at no answer that changed nothing; the restore and the snapshot; the clear; and the read for her guid alone. Every guid, weenie and
/// id here is a test argument.
/// </summary>
public sealed class OrderPolicyTests
{
    private const uint Her = 0x50000001, Other = 0x50000002, Robe = 0x80000101, Ring = 0x80000102, Taper = 2434, Tincture = 27329;
    private static readonly DateTimeOffset T0 = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = T0.AddMinutes(5);

    /// <summary>The pins as rows to compare: a pin's claimants are a list, compared by its items.</summary>
    private static List<string> Rows(IEnumerable<PolicyPin> pins) => [.. pins.Select(p => $"{p.Guid:X8} by {string.Join(",", p.By)} at {p.Utc:O}")];

    [Fact]
    public void A_pin_is_stored_once_and_its_unpin_ends_it()
    {
        var policy = new OrderPolicy();
        var before = policy.Revision;

        Assert.Equal(PolicyChange.Stored, policy.Pin(Robe, "a1", T0));
        Assert.True(policy.Revision > before);
        Assert.Equal(Rows([new PolicyPin(Robe, ["a1"], T0)]), Rows(policy.Pins));

        var stored = policy.Revision;
        Assert.Equal(PolicyChange.Already, policy.Pin(Robe, "a1", T1)); // its own claimant again: nothing moves
        Assert.Equal(stored, policy.Revision);
        Assert.Equal(Rows([new PolicyPin(Robe, ["a1"], T0)]), Rows(policy.Pins));

        Assert.Equal(PolicyChange.Stored, policy.Unpin(Robe));
        Assert.Empty(policy.Pins);
        Assert.True(policy.Revision > stored);

        var ended = policy.Revision;
        Assert.Equal(PolicyChange.Already, policy.Unpin(Robe)); // nothing stands to end
        Assert.Equal(ended, policy.Revision);
    }

    [Fact]
    public void A_pin_gathers_its_claimants_ends_at_the_withdraw_of_its_last_and_its_unpin_ends_it_whatever_its_claimants()
    {
        var policy = new OrderPolicy();
        Assert.Equal(PolicyChange.Stored, policy.Pin(Robe, "o1", T0)); // an order's claim at its ask
        var stored = policy.Revision;
        Assert.Equal(PolicyChange.Joined, policy.Pin(Robe, "chat-2", T1)); // a person's pin of the same piece joins it
        Assert.True(policy.Revision > stored, "a new claimant of a standing pin did not change the policy (the book would not save it)");
        Assert.Equal(Rows([new PolicyPin(Robe, ["o1", "chat-2"], T0)]), Rows(policy.Pins)); // the first claim's time
        var joined = policy.Revision;
        Assert.Equal(PolicyChange.Already, policy.Pin(Robe, "chat-2", T1)); // the same claimant again: nothing moves
        Assert.Equal(joined, policy.Revision);

        Assert.Equal(1, policy.Withdraw("o1")); // the order's claim goes; the person's pin stands
        Assert.Equal([Robe], policy.Pins.Select(p => p.Guid));
        Assert.Equal(1, policy.Withdraw("chat-2"));
        Assert.Empty(policy.Pins);

        policy.Pin(Ring, "o1", T0);
        policy.Pin(Ring, "chat-2", T1);
        Assert.Equal(PolicyChange.Stored, policy.Unpin(Ring)); // an unpin ends it whatever its claimants
        Assert.Empty(policy.Pins);
    }

    [Fact]
    public void A_keep_gathers_its_claimants_and_the_largest_count_and_its_unkeep_ends_it_whole()
    {
        var policy = new OrderPolicy();
        Assert.Equal(PolicyChange.Stored, policy.Keep(Taper, 2, "i1", T0));
        var first = policy.Revision;

        Assert.Equal(PolicyChange.Already, policy.Keep(Taper, 2, "i1", T1)); // the same claimant, no larger count
        Assert.Equal(PolicyChange.Already, policy.Keep(Taper, 1, "i1", T1));
        Assert.Equal(first, policy.Revision);

        Assert.Equal(PolicyChange.Stored, policy.Keep(Taper, 5, "i2", T1)); // a new claimant with a larger count
        Assert.Equal(PolicyChange.Stored, policy.Keep(Taper, 3, "i3", T1)); // a new claimant with a smaller one: the count stays the largest
        Assert.Equal(PolicyChange.Stored, policy.Keep(Taper, 7, "i1", T1)); // a claimant already in raises the count
        var keep = Assert.Single(policy.Keeps);
        Assert.Equal((Taper, 7, T0), (keep.Wcid, keep.Have, keep.Utc)); // the first claim's time
        Assert.Equal(["i1", "i2", "i3"], keep.By);

        Assert.Equal(PolicyChange.Stored, policy.Unkeep(Taper)); // every claimant at once
        Assert.Empty(policy.Keeps);
        var ended = policy.Revision;
        Assert.Equal(PolicyChange.Already, policy.Unkeep(Taper));
        Assert.Equal(ended, policy.Revision);
    }

    [Fact]
    public void Each_list_stops_at_the_cap_and_a_new_claimant_of_a_kept_weenie_still_joins()
    {
        var policy = new OrderPolicy();
        for (var i = 0; i < InstructionLimits.PolicyCap; i++)
        {
            Assert.Equal(PolicyChange.Stored, policy.Pin(0x80001000 + (uint)i, "p", T0));
            Assert.Equal(PolicyChange.Stored, policy.Keep(1000 + (uint)i, 1, "k", T0));
        }

        var full = policy.Revision;
        Assert.Equal(PolicyChange.Full, policy.Pin(Robe, "p", T0));
        Assert.Equal(PolicyChange.Full, policy.Keep(Taper, 1, "k", T0));
        Assert.Equal(full, policy.Revision);
        Assert.Equal((InstructionLimits.PolicyCap, InstructionLimits.PolicyCap), (policy.Pins.Count, policy.Keeps.Count));

        Assert.Equal(PolicyChange.Already, policy.Pin(0x80001000, "p", T0)); // a standing pin is already, not full
        Assert.Equal(PolicyChange.Joined, policy.Pin(0x80001000, "q", T0)); // a claimant of a pinned piece adds no pin
        Assert.Equal(PolicyChange.Stored, policy.Keep(1000, 1, "other", T0)); // a claimant of a kept weenie adds no keep
        Assert.Equal(InstructionLimits.PolicyCap, policy.Keeps.Count);
    }

    [Fact]
    public void A_withdraw_takes_one_claimants_claims_and_a_keep_ends_with_its_last_claimant()
    {
        var policy = new OrderPolicy();
        policy.Pin(Robe, "a", T0);
        policy.Pin(Ring, "b", T0);
        policy.Keep(Taper, 2, "a", T0);
        policy.Keep(Taper, 4, "b", T0);
        policy.Keep(Tincture, 1, "a", T0);
        var before = policy.Revision;

        Assert.Equal(3, policy.Withdraw("a")); // its pin, its claim on the taper and its whole tincture keep
        Assert.True(policy.Revision > before);
        Assert.Equal(Rows([new PolicyPin(Ring, ["b"], T0)]), Rows(policy.Pins));
        var keep = Assert.Single(policy.Keeps);
        Assert.Equal((Taper, 4), (keep.Wcid, keep.Have));
        Assert.Equal(["b"], keep.By);

        var after = policy.Revision;
        Assert.Equal(0, policy.Withdraw("nobody"));
        Assert.Equal(after, policy.Revision);

        Assert.Equal(2, policy.Withdraw("b"));
        Assert.Empty(policy.Pins);
        Assert.Empty(policy.Keeps);
    }

    [Fact]
    public void The_revision_rises_at_a_bind_a_restore_and_a_clear()
    {
        var policy = new OrderPolicy();
        Assert.Equal((0L, 0u), (policy.Revision, policy.CharacterGuid));

        policy.Bind(Her);
        var bound = policy.Revision;
        Assert.Equal(Her, policy.CharacterGuid);
        Assert.True(bound > 0);

        policy.Restore(new OrderPolicyData([new PolicyPin(Robe, ["a"], T0)], []), Her);
        var restored = policy.Revision;
        Assert.True(restored > bound);

        policy.Clear();
        Assert.True(policy.Revision > restored);
    }

    [Fact]
    public void A_restore_replaces_the_lists_and_the_snapshot_reads_them_back_or_null_when_empty()
    {
        var policy = new OrderPolicy();
        Assert.Null(policy.Snapshot());

        policy.Pin(Ring, "old", T0); // what stood before the restore goes
        var data = new OrderPolicyData([new PolicyPin(Robe, ["a1", "a2"], T0)], [new PolicyKeep(Taper, 3, ["i1", "i2"], T1)]);
        policy.Restore(data, Her);

        Assert.Equal(Her, policy.CharacterGuid);
        Assert.Equal(Rows(data.Pins), Rows(policy.Pins));
        var snapshot = policy.Snapshot()!;
        Assert.Equal(Rows(data.Pins), Rows(snapshot.Pins));
        var keep = Assert.Single(snapshot.Keeps);
        Assert.Equal((Taper, 3, T1), (keep.Wcid, keep.Have, keep.Utc));
        Assert.Equal(["i1", "i2"], keep.By);

        policy.Restore(null, Her);
        Assert.Empty(policy.Pins);
        Assert.Empty(policy.Keeps);
        Assert.Null(policy.Snapshot());
        Assert.Equal(Her, policy.CharacterGuid);
    }

    [Fact]
    public void A_clear_ends_every_pin_and_keep_and_unbinds_the_guid()
    {
        var policy = new OrderPolicy();
        policy.Restore(new OrderPolicyData([new PolicyPin(Robe, ["a"], T0)], [new PolicyKeep(Taper, 1, ["a"], T0)]), Her);

        policy.Clear();

        Assert.Empty(policy.Pins);
        Assert.Empty(policy.Keeps);
        Assert.Equal(0u, policy.CharacterGuid);
        Assert.Null(policy.For(Her));
        Assert.Null(policy.Snapshot());
    }

    [Fact]
    public void The_read_is_hers_alone_and_none_before_a_book_names_her()
    {
        var policy = new OrderPolicy();
        policy.Pin(Robe, "a", T0); // stored before any book is bound
        Assert.Null(policy.For(Her));
        Assert.Null(policy.For(0));

        policy.Bind(Her);
        var hers = policy.For(Her)!;
        Assert.Equal(Rows([new PolicyPin(Robe, ["a"], T0)]), Rows(hers.Pins));
        Assert.Empty(hers.Keeps);
        Assert.Null(policy.For(Other)); // another character in the world reads none
        Assert.Null(policy.For(0));

        policy.Keep(Taper, 2, "b", T1);
        Assert.Empty(hers.Keeps); // a read is a copy: a later change is the next read's
        Assert.Single(policy.For(Her)!.Keeps);
    }

    // ------------------------------------------------------------------------------------------------ pin lifetimes (docs/instructions.md section 16, "2026-11-26, pin lifetimes")

    /// <summary>Each lifetime stands or ends by her level and the clock: forever always stands; a level claim stands below its level (and while her level is not read, 0); a time claim stands before its time.</summary>
    [Theory]
    [InlineData("forever", 0, 60, 0.0, true)]
    [InlineData("forever", 0, 126, 1e6, true)]
    [InlineData("level", 60, 0, 0.0, true)] // her level not read yet: it stands
    [InlineData("level", 60, 59, 0.0, true)]
    [InlineData("level", 60, 60, 0.0, false)] // reaching the level ends it
    [InlineData("level", 60, 61, 0.0, false)]
    [InlineData("utc", 0, 60, -1.0, true)] // a second before its time
    [InlineData("utc", 0, 60, 0.0, false)] // at its time
    [InlineData("utc", 0, 60, 3600.0, false)]
    public void A_pin_lifetime_stands_or_ends_by_her_level_and_the_clock(string kind, int until, int level, double secondsAfterEnd, bool stands)
    {
        var end = T1.AddHours(6);
        var lifetime = kind switch { "level" => PinUntil.AtLevel(until), "utc" => PinUntil.At(end), _ => PinUntil.Forever };
        Assert.Equal(stands, lifetime.Stands(level, end.AddSeconds(secondsAfterEnd)));

        var policy = new OrderPolicy();
        policy.Pin(Robe, "a1", T0, lifetime);
        var before = policy.Revision;
        var (ended, changed) = policy.Expire(level, end.AddSeconds(secondsAfterEnd));
        Assert.Equal(!stands, changed);
        Assert.Equal(stands ? 0 : 1, ended.Count);
        Assert.Equal(stands ? [Robe] : [], policy.Pins.Select(p => p.Guid));
        Assert.Equal(stands ? before : before + 1, policy.Revision);
    }

    /// <summary>A pin ends only once none of its claims stands: an ended claim leaves a pin another claim holds (a change the book saves), and the pin's lifetime is its claims' latest.</summary>
    [Fact]
    public void A_pin_ends_once_no_claim_stands_and_its_lifetime_is_its_claims_latest()
    {
        var policy = new OrderPolicy();
        var end = T0.AddHours(2);
        Assert.Equal(PolicyChange.Stored, policy.Pin(Robe, "o1", T0, PinUntil.AtLevel(40)));
        Assert.Equal(PolicyChange.Joined, policy.Pin(Robe, "chat-2", T0, PinUntil.At(end))); // a new claimant joins with its own lifetime
        Assert.Equal(PolicyChange.Stored, policy.Pin(Ring, "o3", T0, PinUntil.AtLevel(45)));
        Assert.Equal(PolicyChange.Joined, policy.Pin(Ring, "o4", T0)); // forever
        Assert.Equal(((int?)40, (DateTimeOffset?)end), policy.Pins[0].Lifetime()); // both: it ends once both have passed
        Assert.Equal(((int?)null, (DateTimeOffset?)null), policy.Pins[1].Lifetime()); // a forever claim: forever

        var (ended, changed) = policy.Expire(46, T0.AddHours(1)); // the level claims end; the robe's time claim and the ring's forever claim stand
        Assert.True(changed);
        Assert.Empty(ended);
        Assert.Equal(["chat-2 (until " + end.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture) + ")", "o4 (forever)"], policy.Pins.Select(p => p.ClaimsWords));

        Assert.Equal((0, false), (policy.Expire(46, T0.AddHours(1)).Ended.Count, policy.Expire(46, T0.AddHours(1)).Changed)); // nothing more to end: no change

        var revision = policy.Revision;
        (ended, changed) = policy.Expire(46, end);
        Assert.True(changed);
        var robe = Assert.Single(ended);
        Assert.Equal(Robe, robe.Pin.Guid);
        Assert.Equal(PinUntilKind.Utc, robe.Last.Kind);
        Assert.StartsWith("chat-2: its time ran out at ", robe.Reason, StringComparison.Ordinal);
        Assert.Equal([Ring], policy.Pins.Select(p => p.Guid));
        Assert.Equal(revision + 1, policy.Revision);
    }
}
