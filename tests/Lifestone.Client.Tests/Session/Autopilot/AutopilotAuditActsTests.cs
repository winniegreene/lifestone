using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 6 MF, "the audit acts" (check, act, check, M5 D141) over the scripted ACE of <see cref="AutopilotRig"/>: the caster in the hands before the bind's Lifestone Tie (<c>m6-climber-start-weapon</c>); the settle's bound cancels the queued
/// automation actions and reports only the in-flight ones (<c>m6-chat-controls-robust</c>, the audit's half); the no-caster stop judged after the trip's sale (2-R12); the kit's caster and robe lines routed through the gear floor
/// (<c>m5-audit-kit-restock</c>); the kit's one re-ask before it is named unread (<c>m5-audit-kit-unread</c>).
/// </summary>
public sealed class AutopilotAuditActsTests(ITestOutputHelper output)
{
    private const uint CasterType = 0x8000;
    private const uint Held = 0x01000000;
    private const uint MeleeSlot = 0x00100000;
    private const uint Wand = 31336;
    private const uint GemType = 0x800;

    private static void Proven(JourneyContext c, string key)
    {
        c.Facts.LifestoneTied = true;
        c.Facts.SetPortalTie(key, PortalTie.Tied);
    }

    /// <summary>A den world at <paramref name="level"/> with <paramref name="coins"/> pyreals and, unless <paramref name="notes"/>, no trade notes (as <c>AutopilotDressLineTests</c>).</summary>
    private ApWorld World(int level, int coins = 300_000, bool atHome = true, bool notes = true)
    {
        var w = new ApWorld(Den, output, atHome: atHome) { Prime = c => Proven(c, Den) };
        w.Trip.Vendor.Coins(coins);
        w.Trip.Vendor.R.Tick();
        if (!notes)
        {
            var state = w.Trip.Vendor.State;
            foreach (var entry in state.Self.Inventory.Pack.ToList())
            {
                if (state.Objects.TryGet(entry.Guid, out var o) && (o.ItemType & 0x40000) != 0)
                {
                    w.Trip.Vendor.Remove(entry.Guid);
                }
            }

            w.Trip.Vendor.R.Tick();
        }

        w.Level(level);
        return w;
    }

    private static int IndexOf(ApWorld w, string prefix) => w.Lines.ToList().FindIndex(l => l.StartsWith(prefix, StringComparison.Ordinal));

    // ------------------------------------------------------------------------------------------------ m6-climber-start-weapon

    [Fact]
    public void With_a_weapon_wielded_and_the_bind_unproven_the_caster_is_wielded_first_and_checked_held_before_the_bind_station_casts_its_tie()
    {
        // item 2's live window: the level up job began with a weapon wielded, and the bind's Lifestone Tie (a cast) was refused once before the NoCasterHeld recovery wielded the Training Wand
        var w = new ApWorld(Den, output);
        var sword = w.Trip.Own("Training Sword", 90_100, 0x1, 50);
        w.Trip.Vendor.R.Server((p, s) => AceM3Writers.WieldObject(p, s, sword, (int)MeleeSlot));
        w.Trip.Vendor.R.Tick();
        var wand = w.Trip.Own("Training Wand", Wand, CasterType, 100); // in the pack
        Assert.Null(CombatModeGuard.Read(w.Trip.View.State).Caster);
        var autopilot = w.Autopilot(new AutopilotOptions());
        bool? casterAtBind = null;

        w.Run(autopilot, a => w.Factory.Made.Count > 0 && casterAtBind is not null, perFrame: _ =>
        {
            AnswerWieldsAndModes(w);
            if (casterAtBind is null && w.Factory.Made.Count > 0)
            {
                casterAtBind = CombatModeGuard.Read(w.Trip.View.State).Caster?.Guid == wand;
            }
        });

        Assert.Equal("bind", Kinds(w)[0]);
        Assert.True(casterAtBind, "the bind station began without the caster in the hands");
        Assert.Equal(wand, (uint)Assert.Single(w.Trip.Vendor.H.Net.Of(FakeSendKind.GetAndWieldItem)).Guid);
        var caster = IndexOf(w, "autopilot audit caster: the hands held no caster; fix=wield-caster: ");
        var bind = IndexOf(w, "autopilot audit bind: not proven this session");
        Assert.True(caster >= 0 && bind > caster, $"the caster line ({caster}) must come before the bind line ({bind})");
        Assert.True(IndexOf(w, "autopilot audit place: ") < caster);
    }

    // ------------------------------------------------------------------------------------------------ m6-chat-controls-robust: the audit's settle

