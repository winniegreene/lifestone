using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The Pathwarden station's shed never drops a pinned piece or a kept weenie, worn or in the pack, and its forecast leaves them out of the burden the shed frees (docs/instructions.md section 4, "Pins and keeps"). Over the quest's
/// stand-in ACE (<see cref="QuestRig"/>): the key already held, Thorolf and the chest where the quest file puts them, the chest opening with nothing in it, so each run reaches its shed and every send is recorded. The weenies,
/// coverages and burdens are <c>quests/pathwarden.json</c>'s and the live climber's (<c>ArmourSetTests.FreshInventory</c>); the guids are test arguments.
/// </summary>
public sealed class PathwardenShedPolicyTests
{
    private const uint Thorolf = 0x80000E01;
    private const uint Chest = 0x80000E02;
    private const uint Key = 0x80000E03;
    private const uint Robe = 0x80000E04;
    private const uint Coat = 0x80000A7F;
    private const uint CoatWcid = 13210;
    private const uint CoatCoverage = 0x3C00;
    private const ushort CoatBurden = 600;
    private const uint ClothingType = 0x4;
    private const uint ChestArmour = 0x200;

    private sealed class Chestside
    {
        public Chestside()
        {
            var quest = QuestCatalog.Get("pathwarden");
            var go = quest.Steps.First(s => s.Kind == QuestStepKind.Go);
            var use = quest.Steps.First(s => s.Kind == QuestStepKind.Use);
            Rig.Npc(Thorolf, go.Target!.Name, go.Target.Wcid!.Value, go.Place!.Cell, go.Place.Point!.Value);
            Rig.Npc(Chest, use.Target!.Name, use.Target.Wcid!.Value, use.Place!.Cell, use.Place.Point!.Value);
            Rig.PackItem(Key, use.Item!.Wcid!.Value, use.Item.Name);
            Rig.OnRecipe = (_, _) => Rig.R.UseDone();
            Rig.OnOpen[Chest] = () => Rig.ChestOpens(Chest);
        }

        public QuestRig Rig { get; } = new(level: 5);

        public GameState State => Rig.R.H.State;

        /// <summary>A piece of clothing in her main pack with its coverage and burden; worn at <paramref name="wornAt"/> when given.</summary>
        public void Clothing(uint guid, uint wcid, string name, uint coverage, ushort burden, uint? wornAt = null)
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: ClothingType);
            var header = WeenieHeaderFlags.Container | WeenieHeaderFlags.ValidLocations | WeenieHeaderFlags.Priority | WeenieHeaderFlags.Burden;
            Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Header = header, Name = name, WeenieClassId = wcid, ContainerId = WorldActionRig.Player, ValidLocations = wornAt ?? ChestArmour, Priority = coverage, Burden = burden } }, isUpdate: false);
            Rig.R.Server((p, seq) => AceM3Writers.PutObjInContainer(p, seq, guid, WorldActionRig.Player, 0, 0));
            if (wornAt is { } at)
            {
                Rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)at));
            }
        }

        /// <summary>The Academy Coat in her pack, never on her, as the fresh climber carries it.</summary>
        public void CoatInThePack() => Clothing(Coat, CoatWcid, "Academy Coat", CoatCoverage, CoatBurden);

        /// <summary>The station run to its end; <paramref name="plate"/>: the plate form the quest file keeps off, so the armour form's shed-first runs.</summary>
        public string Run(bool plate)
        {
            var run = new PathwardenRun(Rig.Context(), QuestCatalog.Get("pathwarden")) { ArmourBlock = plate ? ArmourSet.PlateOffBlock : ArmourSet.Block };
            Rig.Run(run);
            return string.Join("\n", Rig.R.H.Log.Lines);
        }

        public IEnumerable<uint> Drops => Rig.R.H.Net.Sends.Where(s => s.Kind == FakeSendKind.DropItem).Select(s => s.Guid);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void Pathwarden_takes_the_optional_charge_only_with_room_in_the_kit(int held, bool take)
    {
        var w = new Chestside();
        const uint charge = 0x80000E12;
        w.Rig.OnOpen[Chest] = () =>
        {
            w.Rig.ChestOpens(Chest, charge);
            w.Rig.ChestItem(charge, 4616, "Great Mana Stone", Chest);
        };
        for (uint i = 0; i < held; i++)
        {
            w.Rig.ValuedItem(0x80000E20 + i, 2435, "Mana Stone", PackRules.ManaStoneType, 500, 50);
        }

        var log = w.Run(plate: false);
        Assert.Contains($"close:{Chest:X8}", w.Rig.Events);
        Assert.True(w.Rig.Events.Contains($"pick-up:{charge:X8}") == take, log);
    }

    public static TheoryData<bool, bool> Forms => new() { { true, true }, { true, false }, { false, true }, { false, false } };

    [Theory]
    [MemberData(nameof(Forms))]
    public void A_pinned_or_kept_Academy_Coat_in_the_pack_is_never_dropped_by_the_shed(bool plate, bool pinned)
    {
        var w = new Chestside();
        w.CoatInThePack();
        if (!plate)
        {
            w.Clothing(Robe, 40439, "Pathwarden Robe", 0x17F00, 200, wornAt: ChestArmour); // the robe form's shed drops what the worn robe covers; a robe of an earlier run is held already
        }

        var reason = pinned ? $"pin 0x{Coat:X8}" : $"keep {CoatWcid} (1) by o1";
        if (pinned)
        {
            Wardrobe.For(w.State).StatePins(new HashSet<uint> { Coat }, 1);
        }
        else
        {
            OrderKeeps.For(w.State).State(new Dictionary<uint, string> { [CoatWcid] = reason }, 1);
        }

        var log = w.Run(plate);

        Assert.DoesNotContain(Coat, w.Drops);
        Assert.True(w.State.Self.Inventory.Pack.Any(e => e.Guid == Coat), log);
        Assert.Contains($"PROBLEM step=shed: Academy Coat (0x{Coat:X8}) is kept by an order ({reason}): held from the drop for room", log, StringComparison.Ordinal);
        if (plate)
        {
            Assert.Contains($"forecast: the shed before the first lift: Academy Coat (in the pack, burden {CoatBurden}, held: {reason}): 0 in all", log, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_Academy_Coat_no_pin_or_keep_names_is_dropped_by_the_shed_as_before(bool plate)
    {
        var w = new Chestside();
        w.CoatInThePack();
        if (!plate)
        {
            w.Clothing(Robe, 40439, "Pathwarden Robe", 0x17F00, 200, wornAt: ChestArmour);
        }

        var log = w.Run(plate);

        Assert.Contains(Coat, w.Drops);
        Assert.DoesNotContain("held from the drop for room", log, StringComparison.Ordinal);
        if (plate)
        {
            Assert.Contains($"forecast: the shed before the first lift: Academy Coat (in the pack, burden {CoatBurden}): {CoatBurden} in all", log, StringComparison.Ordinal);
        }
    }
}
