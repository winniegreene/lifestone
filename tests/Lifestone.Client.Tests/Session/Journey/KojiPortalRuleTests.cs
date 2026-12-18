using System.Text.Json.Nodes;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// Koji's portals on her way out (docs/autopilot-rules.md, "Koji's portals"): the option and the setting, the ground's <c>way_in</c> in a hand-written and a generated profile, and the step's pure rules (when she asks, his answer,
/// the wait's bound, the arrival check, what the walk would have been). The step's play over the stand-in ACE is <see cref="RungChangeTests"/>'s.
/// </summary>
public sealed class KojiPortalRuleTests
{
    private static readonly TravelRoutes Routes = TravelRoutes.Default;

    private static HuntingGround Armory => GroundCatalog.Get("tusker-armory");

    private static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));

    [Fact]
    public void The_option_overrides_the_setting_and_both_are_off_by_default()
    {
        Assert.Null(Parse().KojiPortals);
        Assert.True(Parse("--koji-portals=on").KojiPortals);
        Assert.False(Parse("--koji-portals=off").KojiPortals);
        Assert.Equal("--koji-portals: 'maybe' is not on or off", Assert.Single(Parse("--koji-portals=maybe").Errors));
        Assert.Contains(" koji_portals=on", Parse("--koji-portals=on").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("koji_portals", Parse().ToString(), StringComparison.Ordinal); // the logged line of a run that does not name it is unchanged

        Assert.False(new AutopilotSettings().KojiPortals);
        Assert.True(AutopilotSettingsFile.Parse("[Settings]\nkoji_portals = on\n").Settings.KojiPortals);
        Assert.Contains(OptionCatalog.Registry.Groups.SelectMany(g => g.Options), o => o.Name == AutopilotOptions.KojiPortalsOption);

        Assert.False(KojiPortalRule.On(null, null));
        Assert.True(KojiPortalRule.On(null, true));
        Assert.False(KojiPortalRule.On(false, true)); // the option wins for the run
        Assert.True(KojiPortalRule.On(true, false));
    }

    [Fact]
    public void A_profile_names_his_portal_by_way_in_written_by_hand_or_generated_and_any_other_word_fails_the_load()
    {
        const string file = "tusker-armory.json";
        var text = GroundCatalog.ResourceText(file)!;
        Assert.Null(GroundCatalog.Parse(file, text).WayIn); // absent: none
        Assert.All(GroundCatalog.All, g => Assert.Null(g.WayIn)); // no ground names one yet: which portals he holds is still being chosen

        var hand = JsonNode.Parse(text)!.AsObject();
        hand[KojiWayIn.Field] = "koji-left";
        Assert.Equal(BuffBotPortalSide.Left, GroundCatalog.Parse(file, hand.ToJsonString()).WayIn);

        var generated = JsonNode.Parse(text)!.AsObject();
        KojiWayIn.Write(generated, BuffBotPortalSide.Right); // AutoGround.Generate's writer
        Assert.Equal("koji-right", generated[KojiWayIn.Field]!.GetValue<string>());
        Assert.Equal(BuffBotPortalSide.Right, GroundCatalog.Parse(file, generated.ToJsonString()).WayIn);
        var none = JsonNode.Parse(text)!.AsObject();
        KojiWayIn.Write(none, null);
        Assert.False(none.ContainsKey(KojiWayIn.Field));

        hand[KojiWayIn.Field] = "koji-up";
        var bad = Assert.Throws<GroundProfileException>(() => GroundCatalog.Parse(file, hand.ToJsonString()));
        Assert.Equal("$.way_in", bad.JsonPath);
        Assert.Contains("'koji-up' is not koji-left or koji-right", bad.Message, StringComparison.Ordinal);
    }

    public static TheoryData<bool, RungDirection, BuffBotPortalSide?, uint, string?, string> Choices => new()
    {
        { false, RungDirection.Out, BuffBotPortalSide.Left, BuffBotWire.Landblock, null, "off" },
        { true, RungDirection.Home, BuffBotPortalSide.Left, BuffBotWire.Landblock, null, "home" },
        { true, RungDirection.Out, null, BuffBotWire.Landblock, null, "no-way-in" },
        { true, RungDirection.Out, BuffBotPortalSide.Left, BuffBotWire.Landblock, "network", "stop-at" },
        { true, RungDirection.Out, BuffBotPortalSide.Left, 0x0007, null, "not-in-town" },
        { true, RungDirection.Out, BuffBotPortalSide.Right, BuffBotWire.Landblock, null, "asked" },
    };

    [Theory]
    [MemberData(nameof(Choices))]
    public void She_asks_only_when_on_outward_the_whole_way_for_a_ground_that_names_his_portal_and_in_his_landblock(bool on, RungDirection direction, BuffBotPortalSide? side, uint landblock, string? stopAt, string word)
    {
        var ground = Armory with { WayIn = side };
        var plan = RungRoute.Decide(new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", 60, false, false, false, PortalTie.Unknown, false), Routes);
        var choice = KojiPortalRule.Decide(on, ground, direction, landblock, stopAt, plan);
        Assert.Equal(word, choice.Word);
        Assert.Equal(word == "asked" ? side : null, choice.Side);
    }

    [Fact]
    public void A_plan_that_walks_nothing_or_recalls_straight_to_the_ground_asks_for_no_portal()
    {
        var ground = Armory with { WayIn = BuffBotPortalSide.Left };
        var here = RungRoute.Decide(new RungRouteInput(ground, RungDirection.Out, RungWhere.AtGround, "holtburg", 60, false, false, false, PortalTie.Unknown, false), Routes);
        Assert.Equal("no-walk", KojiPortalRule.Decide(true, ground, RungDirection.Out, BuffBotWire.Landblock, null, here).Word);
        var tied = RungRoute.Decide(new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", 60, false, true, true, PortalTie.Tied, false), Routes);
        Assert.Equal(RungLegKind.PortalRecall, tied.Legs[0].Kind);
        Assert.Equal("recall", KojiPortalRule.Decide(true, ground, RungDirection.Out, BuffBotWire.Landblock, null, tied).Word);
    }

    [Fact]
    public void His_answer_is_the_first_gateway_of_her_side_or_refusal_and_busy_or_away_lengthen_the_wait()
    {
        var up = KojiPortalRule.Read([BuffBotWire.Busy, BuffBotPortalWire.Up("the Burrow", BuffBotPortalSide.Right, 60)], BuffBotPortalSide.Right);
        Assert.Equal((KojiAnswerKind.Up, "the Burrow", 60, true), (up.Kind, up.Name, up.Seconds, up.Busy));
        Assert.Equal(KojiAnswerKind.Up, KojiPortalRule.Read([BuffBotPortalWire.Standing("the Burrow", BuffBotPortalSide.Left, 12)], BuffBotPortalSide.Left).Kind);
        Assert.Equal(KojiAnswerKind.None, KojiPortalRule.Read([BuffBotPortalWire.Up("the Burrow", BuffBotPortalSide.Left, 60)], BuffBotPortalSide.Right).Kind); // the other side's is not hers

        Assert.Equal(BuffBotPortalRefusal.NotSet, KojiPortalRule.Read([BuffBotPortalWire.NotSet(BuffBotPortalSide.Left)], BuffBotPortalSide.Left).Refusal);
        Assert.Equal(BuffBotPortalRefusal.NoTie, KojiPortalRule.Read([BuffBotPortalWire.NoTie("the Burrow")], BuffBotPortalSide.Left).Refusal);
        Assert.Equal(BuffBotPortalRefusal.LowMana, KojiPortalRule.Read([BuffBotPortalWire.LowMana("the Burrow", 40, 70)], BuffBotPortalSide.Left).Refusal);
        Assert.Equal(BuffBotPortalRefusal.Failed, KojiPortalRule.Read([BuffBotPortalWire.Failed("the Burrow", "no gateway")], BuffBotPortalSide.Left).Refusal);
        Assert.Equal(["not-set", "no-tie", "low-mana", "failed"], Enum.GetValues<BuffBotPortalRefusal>().Select(KojiPortalRule.RefusalWord));

        // The wait: 30 s for an idle bot; a busy line adds a whole round of 'all' (28 lines at BuffBotStation.CastSeconds and its margin), an away line his time at the shop.
        Assert.Equal(KojiPortalRule.AnswerSeconds, KojiPortalRule.AnswerBound(default));
        var busy = KojiPortalRule.Read([BuffBotWire.Busy], BuffBotPortalSide.Left);
        Assert.Equal(KojiPortalRule.AnswerSeconds + BuffBotRule.AnswerSeconds(BuffBotWire.All), KojiPortalRule.AnswerBound(busy));
        var away = KojiPortalRule.Read([BuffBotWire.AwayTell], BuffBotPortalSide.Left);
        Assert.Equal(KojiPortalRule.AnswerSeconds + BuffBotRule.AwaySeconds, KojiPortalRule.AnswerBound(away));
        Assert.False(KojiPortalRule.Read([BuffBotWire.AwayTell, BuffBotWire.BackAnnouncement], BuffBotPortalSide.Left).Away);
        Assert.True(KojiPortalRule.AnswerBound(busy with { Away = true }) <= KojiPortalRule.MaxAnswerSeconds);
    }

    [Fact]
    public void She_arrived_right_in_the_ground_or_a_place_its_routes_start_from_and_anywhere_else_is_named()
    {
        var ground = Armory;
        Assert.Null(KojiPortalRule.ArrivalRefusal(ground.Landblocks[0], ground, Routes));
        var starts = Routes.RoutesFor(ground.Key).Select(r => r.Start).Distinct().ToList();
        Assert.All(starts, s => Assert.Null(KojiPortalRule.ArrivalRefusal(Routes.PlaceOf(s)!.Landblocks[0], ground, Routes)));
        var refused = KojiPortalRule.ArrivalRefusal(0x1234, ground, Routes);
        Assert.StartsWith("landblock 0x1234 is neither tusker-armory's", refused, StringComparison.Ordinal);
        Assert.True(KojiPortalRule.AskAgain("koji-portal:no-answer"));
        Assert.False(KojiPortalRule.AskAgain(KojiPortalRule.WrongLandblock));
        Assert.False(KojiPortalRule.AskAgain("koji-portal:gate"));
    }

    [Fact]
    public void What_his_portal_saves_is_the_places_the_plan_hops_through_by_name()
    {
        var ground = Armory;
        var plan = RungRoute.Decide(new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", 60, false, false, false, PortalTie.Unknown, false), Routes);
        var expected = plan.Legs.Where(l => l.Kind == RungLegKind.Hop).Select(l => Routes.PlaceOf(RungRoute.Hex(l.Portal!.DestLandblock))?.Name).OfType<string>().Distinct().ToList();
        Assert.NotEmpty(expected);
        Assert.Equal(expected, KojiPortalRule.Through(plan, Routes));
    }
}
