using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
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
    public void A_settings_file_with_no_line_for_it_lets_him_take_it_by_himself_and_refuses_it_to_a_mage()
    {
        static string? Refusal(string plays) =>
            AutopilotGroundRules.Of("bare", AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {plays}\n").Settings).QuestRefusal(Key, QuestTaker.Self, Quest.Ladder!.FromLevel);

        Assert.Null(Refusal("fighter"));
        Assert.StartsWith(QuestCatalog.NotOfferedToken, Refusal("climber"), StringComparison.Ordinal);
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
        string[] round = [AutopilotPlain.RoundTooShort("to the Guardian", 0), AutopilotPlain.RoundTooShort("to the Guardian", 119), AutopilotPlain.RoundTooShortToWait("Guardian", 0), AutopilotPlain.RoundTooShortToWait("Guardian", 899)];
        foreach (var line in new[] { Quest.Name, AutopilotPlain.WaitsForItsReturn("Guardian of the Lost Light", 480), AutopilotPlain.QuestGearTaken("Sword of Lost Light") }.Concat(round)
            .Concat(Quest.Steps.Select(s => s.What)).Concat(Quest.Steps.Select(s => s.Place?.Name).OfType<string>()).Concat(TravelRoutes.For(CharacterRole.Fighter).Places.Where(p => TravelRoutes.Default.Places.All(d => d.Key != p.Key)).Select(p => p.Name)))
        {
            Assert.Null(AutopilotPlain.Jargon(line));
        }

        Assert.Equal("Waiting up to 8 minutes for the Guardian of the Lost Light to come back: it carries what she needs.", AutopilotPlain.WaitsForItsReturn("Guardian of the Lost Light", 480));
        Assert.Equal(
            [
                "Not going to the Guardian yet: he needs Koji's buffs for what waits there.",
                "Not going to the Guardian yet: Koji's buffs last 1 more minute, too short for what waits there.",
                "Not waiting for the Guardian to come back: he needs Koji's buffs to fight it.",
                "Not waiting for the Guardian to come back: Koji's buffs last 14 more minutes, too short for the wait and the fight.",
            ],
            round.Select(HisWords.Of));
    }

    /// <summary>
    /// The Rithwic Crypt with its wasps, the cave and the Halls ask for the bot's round, the other towns' dungeons do not; no walk asks for more than a visit home always leaves on him. In the cave and the Halls none asks for more than the
    /// walk before it, so a walk begun is not stopped at the next.
    /// </summary>
    [Fact]
    public void The_crypt_the_cave_and_the_halls_ask_for_the_round_and_a_visit_always_leaves_enough()
    {
        var asked = Fetches.Where(f => f.Go.RoundSeconds is not null).ToList();

        Assert.Equal(Fetches.Where(f => f.Go.Place!.Cell >> 16 is 0x01CD or 0x018F or 0x01CE), asked);
        Assert.All(asked, f => Assert.InRange(f.Go.RoundSeconds!.Value, 1, (int)BuffBotRule.RenewUnderSeconds));
        Assert.Equal(asked.Skip(1).Select(f => f.Go.RoundSeconds).OrderDescending(), asked.Skip(1).Select(f => f.Go.RoundSeconds));
    }

    /// <summary>With the six keys of the towns' dungeons in his pack the next walk is the Carved Cave's. With less of the round left than it asks he does not set out, and the errand ends by name.</summary>
    [Theory]
    [InlineData(0, "he needs Koji's buffs for what waits there.")]
    [InlineData(-90, "Koji's buffs last {0} more minutes, too short for what waits there.")]
    [InlineData(100, null)]
    public void The_walk_to_the_cave_is_made_only_under_a_round_that_lasts(int beyond, string? why)
    {
        const int keys = 6;
        var walk = Fetches[keys].Go;
        var rig = Rig(Fetches[0].Go.Place!, held: keys);
        if (beyond != 0)
        {
            RoundOnHim(rig, walk.RoundSeconds!.Value + beyond);
        }

        var run = Start(rig);
        List<string> SetsOut() => rig.Lines("go: by the Town Network to The Carved Cave: hops out-of-lost-light-holtburg,holtburg-to-network,network-to-zaikhal,into-carved-cave");
        var status = StepUntil(rig, run, () => SetsOut().Count > 0);

        if (why is null)
        {
            Assert.Single(SetsOut());
            return;
        }

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Empty(SetsOut());
        Assert.StartsWith($"{walk.Index}:go: {QuestRun.RoundShort}: every line of 'sword' stands for ", run.Failure, StringComparison.Ordinal);
        why = string.Format(CultureInfo.InvariantCulture, why, (walk.RoundSeconds + beyond) / 60);
        Assert.Equal($"Not going {walk.What} yet: {why}", HisWords.Of(((IStationSays)run).Said!.Value.Text));
    }

    /// <summary>
    /// With the nine keys in his pack his next walk is the Halls'. Its own seconds count from the cave's last chest: from there they are asked, and from anywhere else the way leads through the cave and asks for the cave's longest walk.
    /// </summary>
    [Theory]
    [InlineData(false, 1000, false)]
    [InlineData(false, 1810, true)] // a little over the cave's 1,800 s, as the rig's clock runs before the walk
    [InlineData(true, 1000, true)]
    [InlineData(true, 400, false)]
    public void The_walk_to_the_halls_asks_from_outside_for_the_round_of_the_whole_way(bool inTheCave, int round, bool goes)
    {
        const int keys = 9;
        var rig = Rig(Fetches[inTheCave ? keys - 1 : 0].Go.Place!, held: keys);
        RoundOnHim(rig, round);
        var run = Start(rig);
        bool SetsOut() => rig.Lines("go: by the Town Network to The Halls of the Lost Light: hops ").Count > 0;
        var status = StepUntil(rig, run, SetsOut);

        Assert.True(goes == SetsOut(), run.Failure);
        if (!goes)
        {
            Assert.Equal(ScenarioStatus.Failed, status);
            Assert.StartsWith($"{Fetches[keys].Go.Index}:go: {QuestRun.RoundShort}: ", run.Failure, StringComparison.Ordinal);
            Assert.EndsWith($" asks for {Fetches[inTheCave ? keys : 6].Go.RoundSeconds}", run.Failure, StringComparison.Ordinal);
        }
    }

    /// <summary>From home every quest place behind Zaikhal, the road to the cave among them, asks for the round of the cave's first walk, and the crypt at Rithwic with its road for its own. The other towns' places ask for none.</summary>
    [Fact]
    public void From_home_each_place_on_the_way_to_the_halls_asks_for_the_whole_ways_round()
    {
        var routes = TravelRoutes.For(CharacterRole.Fighter);
        Assert.Contains((ushort)0x808A, routes.OfQuests);
        Assert.All(routes.OfQuests, block => Assert.Equal(
            routes.PlaceAt(block)!.Key switch
            {
                "zaikhal" or "carved-cave" or "halls-of-the-lost-light" => Fetches[6].Go.RoundSeconds,
                "rithwic" or "lost-light-rithwic" => Fetches[5].Go.RoundSeconds,
                _ => 0,
            },
            QuestRound.SecondsFor([Quest], routes, routes.StartLifestone.Cell, (uint)block << 16)));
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

    /// <summary>A stop came right after the sword's pick-up, and the keys are used up or gone: nothing is fetched any more, the sword goes to his hand and the quest is done where he stands.</summary>
    [Fact]
    public void With_the_sword_in_his_packs_the_quest_is_done_and_no_key_is_fetched()
    {
        var rig = AtTheGuardian(held: 0, sheet: true);
        var hands = new HandsServer(rig.R);
        hands.Wear(HandItem.AcademyDirk);
        hands.Wear(HandItem.RoundShield);
        hands.Give(LostLight);
        var run = Start(rig);
        var status = ScenarioStatus.Running;
        for (var end = rig.Now + 60; status == ScenarioStatus.Running && rig.Now < end;)
        {
            status = rig.Turn(run, pump: hands.Pump);
        }

        Assert.True(status == ScenarioStatus.Succeeded, string.Join("\n", rig.R.H.Log.Lines.TakeLast(20)));
        Assert.True(run.QuestDone);
        Assert.Empty(rig.Travel.Requests);
        Assert.Equal("Sword of Lost Light + Round Shield", hands.Hands);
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

    /// <summary>He is waited for as long as the round lasts for the wait and the fight after it: 480 s and the 600 s of the walk there.</summary>
    [Theory]
    [InlineData(1080 + 60, 480, "pick-up:creature-away")]
    [InlineData(1080 - 60, 0, QuestRun.RoundShort)]
    public void A_guardian_who_is_gone_is_waited_for_while_the_round_lasts_and_the_wait_ends_by_name(int round, int waited, string ends)
    {
        var rig = AtTheGuardian(held: Fetches.Count - 2);
        RoundOnHim(rig, round);
        var run = Start(rig);
        var began = rig.Now;
        var status = StepUntil(rig, run, () => false, maxSeconds: 900);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.InRange(rig.Now - began, waited, waited + 120);
        Assert.StartsWith($"{Fetches[^2].Take.Index}:pick-up: {ends}: ", run.Failure, StringComparison.Ordinal);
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

    /// <summary>Every line of his round on him for <paramref name="seconds"/> more.</summary>
    private static void RoundOnHim(QuestRig rig, double seconds) =>
        rig.Session.State.Self.Qualities.SetActiveEnchantments([.. CharacterRole.Fighter.BuffBotRound.Lines.Select(line => new ActiveEnchantment(
            new EnchantmentDesc { SpellId = (ushort)line.SpellId, Caster = BotTestId.Guid, Duration = seconds }, rig.Now))]);

    private static QuestRun Start(QuestRig rig)
    {
        var context = rig.Context(routes: TravelRoutes.For(CharacterRole.Fighter));
        context.Facts.BuffBotProfile = CharacterRole.Fighter.BuffBotRound; // as the autopilot says it to its stations
        return new QuestRun(context, Quest, JourneyPlans.FromHome, null);
    }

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
