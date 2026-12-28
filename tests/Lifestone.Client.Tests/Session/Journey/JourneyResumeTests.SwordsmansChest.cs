using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>The swordsman at the starting chest with everything the Academy leaves him with: the plate in the robe's place, what he carries at each step, and the two oils after it.</summary>
public sealed partial class JourneyResumeTests
{
    private const uint Oil = 0x80000D40, OilTwo = 0x80000D41, Boots = 0x80000D42, Coat = 0x80000D43, RobeGuid = 0x80000D56, Stone = 0x80000D57;
    private const uint StrengthSelfTwo = 1328, StrengthOtherSeven = 2086;

    /// <summary>The plate of the chest (<see cref="SwordsmanSheet.Plate"/>) and its trinket.</summary>
    private static readonly (uint Guid, uint Wcid, string Name, uint Coverage, uint Locations, ushort Burden)[] Plate =
    [
        .. SwordsmanSheet.Plate.Select((p, i) => (0x80000D50 + (uint)i, p.Wcid, p.Name, p.Coverage, (uint)p.Valid, (ushort)p.Burden)),
        (0x80000D55, Trinket, "Pathwarden Trinket", 0, 0x4000000, 60),
    ];

    /// <summary>ACE's side of his visit: the chest's pieces, the burden it writes, the hauberk's own Strength line, the oils' recipes.</summary>
    private sealed class Visit
    {
        public Visit(CharacterPolicy policy, bool botsLines = false)
        {
            World = new World(Holtburg, new Vector3(84, 7.7f, 94));
            var r = World.Rig.R;
            r.H.State.Policy = policy;
            r.H.Describe(SwordsmanSheet.Description(level: 5));
            r.CombatModeIs(CombatModes.NonCombat);
            if (botsLines)
            {
                Strength(StrengthOtherSeven, power: 300, points: StandingStrength.BotPoints);
            }

            Hands = new HandsServer(r);
            SwordsmanSheet.StarterPack(Hands);
            (Dirk, Wand) = (Guid(OilCraft.Dirk.Target), Guid(OilCraft.Wand.Target));
            World.Rig.ValuedItem(0x80000D60, Token, "Pathwarden Token", 0x80, 0, 10); // starterGear.json, the Jump skill's gear, with the burdens of weenie_properties_int type 5
            World.Rig.ValuedItem(0x80000D61, 166, "Sack", 0x200, 0, 15);
            World.Rig.ValuedItem(0x80000D62, 259, "Bread", 0x20, 0, 35);
            World.Rig.ValuedItem(0x80000D63, 20646, "Ust", 0x20000000, 0, 10);
            World.Rig.ValuedItem(0x80000D64, 30988, "Letter From Home", 0x2000, 0, 5);
            World.Rig.ValuedItem(Oil, OilCraft.OilWcid, "Oil of Rendering", 0x80, 0, 5);
            World.Rig.ValuedItem(OilTwo, OilCraft.OilWcid, "Oil of Rendering", 0x80, 0, 5);
            World.Piece(Coat, 13210, "Academy Coat", 0x3C00, 0x200, 600);
            World.Piece(Boots, 115, "Leather Boots", 0x10000, 0x180, 420, worn: true);
            World.Piece(0x80000D65, 2595, "Baggy Tunic", 0x28, 0xE, 57, worn: true);
            World.Piece(0x80000D66, 2603, "Baggy Breeches", 0x13, 0x44, 90, worn: true);
            World.Rig.OnOpen[World.Chest] = () =>
            {
                foreach (var p in Plate)
                {
                    World.Piece(p.Guid, p.Wcid, p.Name, p.Coverage, p.Locations, p.Burden, inChest: true);
                }

                World.Piece(RobeGuid, Robe, "Pathwarden Robe", 0x17F00, 0x200, 200, inChest: true);
                World.Piece(Stone, 4616, "Great Mana Stone", 0, 0, 50, inChest: true); // the last lift, with no wield after it: the oil comes right behind
                World.Rig.ChestOpens(World.Chest, [.. Plate.Select(p => p.Guid), RobeGuid, Stone]);
            };
            World.Rig.OnRecipe = Craft;
            Weigh();
        }

        public World World { get; }

        public HandsServer Hands { get; }

        public GameState State => World.Rig.R.H.State;

        public uint Dirk { get; }

        public uint Wand { get; }

