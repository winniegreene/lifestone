using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Types;
using Xunit;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>The Sword of Lost Light's file, and how its station goes on from what he holds and what stands there (docs/session.md section 58).</summary>
public sealed class LostLightQuestTests
{
    private const string Key = "sword-of-lost-light";
    private const uint Corpse = 0x80009001, Shield = 1457, Sword = 24598;

    // SELECT object_Id, type, value FROM ace_world.weenie_properties_int WHERE object_Id IN (24598, 1457) AND type IN (1, 5, 9, 19, 28, 44, 47, 48, 49, 353); their spells: weenie_properties_spell_book
    private static readonly HandItem LostLight = new("Sword of Lost Light", Sword, 0x1, EquipMask.MeleeWeapon, 450, Damage: 22, Time: 30, Skill: 44)
    {
        Value = 9800,
        Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 },
        Spells = [1590, 1603, 1614, 1624],
    };

    private static readonly HandItem Superior = new("Superior Shield", Shield, 0x2, EquipMask.Shield, 450, ArmorLevel: 120) { Value = 3000, Spells = [247, 421, 1484] };

    private static Quest Quest => QuestCatalog.Get(Key);

    /// <summary>Each thing the quest takes, with the walk to it.</summary>
    private static IReadOnlyList<(QuestStep Go, QuestStep Take)> Fetches => [.. Quest.Steps.Where(s => s.Kind == QuestStepKind.PickUp).Select(s => (Quest.Steps[s.Index - 1], s))];

    /// <summary>The fetches by their place in the file: each is a step a death, a restart or a trip may leave him at.</summary>
    public static TheoryData<int> EachFetch() => [.. Enumerable.Range(0, Fetches.Count)];

    [Fact]
    public void It_is_for_one_who_swings_and_a_mages_travel_and_doors_stay_as_they_are()
    {
        Assert.Contains(QuestCatalog.For(CharacterRole.Fighter), q => q.Key == Key);
        Assert.DoesNotContain(QuestCatalog.For(CharacterRole.WarMage), q => q.Key == Key);
        Assert.Empty(QuestCatalog.LockedDoors(CharacterRole.WarMage));
        Assert.Same(TravelRoutes.Default, TravelRoutes.For(CharacterRole.WarMage));
        Assert.Empty(TravelRoutes.Default.OfQuests);
    }

    [Fact]
    public void It_is_walks_to_what_it_takes_and_no_door_comes_before_its_key()
    {
        Assert.Equal(Quest.Steps.Count, Fetches.Count * 2);
        Assert.All(Fetches, f => Assert.Equal((QuestStepKind.Go, f.Take.Target!.Wcid), (f.Go.Kind, f.Go.Target?.Wcid)));
        foreach (var (key, landblock) in Quest.LockedDoors.Where(d => d.Key is not null).Select(d => (d.Key!.Wcid, d.At.CellId >> 16)).Distinct())
        {
            var fetched = Fetches.Single(f => f.Take.Item!.Wcid == key).Take;
            Assert.Contains(Fetches, f => f.Go.Index > fetched.Index && f.Go.Place!.Cell >> 16 == landblock);
        }
    }

    [Fact]
    public void Its_sentences_read_plain()
    {
        foreach (var line in new[] { Quest.Name, AutopilotPlain.WaitsForItsReturn("Guardian of the Lost Light", 480), AutopilotPlain.QuestGearTaken("Sword of Lost Light") }
            .Concat(Quest.Steps.Select(s => s.What)).Concat(Quest.Steps.Select(s => s.Place?.Name).OfType<string>()).Concat(TravelRoutes.For(CharacterRole.Fighter).Places.Where(p => TravelRoutes.Default.Places.All(d => d.Key != p.Key)).Select(p => p.Name)))
        {
            Assert.Null(AutopilotPlain.Jargon(line));
        }

        Assert.Equal("Waiting up to 8 minutes for the Guardian of the Lost Light to come back: it carries what she needs.", AutopilotPlain.WaitsForItsReturn("Guardian of the Lost Light", 480));
    }

    /// <summary>With the things of the fetches before one in his pack, his first walk is to that one's place, wherever the quest stopped.</summary>
    [Theory]
    [MemberData(nameof(EachFetch))]
    public void It_goes_on_at_the_first_thing_he_lacks(int fetch)
    {
        var rig = Rig(Fetches[fetch].Go.Place!, held: fetch);
        var run = Start(rig);
        StepUntil(rig, run, () => rig.Travel.Requests.Count > 0);

        var first = rig.Travel.Requests[0];
        Assert.Equal(Fetches[fetch].Go.Place!.Cell, first.Destination.Location.Position.CellId);
        Assert.Equal(fetch, rig.Lines("is held already and the next step picks it up: no walk").Count);
    }

    /// <summary>One key lost is fetched again, and nothing else.</summary>
    [Fact]
    public void A_key_that_is_gone_is_fetched_again()
    {
        const int lost = 2;
        var rig = Rig(Fetches[lost].Go.Place!, held: 9, without: lost);
        var run = Start(rig);
        StepUntil(rig, run, () => rig.Travel.Requests.Count > 0);

        Assert.Equal(Fetches[lost].Go.Place!.Cell, rig.Travel.Requests[0].Destination.Location.Position.CellId);
    }

    /// <summary>
    /// The end: from the corpse of the Guardian he has killed, the shield and the sword one after the other, and each goes to his hands at once. The dirk is in the hand until the sword takes its place, and stays in the packs, since his
    /// own dirk is never sold (<see cref="RoleHands.Keeps"/>); the swings are worked out with the sword.
    /// </summary>
    [RequiresDatsFact]
    public void What_the_guardian_carried_ends_in_his_hands()
    {
        var rig = AtTheGuardian(held: Fetches.Count - 2, sheet: true);
        var hands = new HandsServer(rig.R);
        var dirk = hands.Wear(HandItem.AcademyDirk);
        var round = hands.Wear(HandItem.RoundShield);
        rig.Corpse(Corpse, "Guardian of the Lost Light", 2);
        var on = new List<(uint Guid, HandItem Item)> { (hands.Give(LostLight, Corpse), LostLight), (hands.Give(Superior, Corpse), Superior) };
        rig.OnOpen[Corpse] = () => rig.ChestOpens(Corpse, [.. on.Where(i => !rig.Session.State.Self.Inventory.Contains(i.Guid)).Select(i => i.Guid)]);
        var held = new List<string>();
        var run = Start(rig);
        var status = ScenarioStatus.Running;
        for (var end = rig.Now + 300; status == ScenarioStatus.Running && rig.Now < end;)
        {
            status = rig.Turn(run, pump: hands.Pump);
            if (held.LastOrDefault() != hands.Hands)
            {
                held.Add(hands.Hands);
            }
        }

        var state = rig.Session.State;
        Assert.True(status == ScenarioStatus.Succeeded, string.Join("\n", rig.R.H.Log.Lines.TakeLast(40)));
        Assert.Equal(["Academy Dirk + Round Shield", "Academy Dirk", "Academy Dirk + Superior Shield", "Superior Shield", "Sword of Lost Light + Superior Shield"], held);
        Assert.Equal(2, rig.Lines("lies dead").Count);
        Assert.Contains(dirk, RoleHands.Keeps(state).Keys);
        Assert.DoesNotContain(round, RoleHands.Keeps(state).Keys);
        using var dats = DatSet.Open();
        Assert.Equal("Sword of Lost Light", SwingSheetLive.Of(state, SkillTableData.Load(dats)).Sheet!.Weapon.Name);
    }

    /// <summary>With no slot free the shield and the sword each take the place of the cheapest thing he would sell, and no key goes for them.</summary>
    [Fact]
    public void A_full_pack_makes_room_for_what_the_guardian_carried()
    {
        var rig = AtTheGuardian(held: Fetches.Count - 2);
        for (var i = 0u; i < 102 - (uint)(Fetches.Count - 2); i++)
        {
            rig.ValuedItem(0x80001000 + i, 9000 + i, "Gem " + i, 0x800, 500 + i, 1); // the lowest value is the first
        }

        rig.Corpse(Corpse, "Guardian of the Lost Light", 2);
        rig.OnOpen[Corpse] = () =>
        {
            foreach (var (wcid, name) in new[] { (Shield, "Superior Shield"), (Sword, "Sword of Lost Light") }.Where(t => !Held(rig, t.Item1)))
            {
                rig.ChestItem(Corpse + wcid, wcid, name, Corpse);
            }

            rig.ChestOpens(Corpse, [.. new[] { Shield, Sword }.Where(w => !Held(rig, w)).Select(w => Corpse + w)]);
        };
        var status = StepUntil(rig, Start(rig), () => false, maxSeconds: 300);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join("\n", rig.R.H.Log.Lines.TakeLast(40)));
        Assert.True(Held(rig, Shield) && Held(rig, Sword));
        Assert.Equal(["drop:80001000", "drop:80001001"], rig.Events.Where(e => e.StartsWith("drop:", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_guardian_who_is_gone_is_waited_for_and_the_wait_ends_by_name()
    {
        var rig = AtTheGuardian(held: Fetches.Count - 2);
        var run = Start(rig);
        var began = rig.Now;
        var status = StepUntil(rig, run, () => false, maxSeconds: 900);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.InRange(rig.Now - began, 480, 600);
        Assert.NotEmpty(rig.Lines("pick-up:creature-away"));
    }

    /// <summary>His body in a dungeon of the quest is reached by the quest's own portals from where he comes to life, by the corpse trip that stands (<see cref="RungRouteInput.StopAtPlace"/>). A mage's routes know no such place.</summary>
    [Theory]
    [InlineData("lost-light-rithwic", "holtburg-to-network,network-to-rithwic,into-lost-light-rithwic")]
    [InlineData("carved-cave", "holtburg-to-network,network-to-zaikhal,into-carved-cave")]
    [InlineData("halls-of-the-lost-light", "holtburg-to-network,network-to-zaikhal,into-carved-cave,into-halls-of-the-lost-light")]
    public void His_corpse_in_the_quests_dungeon_is_reached_by_the_quests_portals(string place, string hops)
    {
        var ask = new RungRouteInput(GroundCatalog.Get("tusker-lodge"), RungDirection.Out, RungWhere.Home, "holtburg", 35, false, false, false, PortalTie.Unknown, false, null, place);
        var plan = RungRoute.Decide(ask, TravelRoutes.For(CharacterRole.Fighter));

        Assert.Null(plan.Stop);
        Assert.Equal($"{RungRoute.TripRoute}@{place}", plan.RouteKey);
        Assert.Equal(hops.Split(','), plan.Legs.Select(l => l.Label));
        Assert.Equal("rung-change:stop-at-unknown:" + place, RungRoute.Decide(ask, TravelRoutes.Default).Stop);
        Assert.Equal(Quest.Steps.First(s => s.Place is { } p && TravelRoutes.For(CharacterRole.Fighter).PlaceAt((ushort)(p.Cell >> 16))?.Key == place).Place!.Cell >> 16, plan.Legs[^1].Portal!.DestLandblock);
    }

    /// <summary>The station's time holds a trip for each of its eight dungeons and each creature's way back.</summary>
    [Fact]
    public void The_station_has_the_time_its_trips_and_waits_take() =>
        Assert.Equal((8 * AutopilotScenario.QuestTripSeconds) + 480 + (4 * 360) + 240 + (2 * 480), AutopilotScenario.QuestSeconds(Key));

    private static QuestRig AtTheGuardian(int held, bool sheet = false) => Rig(Fetches[^1].Go.Place!, held, sheet: sheet);

    private static QuestRig Rig(QuestPlace at, int held, int? without = null, bool sheet = false)
    {
        var rig = new QuestRig(level: 35);
        rig.Session.State.Policy = Policies.Swordsman();
        if (sheet)
        {
            rig.R.H.Describe(SwordsmanSheet.Description(level: 35)); // before the items: a description's inventory is all she holds
        }

        for (var i = 0; i < held; i++)
        {
            if (i != without)
            {
                var thing = Fetches[i].Take.Item!;
                rig.PackItem(0x80008000u + (uint)i, thing.Wcid!.Value, thing.Name);
            }
        }

        rig.Teleport(at.Cell, at.Point!.Value + new Vector3(0.5f, 0, 0));
        return rig;
    }

    private static QuestRun Start(QuestRig rig) => new(rig.Context(routes: TravelRoutes.For(CharacterRole.Fighter)), Quest, JourneyPlans.FromHome, null);

    private static bool Held(QuestRig rig, uint wcid) => StationItems.InPackOf(rig.Session.State, wcid).Count > 0;

    private static ScenarioStatus StepUntil(QuestRig rig, QuestRun run, Func<bool> done, double maxSeconds = 120)
    {
        var status = ScenarioStatus.Running;
        for (var end = rig.Now + maxSeconds; status == ScenarioStatus.Running && !done() && rig.Now < end;)
        {
            status = rig.Turn(run);
        }

        return status;
    }
}
