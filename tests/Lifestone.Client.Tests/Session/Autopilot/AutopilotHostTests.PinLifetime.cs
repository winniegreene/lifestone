using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Pin lifetimes at the runner (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): a pin stored until a level or for hours, its claim saved in the book with its lifetime (hours become a time when stored); a new
/// claimant joining with its own; each bad lifetime refused <c>bad-until</c> with nothing stored; the chat line's words; an equip line's pin claimed with its lifetime at the ask; and the book saved once the run ends a claim.
/// Every guid, level and hour here is a test argument.
/// </summary>
public sealed partial class AutopilotHostTests
{
    [Fact]
    public void A_pin_is_stored_until_a_level_or_for_hours_and_a_new_claimant_joins_with_its_own_lifetime()
    {
        var (dial, runner, store, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", true);
        dial.Level = 30;
        var policy = dial.Policy!;

        var pin = runner.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false, new PinAsk(31, null));
        Assert.Equal(("stored", "pin 0x80000101 'Test Ring': pinned until level 31 (worn); in force at her next safe point"), (pin.Name, pin.Detail));
        var joined = runner.Policy("pin", "0x80000101", 1, "o2", person: false, dryRun: false, new PinAsk(null, 1.5));
        Assert.Equal("already", joined.Name);
        Assert.EndsWith($"o2 joins its claimants until {dial.Utc.AddHours(1.5).UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}, so it stands until an unpin or until none of them claims it", joined.Detail, StringComparison.Ordinal);

        var saved = Assert.Single(Stored(store).Policy!.Pins);
        Assert.Equal([new PinClaimant("o1", PinUntil.AtLevel(31)), new PinClaimant("o2", PinUntil.At(dial.Utc.AddHours(1.5)))], saved.Claims); // the hours became a time when stored
        Assert.Equal(((int?)31, (DateTimeOffset?)dial.Utc.AddHours(1.5)), policy.Pins[0].Lifetime());
    }