        /// <summary>Whether the stop at the buff bot applies to the run.</summary>
        public bool BotOn { get; init; }

        /// <summary>The weenie class of the target whose craft the server answers with nothing.</summary>
        public uint MakesNothing { get; init; }

        /// <summary>How many of the next crafts the server answers as busy, with nothing of the client's own to show why.</summary>
        public int BusyAnswers { get; set; }

        /// <summary>The targets an oil was used on, in order, a refused use too.</summary>
        public List<uint> Crafts { get; } = [];

        public PathwardenRun Play()
        {
            var context = World.Rig.Context();
            context.Facts.BuffBotOn = () => BotOn;
            var run = new PathwardenRun(context, QuestCatalog.Get("pathwarden"));
            Status = World.Rig.Run(run, dt: 0.05, pump: () => // fine enough to send the oil inside a pick-up's return motion
            {
                World.Serve();
                Hands.Pump();
                Weigh();
                if (_lifts != (_lifts = World.Rig.Events.Count(e => e.StartsWith("pick-up:", StringComparison.Ordinal))))
                {
                    _busyUntil = World.Rig.Now + 0.25 + 0.733; // the rig's answer to the lift, then ACE's EnqueuePickupDone over the human motion table
                }
            }).Status;
            return run;
        }

        public ScenarioStatus Status { get; private set; }

        public string Log => string.Join("\n", World.Rig.R.H.Log.Lines);

        public List<string> Lines(string needle) => World.Rig.Lines(needle);

        /// <summary>The station's own load lines.</summary>
        public List<string> Loads => Lines("] load: ");

        private void Craft(uint source, uint target)
        {
            if (source is Oil or OilTwo)
            {
                Crafts.Add(target);
                if (World.Rig.Now - 0.5 < _busyUntil || BusyAnswers-- > 0) // the rig hands the use over 0.5 s after its send; ACE's RecipeManager.cs:45
                {
                    World.Rig.R.UseDone(WeenieErrorText.YoureTooBusy);
                    return;
                }
            }

            if (source is Oil or OilTwo && State.Objects.TryGet(target, out var o) && o.Weenie.WeenieClassId != MakesNothing && State.Policy.Role.OilCrafts.FirstOrDefault(c => c.Target == o.Weenie.WeenieClassId) is { } craft)
            {
                World.Rig.Removed(source);
                Hands.Lose(target);
                Hands.Give(craft.Made == OilCraft.Dirk.Made ? HandItem.AcademyDirk : HandItem.TrainingWand with { Name = craft.MadeName, Wcid = craft.Made });
            }

            World.Rig.R.UseDone();
        }

        private uint Guid(uint wcid) => State.Self.Inventory.Pack.First(e => State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == wcid).Guid;

        /// <summary>ACE's EncumbranceVal (PropertyInt 5) after each change, and the worn hauberk's Strength Self II.</summary>
        private void Weigh()
        {
            var held = new List<uint>();
            GearInventory.Collect(State, held);
            var burden = held.Sum(g => State.Objects.TryGet(g, out var o) ? o.Weenie.Burden ?? 0 : 0);
            if (burden != _burden)
            {
                World.Rig.R.PrivateInt(5, _burden = burden);
            }

            if (!_hauberk && World.Wears(Plate[0].Guid))
            {
                _hauberk = true;
                Strength(StrengthSelfTwo, power: 50, points: 15);
            }
        }

