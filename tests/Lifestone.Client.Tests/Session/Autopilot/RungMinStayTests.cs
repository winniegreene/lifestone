using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A rung's minimum stay (<see cref="LadderRung.MinMinutes"/>, <see cref="RungOwner.MinStay"/>) and the hand profile's two option refusals (<see cref="GroundSwitches.Refusal"/>). The stay is proved on the war mage's ladder with
/// one rung given a stay in memory, since no committed rung has one: a run on that rung's ground is held there until its minutes are served, and a rung with none, a stay served and a clock unread change nothing.
/// </summary>
public sealed class RungMinStayTests
{
    private const string Armory = "tusker-armory";

    /// <summary>The ladder with the armory rung given a 60-minute stay (the minimum stay's own value is the rung's, never the owner's code).</summary>
    private static Ladder WithStay()
    {
        var l = LadderLoader.WarMage;
        return l.WithRungs([.. l.Rungs.Select(r => r.GroundKey == Armory ? r with { MinMinutes = 60 } : r)]);
    }

    private static RungAsk Ask(int level, double? minutes, string ground = Armory) =>
        new(level, null, new PlayerQualities { IsKnown = true }, static (_, _) => true, null) { RunGround = ground, MinutesOnGround = minutes };

    /// <summary>The ladder's own choice for a run on <paramref name="ground"/> at <paramref name="level"/>: the band's rung, here a move off the ground.</summary>
    private static RungChoice Own(Ladder ladder, int level, string ground)
    {
        var decision = AutopilotScenario.DecideRung(ladder, level, ground, static _ => null);
        return new RungChoice(decision, null, level, "band", decision.Why, []);
    }

    [Fact]
    public void A_run_on_a_stay_rung_s_ground_is_held_there_until_its_minutes_are_served()
    {
        var ladder = WithStay();
        var own = Own(ladder, 45, Armory); // level 45 is the Barracks' band: the ladder's own choice moves her off the Armory
        Assert.Equal((LadderStepKind.Moved, "barracks"), (own.Decision.Kind, own.Decision.Rung?.Key));

        var held = RungOwner.MinStay(ladder, Ask(45, 30), own);
        Assert.Equal((LadderStepKind.Hunt, "armory", "min-stay:armory"), (held.Decision.Kind, held.Decision.Rung?.Key, held.Reason));
        Assert.Contains("30 of its 60 minutes", held.Why, StringComparison.Ordinal);

        Assert.Same(own, RungOwner.MinStay(ladder, Ask(45, 60), own)); // the stay served: the ladder goes on as before
        Assert.Same(own, RungOwner.MinStay(ladder, Ask(45, null), own)); // the clock unread: nothing is held
    }

    [Fact]
    public void A_rung_with_no_minimum_stay_holds_nothing()
    {
        var ladder = LadderLoader.WarMage;
        Assert.All(ladder.Rungs, r => Assert.Null(r.MinMinutes)); // absent on every committed rung
        var own = Own(ladder, 45, Armory);
        Assert.Same(own, RungOwner.MinStay(ladder, Ask(45, 1), own));
    }

    [Fact]
    public void A_quest_rung_with_min_minutes_fails_at_load_by_name()
    {
        var text = LadderLoader.ResourceText(LadderLoader.WarMageKey + ".json")!;
        var bad = text.Replace("\"key\": \"academy-and-chest\",", "\"key\": \"academy-and-chest\",\n      \"min_minutes\": 60,", StringComparison.Ordinal);
        Assert.NotEqual(text, bad);
        var e = Assert.Throws<LadderException>(() => LadderLoader.Parse(LadderLoader.WarMageKey + ".json", bad));
        Assert.Equal("$.rungs[0].min_minutes", e.JsonPath);
    }

    [Fact]
    public void A_profile_left_only_by_recall_or_walking_an_exit_portal_s_cell_is_refused_by_name_without_its_option()
    {
        var plain = GroundCatalog.Get(Armory);
        var none = GroundSwitches.Of(CommandLineArgument.ParseAll([]));
        Assert.Null(none.Refusal(plain));

        var recall = plain with { LeaveByRecallPlates = [0x70146078u] };
        Assert.StartsWith("TODO(auto-ground-leave-by-recall): 'tusker-armory' is left only by Lifestone Recall (the pressure plate(s) 0x70146078", none.Refusal(recall), StringComparison.Ordinal);
        Assert.Null(GroundSwitches.Of(CommandLineArgument.ParseAll(["--leave-by-recall=on"])).Refusal(recall));

        var exits = plain with { ExitPortalCellsClearance = true };
        var recallOn = GroundSwitches.Of(CommandLineArgument.ParseAll(["--leave-by-recall=on"]));
        Assert.StartsWith("exit-portal-cells: 'tusker-armory' walks an exit portal's cell", recallOn.Refusal(exits), StringComparison.Ordinal);
        Assert.Null(GroundSwitches.Of(CommandLineArgument.ParseAll(["--exit-portal-cells=clearance"])).Refusal(exits));
    }
}