    [Theory]
    [InlineData("pin", 30, null, "bad-until", "until_level 30 is not above her level now (30)")]
    [InlineData("pin", 12, null, "bad-until", "until_level 12 is not above her level now (30)")]
    [InlineData("pin", 0, null, "bad-until", "until_level must be a whole number from 1 (0)")]
    [InlineData("pin", null, 0.0, "bad-until", "until_hours must be a number above 0")]
    [InlineData("pin", null, -2.0, "bad-until", "until_hours must be a number above 0")]
    [InlineData("pin", null, 100000.0, "bad-until", "until_hours must be a number above 0 and at most 87600")]
    [InlineData("pin", 40, 2.0, "bad-until", "name until_level or until_hours, not both")]
    [InlineData("keep", 40, null, "bad-args", "a lifetime (until level 40) is a pin's alone")]
    [InlineData("unpin", null, 2.0, "bad-args", "a lifetime (for 2 h) is a pin's alone")]
    public void A_bad_pin_lifetime_is_refused_by_name_and_nothing_is_stored(string set, int? level, double? hours, string name, string detail)
    {
        var (dial, runner, store, log) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", true);
        dial.Level = 30;
        var (revision, writes) = (dial.Policy!.Revision, store.Writes);

        var answer = runner.Policy(set, set == "keep" ? "2434" : "0x80000101", 1, "o1", person: false, dryRun: false, new PinAsk(level, hours));

        Assert.Equal((false, name), (answer.Stored, answer.Name));
        Assert.StartsWith(detail, answer.Detail, StringComparison.Ordinal);
        Assert.EndsWith("nothing was stored", answer.Detail, StringComparison.Ordinal);
        Assert.Equal((revision, writes), (dial.Policy.Revision, store.Writes));
        Assert.Contains(log.Entries, e => e.Severity == LogSeverity.Warning && e.Message.Contains($"refused {name}: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pin_until_a_level_is_refused_while_her_level_is_not_read()
    {
        var (dial, runner, _, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", true);
        dial.Level = 0;
        var answer = runner.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false, new PinAsk(40, null));
        Assert.Equal(("bad-until", "her level is not read yet, and until_level is read against it; nothing was stored"), (answer.Name, answer.Detail));
        Assert.Equal("stored", runner.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false, new PinAsk(null, 2)).Name); // hours need no level
    }

    [Theory]
    [InlineData("pin 0x80000101 until level 40", "stored", "until level 40")]
    [InlineData("pin 0x80000101 for 2 h", "stored", "for 2 h")]
    [InlineData("pin 0x80000101 for 1.5h", "stored", "for 1.5 h")]
    [InlineData("pin 0x80000101 for 3 hours", "stored", "for 3 h")]
    [InlineData("pin 0x80000101 until level forty", "bad-until", "until level takes a whole number; 'forty' is not one")]
    [InlineData("pin 0x80000101 for 0 h", "bad-until", "until_hours must be a number above 0")]
    [InlineData("pin 0x80000101 soon", "bad-until", "a pin's lifetime is 'until level N' or 'for N h'; 'soon' is neither")]
    [InlineData("pin 0x80000101 until level 30", "bad-until", "until_level 30 is not above her level now (30)")]
    public void The_pin_chat_line_takes_a_lifetime_and_the_list_names_each_pins(string line, string name, string words)
    {
        var (dial, runner, _, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        dial.Level = 30;
        var entry = runner.Submit(line, "chat", person: true);
        Assert.Equal(name, entry.Name);
        if (name != "stored")
        {
            Assert.Equal(CommandEntryState.Refused, entry.State);
            Assert.StartsWith(words, entry.Detail, StringComparison.Ordinal);
            Assert.Empty(dial.Policy!.Pins);
            return;
        }

        var ask = PinAsk.Read([.. line.Split(' ').Skip(2)]).Ask;
        Assert.Equal(words, ask.Words);
        var stored = Assert.Single(dial.Policy!.Pins);
        var expected = ask.At(30, dial.Utc).Until;
        Assert.Equal(new PinClaimant(entry.Id, expected), Assert.Single(stored.Claims));
        var listed = runner.Submit("pin", "chat", person: true).Lines.Single();
        Assert.Equal($"Lifestone: pins (1): 'Test Ring' 0x80000101 not worn, {CommandRunner.LifetimeWords(stored, 30, dial.Utc)} (by {entry.Id} ({expected.Words})).", listed);
        Assert.Contains(expected.Kind == PinUntilKind.Level ? "(10 levels to go)" : " h left)", listed, StringComparison.Ordinal);
    }

    [Fact]
    public void An_equip_lines_pin_is_claimed_with_its_lifetime_at_the_ask()
    {
        Assert.Equal([new PolicyClaim(true, PinnedRing, 1, new PinAsk(40, null))], CommandRunner.ClaimsOf("equip", ["0x80000101", "pin", "until", "level", "40"]));
        Assert.Equal([new PolicyClaim(true, PinnedRing, 1, new PinAsk(null, 6))], CommandRunner.ClaimsOf("equip", ["0x80000101", "pin", "for", "6", "h"]));
        Assert.Equal([new PolicyClaim(true, PinnedRing, 1)], CommandRunner.ClaimsOf("equip", ["0x80000101", "pin"])); // forever
        Assert.Empty(CommandRunner.ClaimsOf("equip", ["0x80000101", "pin", "for", "0", "h"])); // a bad lifetime pins nothing: the line's check refuses it bad-until
    }

    [Fact]
    public void The_runner_saves_the_book_once_the_run_ends_a_pins_claims_at_her_safe_point()
    {
        var w = new AutopilotRig.ApWorld(AutopilotRig.Den, output);
        var options = new AutopilotOptions();
        var dial = new LeaseDial(w.Autopilot(options), options.Leases) { Policy = options.Policy }; // the run and the runner share the process's policy
        var store = new MemoryCheckpointStore();
        var runner = LeaseRunner(dial, NullLogSink.Instance, store);
        runner.Tick(); // the book binds
        var policy = options.Policy;
        w.Level(30);
        Assert.Equal(PolicyChange.Stored, policy.Pin(PinnedRing, "o1", dial.Utc, PinUntil.AtLevel(30)));
        runner.SaveNow();
        Assert.Single(Stored(store).Policy!.Pins);
        policy.Bind(w.Trip.Vendor.State.Self.Guid); // the run reads the policy only as hers: the world's guid

        dial.Scenario!.ReadPolicy(w.Trip.View, "known state");
        var writes = store.Writes;
        runner.Tick();

        Assert.Empty(policy.Pins);
        Assert.Equal(writes + 1, store.Writes); // saved at once
        Assert.Null(Stored(store).Policy); // a restart never brings the ended pin back
        runner.Tick();
        Assert.Equal(writes + 1, store.Writes); // once
    }
}