        private void Strength(uint spell, uint power, float points) => World.Rig.R.Server((p, s) =>
            AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)spell, 1, 1, 0, power, 0, 3600, p, 0f, 0f, 0.0, 0x2000000 | 0x8000 | 0x1000 | 0x1, 1, points, 0)));

        private int _burden = -1;
        private int _lifts;
        private double _busyUntil;
        private bool _hauberk;
    }

    /// <summary>
    /// His load at each step, by the world database's burdens: the starter pack 1,410 (<see cref="SwordsmanSheet"/>), what the Jump skill's gear leaves him 65, the two oils 10 and the clothes he wears 147 make 1,632 once the coat and the
    /// boots are shed; the plate and the trinket add 6,600 and the mana stone 50. The capacity is 150 a point of Strength (Player_Inventory.cs <c>GetEncumbranceCapacity</c> @95ef426d): 115 with the hauberk's own Strength line, 140 under the buff bot's, the stronger one.
    /// </summary>
    [Theory]
    [InlineData(false, "17250 (Strength 115)", "off")]
    [InlineData(true, "21000 (Strength 140)", "up")]
    public void The_swordsman_wears_the_plate_with_his_whole_pack_on_him_and_then_oils_the_dirk_and_the_wand(bool botsLines, string capacity, string botFirst)
    {
        var v = new Visit(Policies.Swordsman(), botsLines) { BotOn = botsLines };
        var run = v.Play();

        Assert.True(v.Status == ScenarioStatus.Succeeded, v.Log);
        Assert.Contains($"form=armour load={(botsLines ? 39 : 48)}% bot_first={botFirst} ", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Contains("worn=6/6 blocked=0", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Equal([4132, 6132, 6732, 7632, 8172, 8232, 8282], v.Loads.Select(l => int.Parse(l.Split("burden ")[1].Split(' ')[0], CultureInfo.InvariantCulture)));
        Assert.All(v.Loads, l => Assert.Contains($" of the capacity {capacity}: ", l, StringComparison.Ordinal));
        Assert.All(v.Loads, l => Assert.Contains("run modifier 1.00 (raw Strength 100)", l, StringComparison.Ordinal));
        Assert.All(Plate, p => Assert.True(v.World.Wears(p.Guid), p.Name));
        Assert.Equal([Boots, Coat], v.World.Sent(FakeSendKind.DropItem)); // the leather set is not his: the boots it would keep go too

        // The dirk first, then the wand with the second oil: the hands stay empty, the start audit fills them
        Assert.Equal([v.Dirk, v.Wand], v.Crafts);
        Assert.Equal("Academy Dirk, Academy Wand, Foci of Artifice, Handy Healing Kit, Lead Scarab, Prismatic Taper, Round Shield", v.Hands.Held);
        Assert.Contains(Stone, v.State.Self.Inventory.Pack.Select(e => e.Guid));
        Assert.Equal(string.Empty, v.Hands.Hands);
        Assert.EndsWith("; it stays in the pack (m6-academy-oil)", v.Lines("gear: academy oil: check after: ")[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "Academy Dirk")]
    [InlineData(2, "Training Dirk")]
    public void A_busy_answer_gets_the_oil_used_once_more_and_no_more(int refusals, string dirk)
    {
        var v = new Visit(Policies.Swordsman()) { BusyAnswers = refusals };
        v.Play();

        Assert.True(v.Status == ScenarioStatus.Succeeded, v.Log);
        Assert.Equal([v.Dirk, v.Dirk, v.Wand], v.Crafts);
        Assert.Contains(dirk, v.Hands.Held, StringComparison.Ordinal);
        Assert.Contains("Academy Wand", v.Hands.Held, StringComparison.Ordinal);
        Assert.Single(v.Lines("gear: academy oil: recovery=use-after-busy: "));
    }

    [Fact]
    public void A_craft_that_makes_nothing_is_named_and_the_journey_goes_on_with_the_training_dirk()
    {
        var v = new Visit(Policies.Swordsman()) { MakesNothing = OilCraft.Dirk.Target };
        v.Play();

        Assert.True(v.Status == ScenarioStatus.Succeeded, v.Log);
        Assert.Contains("no Academy Dirk in the pack 5 s after the use", v.Lines("gear: academy oil: check after: ")[0], StringComparison.Ordinal);
        Assert.Contains("TODO(m6-academy-oil-failed)", v.Lines("gear: academy oil: check after: ")[0], StringComparison.Ordinal);
        Assert.Equal([v.Dirk, v.Wand], v.Crafts); // once each
        Assert.Contains("Academy Wand", v.Hands.Held, StringComparison.Ordinal);
        Assert.Contains("Training Dirk", v.Hands.Held, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_chest_gives_the_war_mage_the_robe_her_boots_wait_for_the_leather_and_her_oils_for_a_town_trip()
    {
        var v = new Visit(Policies.Climber());
        var run = v.Play();

        Assert.True(v.Status == ScenarioStatus.Succeeded, v.Log);
        Assert.Contains("worn=3/4 blocked=1 form=robe ", run.VerdictFields(), StringComparison.Ordinal); // the robe covers the feet, so the sollerets are left by name
        Assert.True(v.World.Wears(RobeGuid));
        Assert.Equal([Coat], v.World.Sent(FakeSendKind.DropItem));
        Assert.Empty(v.Crafts);
        Assert.Contains("Training Wand", v.Hands.Held, StringComparison.Ordinal);
    }
}
