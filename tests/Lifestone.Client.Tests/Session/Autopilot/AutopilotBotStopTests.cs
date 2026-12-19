using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The autopilot's part in the stop at the buff bot (<see cref="IBotStopOwner"/>; docs/session.md sections 69 and 201): on the level up job it is set on the journey's facts; it reads the bot's lines as her own pass knows them
/// (in doubt until the armour memory is seeded, then up, down, known with no level, and not hers), makes her home pass after a failed stop, and makes the stop for the fee's scarabs as the buy-trip's fee mode with the HUD
/// saying so until it ends.
/// </summary>
public sealed class AutopilotBotStopTests(ITestOutputHelper output)
{
    private static AutopilotOptions LevelUp => new() { Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false };

    private (ApWorld World, AutopilotScenario Autopilot, JourneyContext Context) AtHome(AutopilotOptions options)
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: true);
        w.Level(74);
        w.OwnKit();
        var state = w.Trip.Vendor.State;
        state.Self.Spellbook.IsKnown = true;
        foreach (var spell in ScrivenerCatalog.Default.Spells)
        {
            state.Self.Spellbook.Learn(spell.SpellId);
        }

        JourneyContext? context = null;
        w.Prime = c => context = c;
        var autopilot = w.Autopilot(options);
        return (w, autopilot, context!);
    }

    [Fact]
    public void A_trip_updates_coverage_on_failure_and_recovery_before_the_next_ground_is_read()
    {
        var (world, run, context) = AtHome(LevelUp);
        var owner = context.Facts.BotStopOwner!;
        var session = world.Trip.View;
        var cover = BuffBotCover.For(session.State);
        cover.Set(true, "initial plan");
        owner.ReportAttempt(session, landed: false, retrying: true);
        Assert.True(cover.On);
        owner.ReportAttempt(session, landed: false, retrying: false);
        Assert.False(cover.On);
        owner.ReportAttempt(session, landed: true, retrying: false);
        Assert.True(cover.On);
        owner.ReportAttempt(session, landed: false, retrying: false);
        Assert.False(cover.On);
        Assert.Equal((1, 3), (run.BuffBotStops, run.BuffBotFailures));
    }

    [Fact]
    public void A_failed_visit_survives_the_ground_change_until_a_successful_visit()
    {
        var (world, run, context) = AtHome(LevelUp);
        var session = world.Trip.View;
        run.Step(session, world.Now);
        context.Facts.BotStopOwner!.ReportAttempt(session, landed: false, retrying: false);
        var carry = run.HandOver;
        Assert.True(carry.BotUnavailable);

        var next = world.Context();
        var restart = new AutopilotScenario(LevelUp, world.Factory, next, handOver: carry);
        restart.Step(session, world.Now);
        restart.Step(session, world.Now);
        Assert.True(restart.HandOver.BotUnavailable);
        Assert.False(BuffBotCover.For(session.State).On);
        next.Facts.BotStopOwner!.ReportAttempt(session, landed: true, retrying: false);
        Assert.False(restart.HandOver.BotUnavailable);
        Assert.True(BuffBotCover.For(session.State).On);
    }

    [Fact]
    public void The_level_up_job_owns_the_bot_stops_own_pass_and_fee_stop_and_the_dens_job_leaves_none()
    {
        var (_, _, climb) = AtHome(LevelUp);
        var owner = Assert.IsAssignableFrom<IBotStopOwner>(climb.Facts.BotStopOwner);
        Assert.Equal(JourneyScenario.VitalsTimeoutSeconds + AutopilotWatchdogs.ClimberPassSeconds(LadderLoader.WarMage.Vitals), owner.LimitSeconds); // the home arrow's bounds: the keeper's pass, then a climber's pass
        Assert.Equal(420 + 900 + 300, owner.LimitSeconds); // past the buff station's own 200 s

        var (_, _, den) = AtHome(new AutopilotOptions { Job = AutopilotJob.Den, Minutes = 30 });
        Assert.Null(den.Facts.BotStopOwner);
    }

    [Fact]
    public void Her_read_of_the_bots_lines_is_in_doubt_until_the_armour_memory_is_seeded_then_names_each_line()
    {
        var (w, _, context) = AtHome(LevelUp);
        var owner = context.Facts.BotStopOwner!;
        var all = BuffBotWire.Default;

        Assert.True(owner.ReadBotLines(w.Trip.View, all).Unread); // only a pass seeds the armour memory: the pass reads its own lines
        ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded();
        var read = owner.ReadBotLines(w.Trip.View, all);
        output.WriteLine(read.Words());
        Assert.False(read.Unread);
        Assert.Empty(read.Up); // nothing stands on her
        Assert.Equal(all.Lines.Count, read.Hers + read.NoLevel.Count + read.NotHers);
        Assert.All(read.Down.Concat(read.NoLevel), name => Assert.True(BuffBotCover.Covers(all, name), name));

        // Her own first level of one of her lines stood on her: that line reads up.
        var name = read.Down.Concat(read.NoLevel).First();
        var spell = BuffProfiles.Climber.LineNamed(name)!.Spells[0];
        w.Trip.Vendor.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)spell.Id, 1, 0, 0, 300, 0.0, 2700, 0x50000001, 0f, 0f, 0.0, 0x9001, 1, 0f, 0)));
        w.Trip.Vendor.R.Tick();
        var up = owner.ReadBotLines(w.Trip.View, all);
        output.WriteLine(up.Words());
        Assert.Equal([name], up.Up);
        Assert.DoesNotContain(name, up.Down.Concat(up.NoLevel));

        // A line her last pass left at its mana limit is waited for, never down (M6 7 AN): as PassLinesDown counts it.
        var ledger = ArmourBuffLedger.For(w.Trip.Vendor.State);
        var waiting = read.Down.Concat(read.NoLevel).Skip(1).First();
        ledger.PassLeft.Add(waiting);
        ledger.PassLeftUntil = w.Trip.View.Clock.Now + 600;
        var left = owner.ReadBotLines(w.Trip.View, all);
        Assert.Equal([waiting], left.LeftAtLimit!);
        Assert.DoesNotContain(waiting, left.Down.Concat(left.NoLevel));
        Assert.Contains("left at her pass's mana limit, not due until its wait ends: " + waiting, left.Words(), StringComparison.Ordinal);
    }

    [Fact]
    public void Her_own_pass_after_a_failed_stop_is_her_home_pass_from_the_factory()
    {
        var (w, _, context) = AtHome(LevelUp);
        var made = w.Factory.Made.Count;

        Assert.NotNull(context.Facts.BotStopOwner!.OwnPass(w.Trip.View, BuffBotWire.Default));

        var spec = Assert.Single(w.Factory.Made.Skip(made));
        Assert.Equal((StationKinds.Buff, null), (spec.Kind, spec.BesideBot)); // her whole pass: no line is left to the bot
        Assert.Contains(w.Lines, l => l.StartsWith("buff bot: her own pass after the failed stop: act: the keeper's vitals pass, then her home pass, where she stands", StringComparison.Ordinal));
    }

    [Fact]
    public void The_fee_stop_is_the_buy_trips_fee_mode_the_HUD_names_it_and_its_end_gives_the_words_back()
    {
        var (w, autopilot, context) = AtHome(LevelUp);
        w.Factory.Script = spec => spec.Kind == StationKinds.BuyTrip ? new ScriptedRun(spec.Name, _ => Lifestone.Client.Session.Scenarios.ScenarioStatus.Succeeded, () => "bought=100") : null;
        var owner = context.Facts.BotStopOwner!;
        var lines = autopilot.Story.Count;
        var made = w.Factory.Made.Count;

        Assert.NotNull(owner.FeeStop(w.Trip.View, new FeeStopAsk(0, 4, BuffBotWire.FeeName, "Uziz")));

        Assert.Same(AutopilotScenario.FeeTripSpec, Assert.Single(w.Factory.Made.Skip(made)));
        Assert.Equal(("Buying Platinum Scarabs in Uziz.", "The buff bot charges one a visit, and she has 0 left."), (autopilot.Plain.Doing, autopilot.Plain.Why));
        Assert.Equal(lines + 1, autopilot.Story.Count);
        Assert.Equal("Went to Uziz for Platinum Scarabs: 0 left to pay the buff bot.", autopilot.Story.Back(0).Text);
        Assert.Contains(w.Lines, l => l == "buff bot: the stop for the fee's Platinum Scarab: 0 held, the trip line 4: the buy-trip to Uziz (the owner's ruling of 2026-11-23)");

        owner.FeeStopEnded(w.Trip.View, ok: true, "scarab=Platinum_Scarab bought=100 ok=yes");
        Assert.Equal(AutopilotState.KnownState, autopilot.State);
        Assert.Equal("Getting her bearings.", autopilot.Plain.Doing); // the words of where she stands again: here the known state, unstepped
        Assert.Equal(lines + 1, autopilot.Story.Count); // and no line for the story
        Assert.Contains(w.Lines, l => l == "buff bot: the stop for the fee's scarabs ended ok=yes: scarab=Platinum_Scarab bought=100 ok=yes");
    }
}
