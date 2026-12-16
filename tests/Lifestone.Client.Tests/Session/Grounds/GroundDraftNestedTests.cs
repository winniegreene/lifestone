using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// Generators that other generators make (docs/dungeon-maps.md, "Nested generators"): where ACE puts what a profile row makes (<see cref="GroundDraft.SpawnAt"/>, <c>GeneratorProfile.Spawn</c> @95ef426d), and the
/// draft's slots for them on the pinned world SQL. The figures are read-only SELECTs of ace_world: weenie_properties_generator, weenie_properties_float type 41, weenie_properties_int type 81, weenie_properties_bool type 19.
/// </summary>
public sealed class GroundDraftNestedTests(ITestOutputHelper output)
{
    private static readonly string[] Columns = ["where_Create", "obj_Cell_Id", "origin_X", "origin_Y", "origin_Z", "angles_X", "angles_Y", "angles_Z", "angles_W"];

    private static readonly Quaternion QuarterTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);

    private static SqlRow Row(long where, long cell, Vector3 origin, Quaternion turn)
    {
        var table = new SqlTable("weenie_properties_generator", Columns);
        object?[] values = [where, cell, (double)origin.X, (double)origin.Y, (double)origin.Z, (double)turn.X, (double)turn.Y, (double)turn.Z, (double)turn.W];
        table.Rows.Add(values);
        return table.View().Single();
    }

    /// <summary>
    /// ACE's spawn places, one row each: a Specific row with its own cell stands there whatever the generator does; one with a cell of another landblock fails (<c>VerifyLandblock</c>); one with none stands at the
    /// generator's point plus its origin turned by the generator (<c>use_generator_rotation_offset</c>, on in the bundled shard); a Scatter row is round the generator's point, offset by its origin unturned when it names no cell; any other at the generator.
    /// </summary>
    [Fact]
    public void Each_kind_of_profile_row_puts_what_it_makes_where_ace_does()
    {
        var at = new Vector3(100f, 50f, -6f);
        const uint cell = 0x009F0107;
        var own = GroundDraft.SpawnAt(Row(4, 0x009F0118, new(110f, -70f, -54f), Quaternion.Identity), cell, at, QuarterTurn, relative: false, landblock: 0x009F)!.Value;
        Assert.Equal((0x009F0118u, new Vector3(110f, -70f, -54f), false, true), (own.Cell, own.Point, own.Scattered, own.Absolute));

        Assert.Null(GroundDraft.SpawnAt(Row(4, 0x00A00118, Vector3.Zero, Quaternion.Identity), cell, at, QuarterTurn, relative: false, landblock: 0x009F));

        var offset = GroundDraft.SpawnAt(Row(4, 0, new(0f, 2f, 0f), Quaternion.Identity), cell, at, QuarterTurn, relative: false, landblock: 0x009F)!.Value;
        Assert.Equal((cell, false, false), (offset.Cell, offset.Scattered, offset.Absolute));
        Assert.True(Vector3.Distance(new Vector3(98f, 50f, -6f), offset.Point) < 1e-4f, $"{offset.Point}"); // (0, 2, 0) turned a quarter about z is (-2, 0, 0)
        Assert.Equal(Quaternion.Identity, offset.Turn);

        var turned = GroundDraft.SpawnAt(Row(4, 0, Vector3.Zero, QuarterTurn), cell, at, QuarterTurn, relative: true, landblock: 0x009F)!.Value;
        Assert.True(MathF.Abs(Quaternion.Dot(QuarterTurn * QuarterTurn, turned.Turn)) > 0.9999f, $"{turned.Turn}"); // a Relative generator adds its own turn

        var scatter = GroundDraft.SpawnAt(Row(2, 0, new(5f, 5f, 0f), Quaternion.Identity), cell, at, QuarterTurn, relative: false, landblock: 0x009F)!.Value;
        Assert.Equal((cell, at + new Vector3(5f, 5f, 0f), true, false), (scatter.Cell, scatter.Point, scatter.Scattered, scatter.Absolute)); // Spawn_Scatter offsets by the origin unturned

        var scatterOwnCell = GroundDraft.SpawnAt(Row(2, 0x009F0118, new(5f, 5f, 0f), Quaternion.Identity), cell, at, QuarterTurn, relative: false, landblock: 0x009F)!.Value;
        Assert.Equal((cell, at, true, false), (scatterOwnCell.Cell, scatterOwnCell.Point, scatterOwnCell.Scattered, scatterOwnCell.Absolute)); // and throws out a row's own cell and point

        var onTop = GroundDraft.SpawnAt(Row(1, 0, new(5f, 5f, 0f), Quaternion.Identity), cell, at, QuarterTurn, relative: false, landblock: 0x009F)!.Value;
        Assert.Equal((cell, at, false, false), (onTop.Cell, onTop.Point, onTop.Scattered, onTop.Absolute));
    }

    /// <summary>
    /// The Trials' generator 36647 (guid 0x7009F0AA in 0x009F0107) makes generator 36650 twice by Scatter rows 16423 and 16424. 36650 regenerates every 60 s (PropertyFloat 41), keeps 3 at once (PropertyInt 81),
    /// and its rows 16688 and 16689 make the Virindi Desecrator 30447 and the Virindi Consul 23489 with delay 180: each copy is a generator of its own with those two slots, scattered as their maker is. Generator
    /// 87450 (guid 0x7009F0F8) makes 36652 by Specific row 26771 at 0x009F0118 (110, -70, -54); 36652 (300 s, cap 1) makes Lord Kresovus 36689 by Specific row 16690 at (110, -70, -53.99), delay 1. He is not
    /// attackable (PropertyBool 19 false) and stays a slot, as every such creature does (docs/dungeon-maps.md, maps-attackable).
    /// </summary>
    [RequiresWorldSqlDumpFact]
    public void A_nested_generator_that_regenerates_is_a_generator_of_its_own_with_its_creatures()
    {
        var world = Draft(0x009F);
        var nested = world.Generators.Where(g => g.Guid >= GroundDraft.NestedGuidBase && g.Wcid == 36650).ToArray();
        Assert.Equal(2, nested.Length);
        Assert.All(nested, g => Assert.Equal((0x009F0107u, (double?)60, (double?)180, (int?)3), (g.Cell, g.TickSeconds, g.DelaySeconds, g.MaxCreate)));
        foreach (var g in nested)
        {
            Assert.Equal([23489u, 30447u], world.Slots.Where(s => s.Generator == g.Guid).Select(s => s.Wcid).Order().ToArray());
            Assert.All(world.Slots.Where(s => s.Generator == g.Guid), s => Assert.Equal((double?)180, s.DelaySeconds));
        }

        var lord = Assert.Single(world.Slots, s => s.Wcid == 36689);
        var keeper = Assert.Single(world.Generators, g => g.Guid == lord.Generator);
        Assert.Equal((36652u, (double?)300, (int?)1), (keeper.Wcid, keeper.TickSeconds, keeper.MaxCreate));
        Assert.Equal((0x009F0118u, (Vector3?)new Vector3(110f, -70f, -53.99f), (double?)1), (lord.Cell, lord.Point, lord.DelaySeconds));
        Assert.Equal(world.Generators.Count, world.Generators.Select(g => g.Guid).Distinct().Count());
    }

    /// <summary>
    /// The Empyrean Facility's wisp controllers (70115 and its fifteen like it, under the Mana Fields 70119 and 70167) have no RegenerationInterval, and ACE spawns nothing for such a generator until it is
    /// activated (WorldObject_Tick.InitializeHeartbeats, WorldObject_Generators.StartGenerator): the draft names each and keeps no Shivering Crystalline Wisp 42670.
    /// </summary>
    [RequiresWorldSqlDumpFact]
    public void A_nested_generator_with_no_regeneration_is_named_and_left_out()
    {
        var world = Draft(0x8904);
        var idle = world.Notes.Where(n => n.Contains("TODO(ground-draft-nested-idle)", StringComparison.Ordinal)).ToArray();
        output.WriteLine(string.Join("\n", idle));
        Assert.Equal(48, idle.Length); // 48 profile rows of 12 placed generators in 0x8904 make a generator with no RegenerationInterval (a read-only SELECT of ace_world on 2026-11-30)
        Assert.Contains(idle, n => n.Contains("70119 > 70115", StringComparison.Ordinal));
        Assert.DoesNotContain(world.Slots, s => s.Wcid == 42670);
    }

    /// <summary>
    /// The Eastern Catacombs' Upper Generator 87292 (30 placed in 0x00D3) keeps 1 at once (PropertyInt 81) and picks one of its three generator rows at random (Probability 0.5, 0.75 and 1): only one of the three
    /// stands, so none is drafted and each is named. Before this rule the three stood together and the map's slots rose from 226 to 2,021.
    /// </summary>
    [RequiresWorldSqlDumpFact]
    public void A_generator_its_maker_picks_at_random_is_named_and_left_out()
    {
        var world = Draft(0x00D3);
        var picks = world.Notes.Where(n => n.Contains("TODO(ground-draft-nested-pick)", StringComparison.Ordinal) && n.Contains("87292 >", StringComparison.Ordinal)).ToArray();
        output.WriteLine(picks.FirstOrDefault());
        Assert.Equal(30 * 3, picks.Length);
        Assert.Contains("is a random pick (Probability 0.5)", picks[0], StringComparison.Ordinal);
        var generatorsMade = world.Generators.Where(g => g.Guid >= GroundDraft.NestedGuidBase).Select(g => g.Wcid).ToHashSet();
        var picked = new HashSet<uint>(world.Notes.Where(n => n.Contains("87292 >", StringComparison.Ordinal)).Select(n => uint.Parse(n.Split(" > ")[1].Split(':')[0], System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Empty(generatorsMade.Intersect(picked));
    }

    private static DraftWorld Draft(ushort landblock)
    {
        using var zip = File.OpenRead(PinnedWorldSql.Zip()!);
        return GroundDraft.World(zip, landblock, arrival: null);
    }
}
