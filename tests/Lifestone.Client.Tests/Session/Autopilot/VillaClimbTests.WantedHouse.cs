using System.Globalization;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Quartermaster;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The one villa a character's settings file names (<c>villa_house</c>; docs/session.md section 117) in the level up job: the purchase is told which, a taken one is waited for a buff cycle at a time while the other steps go on, and the
/// swordsman's own file starts none of it under the villa's level or with its switch off. An order for stored pieces reads the owned house's chests. The stations themselves are proved in <c>VillaHouseTests</c>.
/// </summary>
public sealed partial class VillaClimbTests
{
    /// <summary>
    /// The level up job as a start runs it by the settings file <paramref name="text"/>, of which <paramref name="refused"/> lines are kept out: the command line's <paramref name="given"/> options, the switches the file adds to them
    /// (<see cref="AutopilotDisplay.Switches"/>) and its rules. Its <c>gates</c> are ignored: the scripted world has no creature on a way in, so no approach can be judged open.
    /// </summary>
    private static AutopilotOptions By(string text, string[] given, int refused)
    {
        const string file = "Autopilot-Test.ini";
        var read = AutopilotSettingsFile.Parse(text);
        Assert.Equal(refused, read.Problems.Count);
        read.Settings.Gates = AutopilotGates.Ignore;
        var (arguments, _) = AutopilotDisplay.Switches(["--autopilot-job=level-up", .. given], read.Settings, file);
        var job = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(arguments)) with { TripAfterKills = 1, GroundRules = AutopilotGroundRules.Of(file, read.Settings) };
        var options = job.WithSettings(null); // as the headless host does over the rules it read
        Assert.Empty(options.Errors);
        return options;
    }

    /// <summary>The swordsman's first file with the four stone fetches his own to start and <c>villa</c> switched <paramref name="on"/> or off, whatever his first file says of them.</summary>
    private static string SwordsmanWithVilla(bool on = true)
    {
        var settings = AutopilotSettingsFile.FirstSwordsman();
        settings.Villa = on;
        foreach (var cave in WritFacts.Caves)
        {
            settings.SetQuestWord(cave.QuestKey, AutopilotQuestUse.Auto);
        }

        return AutopilotSettingsFile.Write(null, settings);
    }

    /// <summary>
    /// The level up job on the ground the character's own ladder has at <paramref name="level"/>, by the settings file <paramref name="text"/> and the command line's <paramref name="given"/> options: the town trips, the stone
    /// fetches and the villa's stations end well, each of the last two with its name in the list.
    /// </summary>
    private (ApWorld World, AutopilotScenario Autopilot, List<string> Steps) ClimbingBy(string text, int level, string[]? given = null, int refused = 0)
    {
        var options = By(text, given ?? [], refused);
        var steps = new List<string>();
        var timers = new QuestTimers("Test");
        var w = new ApWorld(LadderLoader.For(options.Role).RungFor(level).GroundKey!, output, atHome: false) { Quests = timers, Spells = QuartersState.Spells() };
        var arrival = w.Ground.ArrivalDestination().Location.Position;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Villa => Step(spec, steps),
            StationKinds.Quest => Fetch(spec, steps, timers),
            StationKinds.Logistics => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=0 bought=0"),
            StationKinds.RungChange => new ScriptedRun(spec.Name, _ =>
            {
                var home = spec.Arguments[RungChangeStation.DirectionArgument] == "home";
                w.Trip.Vendor.StandAt(home ? w.Ground.Home.LifestoneCell : arrival.CellId, home ? w.Ground.Home.LifestonePoint : arrival.Local);
                return ScenarioStatus.Succeeded;
            }, () => $"ground={w.Ground.Key} ok=yes fail=none"),
            _ => null,
        };
        w.OwnKit();
        w.Level(level);
        NoHouse(w);
        var autopilot = w.Autopilot(options);
        autopilot.TrophyQuests = [];
        autopilot.VillaNowForTest = Monday;
        return (w, autopilot, steps);
    }

    /// <summary>The purchase station ends as it does at a villa somebody else owns; each call's clock and spec go in the list given back.</summary>
    private static List<(double At, StationSpec Spec)> PurchaseFindsItOwned(ApWorld w)
    {
        var calls = new List<(double At, StationSpec Spec)>();
        var inner = w.Factory.Script;
        w.Factory.Script = spec => spec.Kind == StationKinds.Villa && spec.Arguments[VillaStations.StepArgument] == VillaPurchaseStation.StationName
            ? new ScriptedRun(
                spec.Name,
                _ =>
                {
                    calls.Add((w.Now, spec));
                    return ScenarioStatus.Failed;
                },
                () => "block=slumlordvilla1401-1440 house=0 guardian=0x00000000 tried=1 ok=no reason=" + VillaPurchaseStation.HouseOwned) { Failure = "villa:house-owned: house 1422 is the one wanted and belongs to Somebody" }
            : inner?.Invoke(spec);
        return calls;
    }

    /// <summary>A town trip ordered every five minutes of the world's clock, whatever the character's stock lines ask: the villa's steps are weighed at a town trip's end.</summary>
    private static Action<AutopilotScenario> TripsOrdered(ApWorld w)
    {
        var next = w.Now;
        return autopilot =>
        {
            if (w.Now >= next && autopilot.State == AutopilotState.Fight && autopilot.AskOrder(new ScenarioOrder(string.Create(CultureInfo.InvariantCulture, $"trip-{next:0}"), ScenarioOrderKind.Trip)) is null)
            {
                next = w.Now + 300;
            }
        };
    }

    private static List<string> Told(AutopilotScenario autopilot) => [.. Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text)];

    [Fact]
    public void A_wanted_villa_somebody_else_owns_is_looked_at_again_each_buff_cycle_and_no_other_is_asked_for()
    {
        var (w, autopilot, steps) = ClimbingBy(SwordsmanWithVilla(), VillaSchedule.FromLevel);
        VillaRig.PriceHeld(w);
        var calls = PurchaseFindsItOwned(w);
        var trips = TripsOrdered(w);
        string? said = null;
        w.Run(autopilot, a => calls.Count >= 2 || a.StopName is not null, 80000, a =>
        {
            trips(a);
            said ??= Told(a).Find(t => t.StartsWith("Villa ", StringComparison.Ordinal));
        });

        Assert.Null(autopilot.StopName);
        Assert.Equal(2, calls.Count);
        Assert.All(calls, c => Assert.Equal("1422", c.Spec.Arguments[VillaStations.HouseArgument]));
        Assert.True(calls[1].At - calls[0].At >= SetAsides.CycleSeconds, $"asked again {calls[1].At - calls[0].At:0.0} s after, inside the buff cycle of {SetAsides.CycleSeconds:0} s");
        Assert.Contains(steps, s => s.StartsWith("fetch:", StringComparison.Ordinal)); // the first rent's writs meanwhile
        Assert.Equal("Villa 1422 belongs to somebody else, and no other is wanted. Looking again in 45 minutes.", said);
        Assert.Null(AutopilotPlain.Jargon(said!));
        Assert.Contains(w.Lines, l => l.StartsWith("villa: step failed: ", StringComparison.Ordinal) && l.Contains("failed:villa:villa-purchase:house-owned", StringComparison.Ordinal) && l.EndsWith("the climb goes on by the recovery's way home", StringComparison.Ordinal));
    }

    /// <summary>
    /// The swordsman's kept file with the villa switched on, and the villas his purchase goes to. With his line as his first file has it, left out, as in a file older than the key, or refused, it is his one villa. Only <c>any</c>,
    /// written, opens the others.
    /// </summary>
    [Theory]
    [InlineData("villa_house = 1422", 0, new uint[] { 1422 })]
    [InlineData(null, 0, new uint[] { 1422 })]
    [InlineData("villa_house = 1424", 1, new uint[] { 1422 })]
    [InlineData("villa_house =", 1, new uint[] { 1422 })]
    [InlineData("villa_house = any", 0, new uint[] { 1423, 1426, 1425 })]
    public void The_swordsmans_purchase_goes_to_his_one_villa_unless_his_file_asks_for_any(string? line, int refused, uint[] tried)
    {
        const string his = "\r\nvilla_house = 1422\r\n";
        var first = SwordsmanWithVilla();
        Assert.Contains(his, first, StringComparison.Ordinal);
        var (w, autopilot, _) = ClimbingBy(first.Replace(his, line is null ? "\r\n" : $"\r\n{line}\r\n", StringComparison.Ordinal), VillaSchedule.FromLevel, refused: refused);
        VillaRig.PriceHeld(w);
        var calls = PurchaseFindsItOwned(w);
        w.Run(autopilot, a => calls.Count >= 1 || a.StopName is not null, 20000);

        Assert.Null(autopilot.StopName);
        var station = Assert.IsType<VillaPurchaseStation>(VillaStations.Create(Assert.Single(calls).Spec));
        Assert.Equal(tried, station.Block.Houses.Select(h => h.HouseId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("villa_house = any\n")]
    public void A_mage_that_names_no_villa_asks_for_the_purchase_she_always_did(string line)
    {
        var (w, autopilot, _) = ClimbingBy($"[Settings]\nplays_as = climber\n{line}[Grounds]\ntusker-armory = auto\n", VillaSchedule.FromLevel);
        VillaRig.PriceHeld(w);
        var calls = PurchaseFindsItOwned(w);
        w.Run(autopilot, a => (calls.Count >= 1 && a.State == AutopilotState.Fight) || a.StopName is not null, 20000);

        Assert.Null(autopilot.StopName);
        Assert.Equal([VillaStations.OpensAtArgument, VillaStations.StepArgument], Assert.Single(calls).Spec.Arguments.Keys.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Told(autopilot), t => t.StartsWith("Villa ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The swordsman's file at the level before the villa's and at it. Switched on, the first step runs at that level and none before it. With <c>villa = off</c> none runs, though the stone fetches are his to start, and none with the
    /// launcher's <c>-NoVilla</c>, which gives the option over the file.
    /// </summary>
    [Theory]
    [InlineData(true, VillaSchedule.FromLevel, null, null)]
    [InlineData(true, VillaSchedule.FromLevel - 1, null, "under-level")]
    [InlineData(false, VillaSchedule.FromLevel, null, VillaOrderRule.Off)]
    [InlineData(true, VillaSchedule.FromLevel, "--autopilot-villa=off", VillaOrderRule.Off)]
    public void The_swordsmans_villa_starts_at_its_level_with_its_switch_on_and_never_with_it_off(bool on, int level, string? given, string? held)
    {
        var (w, autopilot, steps) = ClimbingBy(SwordsmanWithVilla(on), level, given is null ? [] : [given]);
        w.Run(autopilot, a => (w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics) >= 2 && a.State == AutopilotState.Fight) || steps.Count > 0 || a.StopName is not null, 20000);

        Assert.Null(autopilot.StopName);
        if (held is null)
        {
            Assert.Equal([LockpickBuyStation.StationName], steps); // the price's lockpick, the schedule's first step
            return;
        }

        Assert.Empty(steps);
        Assert.Equal(held, autopilot.VillaVerdict("t", new VillaAsk(VillaUntil.Step, ByPerson: false, null)).Token);
    }

    /// <summary>A retrieve or a discard of a piece last seen in a chest at Mire Hill: found in the owned house's chests, and in no chest there when it was seen in the other house's.</summary>
    [Theory]
    [InlineData(1423u, 1422u)]
    [InlineData(1422u, 1423u)]
    public void An_order_for_a_stored_piece_looks_in_the_owned_houses_chests_and_not_in_the_neighbours(uint owned, uint neighbour)
    {
        static VillaHouse House(uint id) => VillaFacts.Houses.Single(h => h.HouseId == id);
        const uint Here = 0x80001234, There = 0x80005678;
        var (w, autopilot, _) = Climber(houseKnown: false);
        VillaRig.Owned(w, Monday, House(owned));
        w.Run(autopilot, frames: 1);
        var memory = VillaChestMemory.For(w.Trip.Vendor.State);
        var mine = House(owned).Chests[1].Guid;
        memory.Saw(mine, [new ChestThing(Here, 6353, "Pyreal Mote", 1)]);
        memory.Saw(House(neighbour).Chests[1].Guid, [new ChestThing(There, 6353, "Pyreal Mote", 1)]);

        var found = autopilot.StorageVerdict(new StorageAsk([Here], Discard: false));
        Assert.Equal((StorageOrderAnswer.Run, mine), (found.Answer, Assert.Single(found.Pieces).Chest));
        Assert.Contains($"to take from house {owned}: ", found.Detail, StringComparison.Ordinal);
        foreach (var discard in new[] { false, true })
        {
            var missing = autopilot.StorageVerdict(new StorageAsk([There], discard));
            Assert.Equal((StorageOrderAnswer.Refuse, StorageOrderRule.NotInStorage), (missing.Answer, missing.Token));
            Assert.Contains($"is in no chest of house {owned} ", missing.Detail, StringComparison.Ordinal);
        }
    }
}
