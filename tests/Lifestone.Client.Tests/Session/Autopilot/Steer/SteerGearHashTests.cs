using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Autopilot.Steer;

/// <summary>The <c>gear</c> hash the doll picture and the doll sheet share (<see cref="SteerGearHash"/>): the same worn pieces give the same hash in any order, and a piece, its slot or its look changes it.</summary>
public sealed class SteerGearHashTests
{
    private const uint Robe = 0x80000C01;
    private const uint Wand = 0x80000C02;

    private static readonly ModelData Plain = ModelData.Empty;
    private static readonly ModelData Dyed = new(null, [], [], [new AnimPartChange(1, 0x01000A11)]);

    private static GameState State(params (uint Guid, EquipMask Slot, ModelData Model)[] worn)
    {
        var harness = new ReducerHarness(track: false);
        harness.EnterWorld();
        harness.Reducer.OnPlayerDescription(
            harness.Context,
            new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Equipped = [.. worn.Select(w => new EquippedDesc(w.Guid, (uint)w.Slot, 0))] });
        foreach (var (guid, _, model) in worn)
        {
            harness.Reducer.OnCreateObject(harness.Context, ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Piece", model: model), isUpdate: false);
        }

        return harness.State;
    }

    [Fact]
    public void The_same_gear_in_any_order_gives_the_same_hash_and_each_change_gives_another()
    {
        var worn = SteerGearHash.Of(State((Robe, EquipMask.ChestArmor, Plain), (Wand, EquipMask.Held, Plain)));
        Assert.Matches("^[0-9a-f]{16}$", worn);
        Assert.Equal(worn, SteerGearHash.Of(State((Wand, EquipMask.Held, Plain), (Robe, EquipMask.ChestArmor, Plain))));

        string[] others =
        [
            SteerGearHash.Of(State((Robe, EquipMask.ChestArmor, Plain))), // a piece taken off
            SteerGearHash.Of(State((Robe, EquipMask.ChestArmor, Dyed), (Wand, EquipMask.Held, Plain))), // a piece's look
            SteerGearHash.Of(State((Robe, EquipMask.UpperLegArmor, Plain), (Wand, EquipMask.Held, Plain))), // a piece's slot
            SteerGearHash.Of(State()),
        ];
        Assert.DoesNotContain(worn, others);
        Assert.Equal(others.Length, others.Distinct(StringComparer.Ordinal).Count());
    }
}
