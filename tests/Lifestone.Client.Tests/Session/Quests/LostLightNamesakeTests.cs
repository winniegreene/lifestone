using System.Numerics;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// Each key holder of the Lost Light quest has its name in common with ordinary creatures close by, all of them attack on sight, and a corpse names no weenie class: whichever dies first and wherever it falls, the key comes into the pack
/// (docs/session.md section 58).
/// </summary>
public sealed class LostLightNamesakeTests
{
    // SELECT weenie_Class_Id FROM ace_world.landblock_instance WHERE landblock = 0x01F6: the Swamp Rat with the Worn Small Key and the two that stand 2.2 m from it
    private const uint KeyWcid = 1421, HolderWcid = 1405, NamesakeWcid = 1624, Holder = 0x80009301, KeyGuid = 0x80009201;

    private static Quest Quest => QuestCatalog.Get("sword-of-lost-light");

    /// <summary>
    /// All three die to his defence on the walk in, before the pick-up begins, the holder nearest to its place or farthest from it: the key is taken by the loot of the fight, and with no such loot by the step's look into each corpse.
    /// </summary>
    [Theory]
    [InlineData(6, true)]
    [InlineData(2, true)]
    [InlineData(6, false)]
    [InlineData(2, false)]
    public void Three_of_one_name_die_on_the_walk_in(float holder, bool loots)
    {
        var world = new Rats(metres: -9, loots);
        var walks = 0;
        world.Rig.Travel.RunningSteps = _ =>
        {
            if (walks++ > 0)
            {
                return 0;
            }

            foreach (var (guid, wcid, metres, dies) in new[] { (Holder, HolderWcid, holder, 4), (Holder + 1, NamesakeWcid, 4f, 6), (Holder + 2, NamesakeWcid, 5f, 8) })
            {
                world.Attacks(guid, wcid, metres);
                world.DiesAfter(dies, guid, metres);
            }

            return 200;
        };

        world.RunsUntilTheKeyIsTaken(within: 60);
        Assert.Equal(loots, world.Rig.Lines("lies dead").Count == 0);
    }

    /// <summary>It stands at its place and attacks as the pick-up begins, before or after he has turned to it: the kill may be a defence, and no second one is waited for.</summary>
    [Theory]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void The_holder_attacks_him_first(double after)
    {
        var world = new Rats(metres: 0.5f, loots: false);
        world.Rig.Creature(Holder, "Swamp Rat", 2, HolderWcid);
        world.Rig.After(after, () => world.Attacks(Holder, HolderWcid, 2));
        world.DiesAfter(5, Holder, 2);

        world.RunsUntilTheKeyIsTaken(within: 30);
    }

    /// <summary>Only a namesake's corpse lies there: it is opened once and the holder is waited for. It comes back with a namesake, both die to his defence, and its new corpse is looked in.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_holder_comes_back_in_the_wait_and_dies_to_his_defence(bool loots)
    {
        var world = new Rats(metres: 0.5f, loots);
        world.Falls(Holder + 9, 1);
        world.Rig.After(400, () =>
        {
            world.Attacks(Holder, HolderWcid, 2);
            world.Attacks(Holder + 1, NamesakeWcid, 2);
            world.DiesAfter(2, Holder, 2.5f);
            world.DiesAfter(6, Holder + 1, 0.2f);
        });

        world.RunsUntilTheKeyIsTaken(within: 440);
        Assert.Single(world.Rig.Lines("waiting up to 480 s for it to come back"));
        Assert.Single(world.Opened, c => c == Rats.CorpseOf(Holder + 9));
    }

    /// <summary>The rule is the quest file's: no quest of a mage waits for a creature's return, so the loot of her fights keeps nothing new.</summary>
    [Fact]
    public void No_quest_of_a_mage_has_such_a_pick_up() =>
        Assert.DoesNotContain(QuestCatalog.For(CharacterRole.WarMage).SelectMany(q => q.Steps), s => s.RespawnSeconds is not null);

    /// <summary>The first fetch of the quest: he stands <c>metres</c> beside the holder's place with the dirk and the shield in his hands.</summary>
    private sealed class Rats
    {
        private readonly HandsServer _hands;
        private readonly QuestRun _run;

        public Rats(float metres, bool loots)
        {
            Rig.Session.State.Policy = Policies.Swordsman();
            Rig.R.H.Describe(SwordsmanSheet.Description(level: 25));
            _hands = new HandsServer(Rig.R);
            _hands.Wear(HandItem.AcademyDirk);
            _hands.Wear(HandItem.RoundShield);
            var place = Quest.Steps[0].Place!;
            Rig.Teleport(place.Cell, place.Point!.Value + new Vector3(metres, 0, 0));
            var context = Rig.Context(routes: TravelRoutes.For(CharacterRole.Fighter));
            context.Facts.BuffBotProfile = CharacterRole.Fighter.BuffBotRound;
            context.Facts.KillLoot = loots ? LootRules.Default : null;
            _run = new QuestRun(context, Quest, JourneyPlans.FromHome, null);
        }

        public QuestRig Rig { get; } = new(level: 25);

        public List<uint> Opened { get; } = [];

        public static uint CorpseOf(uint creature) => creature + 0x100;

        public void Attacks(uint guid, uint wcid, float metres) => Rig.Attacker(guid, "Swamp Rat", metres, wcid);

        public void DiesAfter(double seconds, uint guid, float metres) => Rig.After(seconds, () =>
        {
            ((ISkirmishHost)_run).Killed(guid, "Swamp Rat"); // the rig's server answers no swing, so the skirmish's word to the quest is said for it
            Rig.Kill(guid);
            Falls(guid, metres);
        });

        /// <summary>The corpse of <paramref name="guid"/>, <paramref name="metres"/> from him; the holder's has the key in it.</summary>
        public void Falls(uint guid, float metres)
        {
            var corpse = CorpseOf(guid);
            Rig.Corpse(corpse, "Swamp Rat", metres);
            Rig.OnOpen[corpse] = () =>
            {
                Opened.Add(corpse);
                if (guid != Holder || HasKey)
                {
                    Rig.ChestOpens(corpse);
                    return;
                }

                Rig.ChestOpens(corpse, KeyGuid); // the list first, then the thing in it, as the server sends them
                var basis = ReducerHarness.Create(KeyGuid, ReducerHarness.Stamps(), null, name: "Worn Small Key");
                Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with
                {
                    Weenie = basis.Weenie with
                    {
                        Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden, ContainerId = corpse, WeenieClassId = KeyWcid, ItemType = 0x4000, Value = 50, Burden = 50,
                    },
                }, isUpdate: false);
            };
        }

        public void RunsUntilTheKeyIsTaken(double within)
        {
            var status = ScenarioStatus.Running;
            for (var end = Rig.Now + within; status == ScenarioStatus.Running && Rig.Now < end && Rig.Lines("quest_step: n=1 ").Count == 0;)
            {
                status = Rig.Turn(_run, pump: _hands.Pump);
            }

            Assert.True(status == ScenarioStatus.Running && HasKey, $"{status} {_run.Failure}\n{string.Join("\n", Rig.R.H.Log.Lines.TakeLast(40))}");
            Assert.Empty(Rig.Lines("CHECK FAILED"));
        }

        private bool HasKey => StationItems.InPackOf(Rig.Session.State, KeyWcid).Count > 0;
    }
}
