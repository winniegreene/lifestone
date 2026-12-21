using DatReaderWriter.Enums;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>Cassius' Ring of Fire (1785) against the dats (M4 P5b J7): what the SpellTable says, the components cast and the Diamond Scarabs the mage must earn.</summary>
[Trait("Tier", "Exhaustive")]
public sealed class J7RingOfFireDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void Ring_of_Fire_1785_is_a_War_Magic_projectile_of_power_200_the_profile_line_matches_and_the_mage_earns_the_Diamond_Scarabs_M4_P5b_J7()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var ring = spells[1785];
        output.WriteLine($"{ring.Name}: school {ring.School}, power {ring.Power}, type {ring.MetaSpellType}, base mana {ring.BaseMana}, base formula {string.Join(",", ring.Formula)}");
        Assert.Equal(("Cassius' Ring of Fire", MagicSchool.WarMagic, 200u, SpellType.Projectile), (ring.Name, ring.School, ring.Power, ring.MetaSpellType));

        var line = ArenaProfile.ExtraNamed("Cassius' Ring of Fire")!;
        Assert.Equal((ring.Name, ring.Power, ring.School), (line.Spells.Single().Name, line.Spells.Single().Power, line.School));

        var ground = Lifestone.Client.Session.Grounds.GroundCatalog.Get(Lifestone.Client.Session.Scenarios.FightOptions.DefaultGround);
        Assert.NotNull(ground.Supplies.StockOf(7299));
        var formula = GearKit.FociFormulaCounts(ring.Formula);
        Assert.Equal(2, formula[110]);
        var burns = GearKit.CastBurns(ground, spells, heroRing: true).Where(b => b.SpellId == 1785).ToList();
        var required = new HashSet<uint>();
        foreach (var (id, count) in formula)
        {
            Assert.True(ComponentWeenies.TryGetByComponent(id, out var weenie), $"component {id}");
            Assert.Contains(burns, b => b.ComponentId == id && b.Wcid == weenie.Wcid && b.PerCast == count);
            required.Add(weenie.Wcid);
        }

        // The profile requires Diamond Scarabs but its starter kit grants zero. The mage earns them in play.
        Assert.True(required.Remove(7299));
        foreach (var account in new[] { "test", "someone-else" })
        {
            var held = GearKit.Build(spells, account, heroRing: true, ground: ground).Items.Where(i => i.Kind == GearKind.Component).Select(i => i.Wcid).ToHashSet();
            Assert.DoesNotContain(7299u, held);
            Assert.Subset(held, required);
        }
    }
}
