using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The run's read of the process's pins and keeps (<see cref="AutopilotScenario.ReadPolicy"/>, docs/instructions.md section 4, "Pins and keeps") over the scripted world: at the head of the known state, before the start audit, so
/// the audit's trip after a restart is judged with the restored policy; at the fight's lull; never inside a station, which keeps the set it started with; and none of another character's. Every guid, weenie and count is a test argument.
/// </summary>
public sealed class PolicyReadTests(ITestOutputHelper output)
{
    private const uint KeptWcid = 2394; // a Black Garnet: trade goods the table sells
    private const uint PinnedGuid = 0x80000F01;

    private static void Proven(JourneyContext c, string key)
    {
        c.Facts.LifestoneTied = true;
        c.Facts.SetPortalTie(key, PortalTie.Tied);
    }

    /// <summary>A policy as a book restores it: one pin and one keep with two claimants, for <paramref name="guid"/>.</summary>
    private static OrderPolicy Restored(uint guid)
    {
        var policy = new OrderPolicy();
        policy.Restore(new OrderPolicyData([new PolicyPin(PinnedGuid, ["o1"], DateTimeOffset.UnixEpoch)], [new PolicyKeep(KeptWcid, 3, ["o1", "chat-2"], DateTimeOffset.UnixEpoch)]), guid);
        return policy;
    }

    private static string[] PolicyLines(ApWorld w) => [.. w.Lines.Where(l => l.StartsWith("autopilot policy: ", StringComparison.Ordinal))];

