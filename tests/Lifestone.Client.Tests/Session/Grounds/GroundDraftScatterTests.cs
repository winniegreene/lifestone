using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// Where a profile row with no cell puts its creature, through both of the draft's callers of <see cref="GroundDraft.SpawnAt"/>: a placed generator's rows and a made generator's (docs/dungeon-maps.md, "Generators
/// that make generators"). The figures are read-only SELECTs of ace_world: weenie_properties_generator, landblock_instance and weenie_properties_float type 43 (GeneratorRadius).
/// </summary>
public sealed class GroundDraftScatterTests
{
    /// <summary>
    /// The Black Spear Temple (0x0074): every ruschk slot is a Scatter row of a placed generator, whose GeneratorRadius is 1 m. Each such row's slot stands at its generator's point and is marked scattered up to 1 m; a linked child stands at its own place.
    /// </summary>
    [RequiresWorldSqlDumpFact]
    public void A_placed_generators_scatter_row_stands_at_its_generator_within_its_radius()
    {
        var world = Draft(0x0074);
        var names = world.Creatures.ToDictionary(c => c.Wcid, c => c.Name);
        var ruschk = world.Slots.Where(s => names[s.Wcid].Contains("Ruschk", StringComparison.Ordinal) && s.Guid == 0 && s.Generator < GroundDraft.NestedGuidBase).ToArray();
        Assert.NotEmpty(ruschk);
        var at = world.Generators.ToDictionary(g => g.Guid, g => g.Point);
        Assert.All(ruschk, s => Assert.Equal((at[s.Generator], (float?)1f), (s.Point, s.ScatterRadius)));
    }

    /// <summary>
    /// The placed generator 0x7595135E (wcid 72151, in 0x5951012F at (179.993, -119.913, 0.005), turned 0.17 degrees about z) makes wcid 51895 by Specific row 15665, which names no cell and the origin
    /// (-2, 2, 13.965): ACE puts it at the generator's point plus that origin turned by the generator (<c>GeneratorProfile.Spawn_Specific</c>), exactly, not round the generator.
    /// </summary>
    [RequiresWorldSqlDumpFact]
    public void A_placed_generators_specific_row_with_no_cell_stands_at_its_turned_offset()
    {
        var world = Draft(0x5951);
        var made = world.Slots.Where(s => s.Generator == 0x7595135E && s.Wcid == 51895).ToArray();
        Assert.Contains(made, s => s.Cell == 0x5951012F && s.ScatterRadius is null && s.Point is { } p && Vector3.Distance(new Vector3(177.993f, -117.913f, 13.970f), p) < 0.02f);
    }

    /// <summary>
    /// The Trials' generator 36647 (guid 0x7009F0AA in 0x009F0107 at (100, -2.94833, -53.989), GeneratorRadius 12) makes generator 36650 by Scatter rows 16423 and 16424, and 36650 (GeneratorRadius 10) makes the
    /// Virindi Desecrator 30447 and the Virindi Consul 23489 by Scatter rows 16688 and 16689, none naming a cell or an origin: each stands at 36647's point, scattered up to 12 + 10 m.
    /// </summary>
    [RequiresWorldSqlDumpFact]
    public void A_made_generators_scatter_row_adds_its_radius_to_its_makers()
    {
        var world = Draft(0x009F);
        var made = world.Generators.Where(g => g.Guid >= GroundDraft.NestedGuidBase && g.Wcid == 36650).Select(g => g.Guid).ToHashSet();
        var virindi = world.Slots.Where(s => made.Contains(s.Generator)).ToArray();
        Assert.Equal(4, virindi.Length);
        Assert.All(virindi, s => Assert.Equal(((Vector3?)new Vector3(100f, -2.94833f, -53.989f), (float?)22f), (s.Point, s.ScatterRadius)));
    }

    private static DraftWorld Draft(ushort landblock)
    {
        using var zip = File.OpenRead(PinnedWorldSql.Zip()!);
        return GroundDraft.World(zip, landblock, arrival: null);
    }
}
