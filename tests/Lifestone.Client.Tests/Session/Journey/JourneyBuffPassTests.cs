using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The pass that closes a journey's buff station is the character's (<see cref="JourneyStations"/>, <see cref="BuffEndPass"/>): a mage's is the re-buff driver's own pass, a fighter's the forced pass, and no <c>--buff-auto</c> on the
/// command line changes either. The table is every plan's buff station and the autopilot's own, each built by the real factory and stepped once, with the switch absent, on and off.
/// </summary>
public sealed class JourneyBuffPassTests
{
    private const string Outskirts = "holtburg-outskirts";

    private static readonly string[][] Switches = [[], ["--buff-auto=on"], ["--buff-auto=off"]];

    private static StationSpec BuffOf(JourneyPlan plan) => plan.Stations.Single(s => s.Kind == StationKinds.Buff);

    private static BuffScenario StationsScenario(JourneyPlan plan, StationSpec spec, string[] given, FighterTemplate? fighter)
    {
        var t = new J3bRig(fighter);
        var ground = GroundCatalog.Get(Outskirts); // a bare kit: the station builds without the den's real spell table
        var factory = JourneyStations.Create(plan, [.. given, $"--fight-ground={Outskirts}"], null, "acct", ground);
        var run = factory.Create(spec with { NeedsOverride = new StationNeeds(StationWhere.Here) }).Start(t.Context(dungeon: ground));
        run.Step(t.View, t.Now); // the scenario is made on the first step
        return Assert.IsType<BuffScenario>((run as IStationInner)?.Scenario);
    }

    [Fact]
    public void The_pass_that_closes_the_buff_station_is_the_characters_whatever_the_command_line_says_of_the_play_hosts_driver()
    {
        var climber = JourneyPlans.Climber;
        (string Caller, JourneyPlan Plan, StationSpec Spec, FighterTemplate? Fighter, BuffEndPass Expected)[] callers =
        [
            ("mage journey", JourneyPlans.Mage, BuffOf(JourneyPlans.Mage), null, BuffEndPass.Driver),
            ("hero mage journey", JourneyPlans.HeroMage, BuffOf(JourneyPlans.HeroMage), null, BuffEndPass.Driver),
            ("mage corpses journey", JourneyPlans.MageCorpses, BuffOf(JourneyPlans.MageCorpses), null, BuffEndPass.Driver),
            ("autopilot's start pass", climber, AutopilotScenario.BuffSpec, null, BuffEndPass.Driver),
            ("autopilot's upkeep pass", climber, AutopilotScenario.UpkeepSpec, null, BuffEndPass.Driver),
            ("melee journey", JourneyPlans.Melee, BuffOf(JourneyPlans.Melee), FighterTemplate.Melee, BuffEndPass.Forced),
            ("archer journey", JourneyPlans.Archer, BuffOf(JourneyPlans.Archer), FighterTemplate.Archer, BuffEndPass.Forced),
            ("hero brawler journey", JourneyPlans.HeroBrawler, BuffOf(JourneyPlans.HeroBrawler), FighterTemplate.Melee, BuffEndPass.Forced),
            ("hero archer journey", JourneyPlans.HeroArcher, BuffOf(JourneyPlans.HeroArcher), FighterTemplate.Archer, BuffEndPass.Forced),
        ];

        foreach (var (caller, plan, spec, fighter, expected) in callers)
        {
            foreach (var given in Switches)
            {
                var scenario = StationsScenario(plan, spec, given, fighter);
                Assert.True(expected == scenario.EndPass, $"{caller} with [{string.Join(' ', given)}]: {scenario.EndPass}, expected {expected}");
                Assert.Equal(expected == BuffEndPass.Driver, scenario.DriverOn);
                Assert.Equal(fighter, scenario.Fighter);
            }
        }
    }
}