    [Fact]
    public void Her_policy_is_read_at_the_first_known_state_and_stated_to_the_wardrobe_and_the_keeps()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        var policy = Restored(state.Self.Guid);
        var autopilot = w.Autopilot(new AutopilotOptions { Policy = policy });

        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Equal(policy.Revision, autopilot.PolicyRead);
        Assert.Equal([PinnedGuid], Wardrobe.For(state).Pins);
        Assert.Equal(policy.Revision, Wardrobe.For(state).PinsRevision);
        Assert.Equal($"keep {KeptWcid} (3) by o1, chat-2", OrderKeeps.For(state).ReasonOf(KeptWcid));
        Assert.Equal(policy.Revision, OrderKeeps.For(state).Revision);
        Assert.Equal([$"autopilot policy: read at the known state: 1 pin(s), 1 keep(s), revision {policy.Revision}: pins 0x{PinnedGuid:X8}; keeps keep {KeptWcid} (3) by o1, chat-2"], PolicyLines(w)); // once: the revision and her guid stand after
    }

    /// <summary>The discard list (section 4, "The discard list") is stated with the pins and keeps: the town trip's drop reads it from the session's <see cref="OrderKeeps"/>.</summary>
    [Fact]
    public void Her_discard_list_is_stated_to_the_keeps_with_its_reasons_for_the_town_trips_drop()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        var policy = new OrderPolicy();
        policy.Restore(new OrderPolicyData([], []) { Discards = [new PolicyDiscard(0x80003001, "Rusted Sword", ["o5.1"], DateTimeOffset.UnixEpoch)] }, state.Self.Guid);
        var autopilot = w.Autopilot(new AutopilotOptions { Policy = policy });

        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Equal(new Dictionary<uint, string> { [0x80003001] = "discard 0x80003001 'Rusted Sword' by o5.1" }, OrderKeeps.For(state).Discards);
        Assert.Equal([$"autopilot policy: read at the known state: 0 pin(s), 0 keep(s), revision {policy.Revision}: pins none; keeps none; discards discard 0x80003001 'Rusted Sword' by o5.1"], PolicyLines(w));
    }

    /// <summary>
    /// Pin lifetimes (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): at her safe point a pin whose claims have all ended by her live level or the session's clock ends, named in the log and on the HUD in a
    /// player's words, and is not stated; a pin whose claim stands is; the runner is told to save the book once.
    /// </summary>
    [Fact]
    public void A_pin_whose_lifetime_is_over_ends_at_her_safe_point_by_name_and_one_that_stands_is_stated()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        w.Level(30);
        var worn = state.Self.Inventory.Pack.First(e => state.Objects.TryGet(e.Guid, out var o) && !string.IsNullOrEmpty(o.Name)).Guid; // a piece in her pack
        Assert.True(state.Objects.TryGet(worn, out var piece));
        var now = w.Trip.View.Clock.Time.GetUtcNow();
        const uint Timed = 0x80000F02, Standing = 0x80000F03;
        var policy = new OrderPolicy();
        policy.Restore(
            new OrderPolicyData(
                [
                    new PolicyPin(worn, [new PinClaimant("o1", PinUntil.AtLevel(30))], now.AddHours(-2)), // she is level 30: over
                    new PolicyPin(Timed, [new PinClaimant("chat-2", PinUntil.At(now.AddSeconds(-1)))], now.AddHours(-6)), // its time ran out a second ago
                    new PolicyPin(Standing, [new PinClaimant("o3", PinUntil.AtLevel(31)), new PinClaimant("o4", PinUntil.At(now.AddSeconds(-1)))], now.AddHours(-1)), // one claim over, one standing
                ],
                []),
            state.Self.Guid);
        var autopilot = w.Autopilot(new AutopilotOptions { Policy = policy });

        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Equal([Standing], policy.Pins.Select(p => p.Guid));
        Assert.Equal("o3 (until level 31)", policy.Pins[0].ClaimsWords); // the ended claim left the pin that stands
        Assert.Equal([Standing], Wardrobe.For(state).Pins);
        Assert.Equal(policy.Revision, autopilot.PolicyRead);
        Assert.True(autopilot.TakePinsExpired()); // the runner saves the book
        Assert.False(autopilot.TakePinsExpired()); // once
        Assert.Contains($"pin-ended 0x{worn:X8} '{piece.Name}': o1: she reached level 30 (30 now); revision {policy.Revision}", w.Lines);
        Assert.Contains(w.Lines, l => l.StartsWith($"pin-ended 0x{Timed:X8} '?': chat-2: its time ran out at ", StringComparison.Ordinal));
        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        var said = $"Stopped holding on to {piece.Name}: she reached level 30.";
        Assert.Contains(said, story);
        Assert.Contains("Stopped holding on to a piece she no longer carries: the time you set is up.", story);
        Assert.All(story.Where(t => t.StartsWith("Stopped ", StringComparison.Ordinal)), t => Assert.Null(AutopilotPlain.Jargon(t)));
        foreach (var words in new[] { AutopilotPlain.PinEnded("Amuli Robe", worn: true, PinUntil.AtLevel(60)), AutopilotPlain.PinEnded("Amuli Robe", worn: true, PinUntil.At(now)) })
        {
            Assert.Null(AutopilotPlain.Jargon(words));
        }

        Assert.Equal("Stopped keeping Amuli Robe on: she reached level 60.", AutopilotPlain.PinEnded("Amuli Robe", worn: true, PinUntil.AtLevel(60))); // a worn piece
    }

    [Fact]
    public void With_no_pin_and_no_keep_nothing_is_stated_and_no_line_is_written()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Equal(0, autopilot.PolicyRead);
        Assert.Empty(Wardrobe.For(w.Trip.Vendor.State).Pins);
        Assert.Empty(PolicyLines(w)); // an empty policy is today's run, line for line
    }

    [Fact]
    public void A_new_run_over_the_same_session_clears_the_pins_and_keeps_a_person_took_away_between_runs()
    {
        // A hand-back or a move-on builds a new scenario over the same read model, where the old run's pins and keeps still stand.
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        var policy = Restored(state.Self.Guid);
        var first = w.Autopilot(new AutopilotOptions { Policy = policy });
        w.Run(first, a => a.State == AutopilotState.Fight);
        Assert.True(Wardrobe.For(state).IsPinned(PinnedGuid));
        Assert.NotNull(OrderKeeps.For(state).ReasonOf(KeptWcid));
        first.RequestStop("test");
        w.Run(first);

        Assert.Equal(PolicyChange.Stored, policy.Unpin(PinnedGuid)); // the person, while the run is stopped
        Assert.Equal(PolicyChange.Stored, policy.Unkeep(KeptWcid));
        var second = w.Autopilot(new AutopilotOptions { Policy = policy });
        w.Run(second, a => a.State == AutopilotState.Fight);

        Assert.Equal(policy.Revision, second.PolicyRead);
        Assert.False(Wardrobe.For(state).IsPinned(PinnedGuid));
        Assert.Null(OrderKeeps.For(state).ReasonOf(KeptWcid));
        Assert.Equal(policy.Revision, Wardrobe.For(state).PinsRevision);
        Assert.Equal(policy.Revision, OrderKeeps.For(state).Revision);
        Assert.Contains($"autopilot policy: read at the known state: 0 pin(s), 0 keep(s), revision {policy.Revision}", PolicyLines(w));
        second.RequestStop("test");
        w.Run(second);
    }

    [Fact]
    public void Another_characters_policy_reads_none_and_says_so()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        var other = state.Self.Guid + 1; // a re-created character's old guid
        var policy = Restored(other);
        var autopilot = w.Autopilot(new AutopilotOptions { Policy = policy });

        w.Run(autopilot, a => a.State == AutopilotState.Fight);

        Assert.Equal(policy.Revision, autopilot.PolicyRead);
        Assert.Empty(Wardrobe.For(state).Pins);
        Assert.Null(OrderKeeps.For(state).ReasonOf(KeptWcid));
        Assert.Equal([$"autopilot policy: read at the known state: none in force: the policy is 0x{other:X8}'s, not hers (0x{state.Self.Guid:X8}); revision {policy.Revision}"], PolicyLines(w));
    }

    [Fact]
    public void The_start_audits_trip_after_a_restart_is_judged_with_the_restored_pins_and_keeps()
    {
        // Short of tapers at the start, the audit makes a trip first (AutopilotAuditTests); the policy a book restored is read before it.
        var w = new ApWorld(Den, output, held: l => l.Name == "Prismatic Taper" ? l.TripUnder / 2 : l.Keep) { Prime = c => Proven(c, Den) };
        w.OwnKit();
        var kept = w.Trip.Own("Black Garnet", KeptWcid, 0x800, 373);
        var loot = w.Trip.Own("Black Garnet", KeptWcid + 1, 0x800, 373); // another weenie of the same kind: no keep names it
        var state = w.Trip.Vendor.State;
        var policy = Restored(state.Self.Guid);
        (bool Pinned, string? Kept, string KeptRule, string LootRule)? atTrip = null;
        w.Factory.Script = spec =>
        {
            if (spec.Kind == StationKinds.Logistics && atTrip is null)
            {
                // the sale's verdict as the trip asks it (the rig's trip has its loot off, so no sale walks)
                var book = SaleContext.For(state, w.Ground, null, new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>());
                string Rule(uint guid) => state.Objects.TryGet(guid, out var o) ? SaleVerdict.Of(guid, o, false, book).Rule : "not held";
                atTrip = (Wardrobe.For(state).IsPinned(PinnedGuid), OrderKeeps.For(state).ReasonOf(KeptWcid), Rule(kept), Rule(loot));
            }

            return null; // the real trip
        };
        var autopilot = w.Autopilot(new AutopilotOptions { Policy = policy });

        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        autopilot.RequestStop("test");
        w.Run(autopilot);

        Assert.Equal("logistics", Kinds(w)[0]); // the audit's trip, first
        Assert.Equal((true, $"keep {KeptWcid} (3) by o1, chat-2", "order-protected", "trade-goods"), atTrip); // the same verdict sells what no keep names
        var lines = w.Lines.ToList();
        var read = lines.FindIndex(l => l.StartsWith("autopilot policy: read at the known state: 1 pin(s), 1 keep(s)", StringComparison.Ordinal));
        var audit = lines.FindIndex(l => l.StartsWith("autopilot audit kit: short: Prismatic Taper ", StringComparison.Ordinal));
        Assert.True(read >= 0 && read < audit, "the read before the audit's finding");
    }

    [Fact]
    public void A_change_made_during_a_trip_is_read_at_the_next_known_state_not_inside_the_trip()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        var policy = new OrderPolicy();
        policy.Bind(state.Self.Guid);
        string? inside = "unread";
        var trips = 0;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics && ++trips == 1
            ? new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    Assert.Equal(PolicyChange.Stored, policy.Keep(KeptWcid, 1, "o9", DateTimeOffset.UnixEpoch)); // stored while the trip runs
                }

                if (step == 3)
                {
                    inside = OrderKeeps.For(state).ReasonOf(KeptWcid);
                    return ScenarioStatus.Succeeded;
                }

                return null;
            }, () => "sold=0 bought=0")
            : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 1, Policy = policy });

        w.Run(autopilot, a => trips >= 1 && inside != "unread" && a.PolicyRead == policy.Revision);

        Assert.Null(inside); // the station kept the set it started with
        Assert.Equal($"keep {KeptWcid} (1) by o9", OrderKeeps.For(state).ReasonOf(KeptWcid));
        Assert.Contains(PolicyLines(w), l => l.StartsWith($"autopilot policy: read at the known state: 0 pin(s), 1 keep(s), revision {policy.Revision}", StringComparison.Ordinal));
        autopilot.RequestStop("test");
        w.Run(autopilot);
    }

    [Fact]
    public void A_change_made_during_a_fight_is_read_at_its_lull()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        var state = w.Trip.Vendor.State;
        var policy = new OrderPolicy();
        policy.Bind(state.Self.Guid);
        var autopilot = w.Autopilot(new AutopilotOptions { Policy = policy });
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight);
        var fight = autopilot.CurrentRun;

        Assert.Equal(PolicyChange.Stored, policy.Pin(PinnedGuid, "o3", DateTimeOffset.UnixEpoch));
        w.Run(autopilot, a => a.PolicyRead == policy.Revision, frames: 4000);

        Assert.Equal(policy.Revision, autopilot.PolicyRead);
        Assert.Same(fight, autopilot.CurrentRun); // the read stopped no fight
        Assert.True(Wardrobe.For(state).IsPinned(PinnedGuid));
        Assert.Contains(PolicyLines(w), l => l.StartsWith($"autopilot policy: read at the lull: 1 pin(s), 0 keep(s), revision {policy.Revision}", StringComparison.Ordinal));
        autopilot.RequestStop("test");
        w.Run(autopilot);
    }
}
