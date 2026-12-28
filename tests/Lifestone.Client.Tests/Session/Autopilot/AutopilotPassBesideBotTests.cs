using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The owner's ruling that she casts her own buffs while the bot casts (docs/autopilot-rules.md): the autopilot is the owner of her pass the bot's stop asks (<see cref="IPassBesideBot"/>). On the level up job it is set on the
/// journey's facts; it reads what is due outside the round, makes her home pass with the round's lines left to it, and records the pass only when the pass and the round both ended well.
/// </summary>
public sealed class AutopilotPassBesideBotTests(ITestOutputHelper output)
{
    private static AutopilotOptions LevelUp => new() { Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false };

    private (ApWorld World, AutopilotScenario Autopilot, JourneyContext Context) AtHome(AutopilotOptions options)
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: true);
        w.Level(10);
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
    public void The_rounds_lines_are_taken_out_of_what_her_pass_would_cast_and_the_rest_are_hers()
    {
        // Sprint 15's pass after the round cast her banes and auras, none of them a line of 'all' (12:09:58 to 12:10:57); a line of the round never counts as hers.
        var all = BuffBotWire.Default;
        List<string> casts = ["Impenetrability", "Focus Self", "Acid Bane", "Armor Self", "Aura of Mystic's Blessing"];
        Assert.Equal(3, AutopilotScenario.LeaveRound(casts, all));
        Assert.Equal(["Impenetrability", "Acid Bane", "Aura of Mystic's Blessing"], casts);

        // A profile of fewer lines leaves more to her: Blade Protection Self is a line of 'all' and not of the tuskers' profile.
        Assert.Contains(all.Lines, l => l.Line == "Blade Protection Self");
        Assert.DoesNotContain(BuffBotWire.Tusker.Lines, l => l.Line == "Blade Protection Self");
        List<string> more = ["Blade Protection Self", "Focus Self"];
        Assert.Equal(1, AutopilotScenario.LeaveRound(more, BuffBotWire.Tusker));
        Assert.Equal(["Blade Protection Self"], more);
        Assert.Equal(0, AutopilotScenario.LeaveRound(["Blade Protection Self"], all));
    }

    [Fact]
    public void The_level_up_job_owns_her_pass_beside_the_bot_and_the_dens_job_leaves_the_stop_as_before()
    {
        var (_, _, climb) = AtHome(LevelUp);
        var owner = Assert.IsAssignableFrom<IPassBesideBot>(climb.Facts.PassBesideBot);
        Assert.Equal(AutopilotScenario.BuffSpec.ExpectedSeconds, owner.LimitSeconds); // the buff station's own limit (AutopilotWatchdogs: "the station's limit is 200")

        var (_, _, den) = AtHome(new AutopilotOptions { Job = AutopilotJob.Den, Minutes = 30 });
        Assert.Null(den.Facts.PassBesideBot);
    }

    [Fact]
    public void Begin_makes_her_home_pass_with_the_rounds_lines_left_to_it_and_Ended_records_it_only_when_both_ended_well()
    {
        var (w, _, context) = AtHome(LevelUp);
        var owner = context.Facts.PassBesideBot!;
        var profile = BuffBotWire.Default;
        var made = w.Factory.Made.Count;
        var run = owner.Begin(w.Trip.View, profile);

        Assert.NotNull(run);
        var spec = Assert.Single(w.Factory.Made.Skip(made));
        Assert.Equal((StationKinds.Buff, profile.Key), (spec.Kind, spec.BesideBot));
        Assert.Equal("yes", spec.Arguments[JourneyStations.StartPassArgument]); // her home pass, with its start margin
        // This world's armour memory is not seeded (only a pass seeds it): the count is in doubt, so the pass runs and reads its own lines.
        Assert.Single(w.Lines, l => l.StartsWith("pass beside the bot: check before (m6-pass-beside-bot): the lines a pass begun now would cast cannot be read (a school's skill unread, or the armour memory not seeded): the pass reads them itself; the round casts the " + profile.Lines.Count.ToString(CultureInfo.InvariantCulture) + " lines of 'all'; mana ", StringComparison.Ordinal));

        // Seeded, the count is read: this world's character has no line her pass would cast, so no pass, by name.
        ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded();
        Assert.Null(owner.Begin(w.Trip.View, profile));
        Assert.Contains("a pass begun now would cast 0 line(s) outside the round; ", w.Lines.Last(l => l.StartsWith("pass beside the bot: check before (m6-pass-beside-bot): ", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Single(w.Lines, l => l == "pass beside the bot: act: none: nothing of hers outside the round is due, so she waits for the round");

        // The station the catalog makes from that spec leaves the round's lines to it.
        var options = JourneyStations.BesideBotOptions(spec, new BuffOptions());
        Assert.Equal(profile.Lines.Select(l => l.Line).ToHashSet(StringComparer.Ordinal), options.LeftToBot);
        Assert.Contains("Fealty Self", JourneyStations.BesideBotOptions(spec, new BuffOptions(), "Qwinnie").LeftToBot!);
        Assert.Null(JourneyStations.BesideBotOptions(AutopilotScenario.BuffSpec, new BuffOptions()).LeftToBot);
        Assert.Throws<ArgumentException>(() => JourneyStations.BesideBotOptions(spec with { BesideBot = "nonsense" }, new BuffOptions()));

        // The check after: a round that did not land is not the trip's whole pass; both well is.
        owner.Ended(w.Trip.View, passOk: true, roundLanded: false, "rebuffed=yes");
        Assert.Single(w.Lines, l => l.StartsWith("pass beside the bot: check after (m6-pass-beside-bot): the pass ended ok=yes, the round landed=no; ", StringComparison.Ordinal) && l.EndsWith(": not the trip's whole pass; the pass after the stop casts what is due", StringComparison.Ordinal));
        owner.Ended(w.Trip.View, passOk: true, roundLanded: true, "rebuffed=yes");
        Assert.Single(w.Lines, l => l.StartsWith("pass beside the bot: check after (m6-pass-beside-bot): the pass ended ok=yes, the round landed=yes; ", StringComparison.Ordinal) && l.EndsWith("(rebuffed=yes)", StringComparison.Ordinal));
    }
}