    [Fact]
    public void At_the_settles_bound_the_queued_automation_actions_are_cancelled_and_checked_and_only_the_in_flight_one_is_reported()
    {
        var w = new ApWorld(Den, output, atHome: false) { Prime = c => Proven(c, Den) };
        var gems = Enumerable.Range(0, 12).Select(i => w.Trip.Own("Gem " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 90_200 + (uint)i, GemType, 10)).ToList();
        foreach (var gem in gems)
        {
            _ = w.Trip.View.Actions.Wield(gem, EquipMask.Held, ActionSource.Automation); // a stopped run's: the scripted ACE answers none, each waits out its time in the serialised lane
        }

        var api = (Lifestone.Client.Session.Actions.ActionApi)w.Trip.View.Actions;
        Assert.True(api.PendingOf(ActionSource.Automation).Queued > 6);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => w.Lines.Any(l => l.StartsWith("autopilot audit actions: ", StringComparison.Ordinal)));

        var line = Assert.Single(w.Lines, l => l.StartsWith("autopilot audit actions: ", StringComparison.Ordinal));
        Assert.Matches(@"^autopilot audit actions: [1-9]\d* queued and 1 in flight after 30 s; fix=cancelled [1-9]\d* queued \(the stand-down\); after: 0 queued, 1 in flight: sent to the server, they end by its answer or their own timeout", line);
        Assert.DoesNotContain("TODO(", line, StringComparison.Ordinal);
        Assert.Equal(0, api.PendingOf(ActionSource.Automation).Queued); // the check after, read again here
    }

    // ------------------------------------------------------------------------------------------------ 2-R12: the no-caster stop after the sale

    [Fact]
    public void M6_16_E5c2_a_purse_short_floor_does_not_wait_for_a_sale_that_would_sell_nothing()
    {
        // The pack holds only what the sale keeps: a quest file's item, a drink she uses and a Bread ACE refuses. Before this slice the gate's own list offered the first two (items with a Value that are no stock or
        // kit line), so the purse-short stop was put off past a trip whose sale could not change the purse; it left the Bread out, as now.
        var w = World(5, coins: 100, notes: false);
        w.Trip.Own("Wand", Wand, CasterType, 100);
        w.Trip.Own("Quest Thing", Lifestone.Client.Session.Scenarios.Journey.ResupplyRun.QuestItemWcids.First(), GemType, 2_000);
        w.Trip.Own("Health Tincture", Lifestone.Client.Session.Vitals.HealthDrinks.TinctureWcid, GemType, 500);
        w.Trip.Own("Bread", Lifestone.Client.Session.Contracts.VendorStock.BreadWcid, GemType, 5);
        var state = w.Trip.View.State;

        Assert.Empty(StartupAudit.SaleOffers(state, w.Ground));
        var floor = StartupAudit.ReadFloor(state, w.Ground, saleMade: false);
        Assert.Null(floor.Short);
        Assert.StartsWith("no-caster: ", floor.Stop, StringComparison.Ordinal);
    }

    [Fact]
    public void A_purse_short_floor_with_something_to_sell_waits_for_the_trips_sale_and_with_nothing_to_sell_or_after_the_sale_stops()
    {
        var w = World(5, coins: 100, notes: false);
        w.Trip.Own("Wand", Wand, CasterType, 100); // one caster: the purse cannot pay the second
        var state = w.Trip.View.State;
        Assert.Empty(StartupAudit.SaleOffers(state, w.Ground));
        Assert.StartsWith("no-caster: ", StartupAudit.ReadFloor(state, w.Ground, saleMade: false).Stop, StringComparison.Ordinal); // nothing to sell: the sale cannot change the purse

        w.Trip.Own("Gold Ring", 90_300, GemType, 2_000); // loot the sale may offer
        Assert.Equal(["Gold Ring"], StartupAudit.SaleOffers(state, w.Ground));
        var before = StartupAudit.ReadFloor(state, w.Ground, saleMade: false);
        Assert.Null(before.Stop);
        Assert.Contains("the trip's sale comes first: the pack holds 1 item(s) it may offer (Gold Ring)", before.Short, StringComparison.Ordinal);
        Assert.EndsWith("the stop is judged after the sale (2-R12)", before.Short, StringComparison.Ordinal);
        Assert.True(StartupAudit.ReadKit(state, w.Ground, new LogisticsCounters(w.Ground, []), saleMade: false).TripDue);

        Assert.StartsWith("no-caster: ", StartupAudit.ReadFloor(state, w.Ground, saleMade: true).Stop, StringComparison.Ordinal); // after the sale: the stop
        Assert.StartsWith("no-caster: ", StartupAudit.ReadFloor(state, w.Ground, lootOn: false, saleMade: false).Stop, StringComparison.Ordinal); // loot off: the trip buys no floor
    }

    [Fact]
    public void The_audit_makes_the_trip_first_and_names_no_caster_only_after_its_sale_left_the_purse_short_and_goes_on()
    {
        // docs/autopilot-rules.md, "A missing supply never stops the climb": the floor's second caster the purse cannot pay is named supply-short, and she goes on with the one she holds.
        var w = World(5, coins: 100, atHome: false, notes: false);
        w.Trip.Own("Wand", Wand, CasterType, 100);
        w.Trip.Own("Gold Ring", 90_300, GemType, 2_000);
        var autopilot = w.Autopilot(new AutopilotOptions());

        var status = w.Run(autopilot, a => a.State == AutopilotState.Fight, perFrame: _ => AnswerWieldsAndModes(w));

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        Assert.Single(w.Factory.Made, s => s.Kind == StationKinds.Logistics); // the trip (its sale) first
        var named = Assert.Single(w.Lines, l => l.StartsWith("autopilot audit caster: 1 caster(s) held, 2 wanted: no-caster: ", StringComparison.Ordinal));
        Assert.Contains("(judged after the audit's trip and its sale, 2-R12); fix=none: supply-short (no-caster): no stop, she goes on with 1 caster(s)", named, StringComparison.Ordinal);
        Assert.True(IndexOf(w, "autopilot audit floor: gear floor: 1 caster(s) held, 2 wanted: no-caster: ") < w.Lines.ToList().IndexOf(named));
    }

    // ------------------------------------------------------------------------------------------------ m5-audit-kit-restock: the kit's caster and robe through the gear floor

    [Fact]
    public void The_kits_wand_and_robe_go_through_the_gear_floor_and_the_gloves_packs_and_foci_stay_named()
    {
        var w = World(5);
        var counters = new LogisticsCounters(w.Ground, []);
        var kit = StartupAudit.ReadKit(w.Trip.View.State, w.Ground, counters);

        Assert.Contains(kit.FloorRouted, l => l.StartsWith("Wand 0/1: the gear floor buys 2 x Wand at Archmage Cindrue for 270 on a loot trip", StringComparison.Ordinal));
        Assert.Contains(kit.FloorRouted, l => l.StartsWith("Faran Robe with Hood 0/1: the gear floor buys 1 x ", StringComparison.Ordinal) && l.EndsWith(" on a loot trip", StringComparison.Ordinal));
        Assert.Contains("Leather Gauntlets 0/1", kit.KitRest);
        Assert.Contains("Pack 0/2", kit.KitRest);
        Assert.Contains(kit.KitRest, l => l.StartsWith("focus ", StringComparison.Ordinal));
        Assert.DoesNotContain(kit.KitRest, l => l.StartsWith("Wand", StringComparison.Ordinal) || l.StartsWith("Faran", StringComparison.Ordinal));
        Assert.Contains("Wand 0/1", kit.Missing); // still missing: the floor buys it on the next loot trip

        w.Trip.Own("Fire Sceptre", 90_400, CasterType, 100);
        w.Trip.Own("Spare Sceptre", 90_401, CasterType, 100); // two casters: the floor covers the kit's wand
        kit = StartupAudit.ReadKit(w.Trip.View.State, w.Ground, counters, lootOn: false);
        Assert.Contains("Wand 0/1: covered by the gear floor's casters (2 held, 2 wanted)", kit.FloorRouted);
        Assert.DoesNotContain("Wand 0/1", kit.Missing);
        Assert.Contains(kit.FloorRouted, l => l.StartsWith("Faran Robe with Hood 0/1: ", StringComparison.Ordinal) && l.EndsWith("only on a loot trip, and loot is off (TODO(m6-floor-needs-loot))", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ m5-audit-kit-unread: one re-ask, then named

    [Fact]
    public void A_pack_that_does_not_read_is_re_asked_once_then_named_unread_and_one_that_reads_in_the_re_ask_is_judged()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        w.OwnKit();
        w.Trip.Vendor.State.Self.Inventory.ListsComplete = false; // the description's lists could not be decoded: the counters say unread
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.Audits >= 1);

        Assert.Single(w.Lines, l => l.StartsWith("autopilot audit waits: kit: ", StringComparison.Ordinal));
        Assert.Contains("re-asked once", Assert.Single(w.Lines, l => l.StartsWith("autopilot audit waits: kit-reask: the pack did not read within 15 s", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("nor in the re-ask's 15 s more", Assert.Single(w.Lines, l => l.StartsWith("autopilot audit kit: ", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains(" kit=unread ", autopilot.LastAudit, StringComparison.Ordinal);

        // the pack reads in the re-ask's window: the kit is judged on it
        var r = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        r.OwnKit();
        r.Trip.Vendor.State.Self.Inventory.ListsComplete = false;
        var reread = r.Autopilot(new AutopilotOptions());
        r.Run(reread, a => a.Audits >= 1, perFrame: _ =>
        {
            if (r.Lines.Any(l => l.StartsWith("autopilot audit waits: kit-reask: ", StringComparison.Ordinal)))
            {
                r.Trip.Vendor.State.Self.Inventory.ListsComplete = true;
            }
        });

        Assert.Contains(r.Lines, l => l.StartsWith("autopilot audit kit: the pack read in the re-ask's window", StringComparison.Ordinal));
        Assert.Contains(" kit=ok ", reread.LastAudit, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ the starter foci

    /// <summary>
    /// docs/autopilot-rules.md, "A lost focus is replaced": the climber's audit that finds a starter focus missing goes home first on a trip that buys it back; the trip's end checks the pack. Replaced, she casts on the foci formula
    /// again; not replaced, the replacement is set aside for one buff cycle and the run goes on, on the account's full formula. With both held no trip is made for them.
    /// </summary>
    [Theory]
    [InlineData(true, true, false, null)]
    [InlineData(false, true, true, "replaced")]
    [InlineData(false, true, false, "set-aside")]
    [InlineData(false, false, false, "set-aside")]
    public void A_starter_focus_missing_from_the_climbers_pack_sends_her_home_to_replace_it_and_a_failed_replacement_is_set_aside(bool strife, bool verdancy, bool tripBuys, string? outcome)
    {
        const string Outskirts = "holtburg-outskirts";
        var w = new ApWorld(Outskirts, output, atHome: false) { Prime = c => Proven(c, Outskirts) };
        Assert.Empty(w.Ground.Supplies.Kit); // the climber's ground: no worn kit, so the starter foci are audited
        w.Trip.Vendor.State.Self.Name = MageTemplate.ClimberName;
        w.Trip.Vendor.State.Policy = Policies.Climber();
        if (strife)
        {
            w.Trip.Own("Foci of Strife", 15271, 0x80, 500);
        }

        if (verdancy)
        {
            w.Trip.Own("Foci of Verdancy", 15270, 0x80, 500);
        }

        var trips = 0;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics
            ? new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    trips++;
                    if (tripBuys)
                    {
                        w.Trip.Own("Foci of Strife", 15271, 0x80, 500); // the trip's foci step bought it
                    }
                }

                return step >= 4 ? ScenarioStatus.Succeeded : null;
            }, () => "sold=0 bought=" + (tripBuys ? "1" : "0"))
            : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        var story = new List<string>();
        autopilot.Story.Changed += () => story.Add(autopilot.Story.Back(0).Text);

        var status = w.Run(autopilot, a => a.Audits >= 1 && a.State == AutopilotState.Fight, perFrame: _ => AnswerWieldsAndModes(w));

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        var entries = w.Trip.Vendor.H.Log.Entries;
        if (outcome is null)
        {
            Assert.DoesNotContain(entries, e => e.Message.Contains("starter foci not in the pack", StringComparison.Ordinal) || e.Message.StartsWith("autopilot foci: ", StringComparison.Ordinal));
            return;
        }

        var lost = !verdancy ? "Foci of Verdancy (Life Magic), Foci of Strife (War Magic)" : "Foci of Strife (War Magic)";
        var found = entries.First(e => e.Message.StartsWith("autopilot audit kit: starter foci not in the pack: ", StringComparison.Ordinal));
        Assert.Equal(Lifestone.Client.Diagnostics.LogSeverity.Warning, found.Severity);
        Assert.Contains("fix=a trip to Holtburg first to replace it", found.Message, StringComparison.Ordinal);
        Assert.Contains(entries, e => e.Severity == Lifestone.Client.Diagnostics.LogSeverity.Warning && e.Message.StartsWith("autopilot foci: audit: not in the pack: " + lost + ": ", StringComparison.Ordinal));
        Assert.True(trips >= 1);
        var replanned = Assert.Single(entries, e => e.Message.StartsWith("components: the pack's foci changed (lost ", StringComparison.Ordinal)).Message; // the floors are planned on the account formula of the school she lost
        Assert.Contains("the Foci of Strife (War Magic)", replanned, StringComparison.Ordinal);
        Assert.Contains("): the floor-only lines are planned on the formula ACE now casts with: ", replanned, StringComparison.Ordinal);
        Assert.Contains(entries, e => e.Message.StartsWith("autopilot state known-state -> trip (cycle 1): audit: a starter focus is lost (" + lost + ")", StringComparison.Ordinal)); // the first trip is the replacement's
        var going = !verdancy ? "Lost her Foci of Verdancy and Foci of Strife: going home to replace them." : "Lost her Foci of Strife: going home to replace it.";
        Assert.Contains(going, story);
        if (outcome == "replaced")
        {
            Assert.Contains(entries, e => e.Message.StartsWith("autopilot foci: the trip ended: check after: every starter focus is in the pack", StringComparison.Ordinal));
            Assert.DoesNotContain(story, s => s.StartsWith("Could not finish", StringComparison.Ordinal));
            return;
        }

        var aside = Assert.Single(entries, e => e.Message.StartsWith("autopilot foci: the trip ended: check after: still not in the pack: " + lost + " (", StringComparison.Ordinal));
        Assert.Equal(Lifestone.Client.Diagnostics.LogSeverity.Warning, aside.Severity);
        Assert.Contains("the replacement is set aside for one buff cycle", aside.Message, StringComparison.Ordinal);
        Assert.Contains("no stop: she plays on the account's full formula", aside.Message, StringComparison.Ordinal);
        Assert.Contains(story, s => s.StartsWith("Could not finish the replacement of her lost focus. Trying again in ", StringComparison.Ordinal));
        var said = !verdancy
            ? "Her Foci of Verdancy and Foci of Strife are not in her pack: she casts Life Magic and War Magic with the full set of components until she buys them back."
            : "Her Foci of Strife is not in her pack: she casts War Magic with the full set of components until she buys it back.";
        Assert.Contains(said, story);
        foreach (var line in story.Where(l => l.Contains("Foci", StringComparison.Ordinal) || l.Contains("lost focus", StringComparison.Ordinal)))
        {
            Assert.Null(AutopilotPlain.Jargon(line));
        }
    }

    [Fact]
    public void A_starter_focus_lost_in_the_fight_stops_the_fight_for_the_trip_home_to_replace_it()
    {
        const string Outskirts = "holtburg-outskirts";
        var w = new ApWorld(Outskirts, output, atHome: false) { Prime = c => Proven(c, Outskirts) };
        w.Trip.Vendor.State.Self.Name = MageTemplate.ClimberName;
        w.Trip.Vendor.State.Policy = Policies.Climber();
        var strife = w.Trip.Own("Foci of Strife", 15271, 0x80, 500);
        w.Trip.Own("Foci of Verdancy", 15270, 0x80, 500);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? new ScriptedRun(spec.Name, step => step >= 4 ? ScenarioStatus.Succeeded : null, () => "sold=0 bought=0") : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.Audits >= 1 && a.State == AutopilotState.Fight, perFrame: _ => AnswerWieldsAndModes(w));
        var before = w.Factory.Made.Count(m => m.Kind == StationKinds.Logistics);
        Assert.DoesNotContain(w.Trip.Vendor.H.Log.Entries, e => e.Message.StartsWith("autopilot foci: ", StringComparison.Ordinal));

        w.Trip.Vendor.Remove(strife); // a death's drop or a sale: it leaves the pack in the field
        w.Trip.Vendor.R.Tick();
        var status = w.Run(autopilot, a => w.Factory.Made.Count(m => m.Kind == StationKinds.Logistics) > before && a.State != AutopilotState.Trip, perFrame: _ => AnswerWieldsAndModes(w));

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        var entries = w.Trip.Vendor.H.Log.Entries;
        var called = Assert.Single(entries, e => e.Message.StartsWith("autopilot foci: the fight: not in the pack: Foci of Strife (War Magic): ", StringComparison.Ordinal));
        Assert.Equal(Lifestone.Client.Diagnostics.LogSeverity.Warning, called.Severity);
        Assert.Contains(entries, e => e.Message.StartsWith("autopilot fight: stop asked (logistics-trip)", StringComparison.Ordinal));
        Assert.Contains(entries, e => e.Message.StartsWith("autopilot foci: the trip ended: check after: still not in the pack: Foci of Strife (War Magic) (", StringComparison.Ordinal)); // the scripted trip bought nothing: set aside
        Assert.True(autopilot.QuestSetAside(AutopilotScenario.FocusReplaceKey));
    }
}
