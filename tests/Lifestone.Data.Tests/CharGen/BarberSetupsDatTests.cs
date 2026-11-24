using Lifestone.Data.CharacterCreation;

namespace Lifestone.Data.Tests.CharacterCreation;

/// <summary>
/// <see cref="BarberSetups"/>' exe constants pinned to the user's CharGen record where the dats hold them too: the Undead skeleton and zombie Setups as hair-style alternate
/// Setups, the Umbraen and Penumbraen crown Setups as the sexes' Setups, the Empyrean float motion tables as the sexes' motion tables, and the bald texture as every bald
/// style's texture change #0. The no-flame and no-crown Setups are the client's alone (ACE's <c>ValidHeritageSetups</c>), so the dats list none of them.
/// </summary>
public sealed class BarberSetupsDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_exe_constants_match_the_chargen_record()
    {
        var data = CharGenData.Load(fixture.Dats);
        CharGenGender Sex(uint heritage, uint gender) => data.GetHeritage(heritage).Genders[gender];
        uint[] Alternates(uint heritage, uint gender) => [.. Sex(heritage, gender).HairStyles.Select(static s => s.AlternateSetup).Where(static a => a != 0).Distinct()];

        Assert.Subset(Alternates(BarberSetups.Undead, 1).ToHashSet(), new HashSet<uint> { BarberSetups.UndeadMaleSkeleton, BarberSetups.UndeadMaleZombie });
        Assert.Subset(Alternates(BarberSetups.Undead, 2).ToHashSet(), new HashSet<uint> { BarberSetups.UndeadFemaleSkeleton, BarberSetups.UndeadFemaleZombie });
        Assert.Equal((BarberSetups.UmbraenMaleCrown, BarberSetups.UmbraenFemaleCrown), (Sex(BarberSetups.Umbraen, 1).SetupId, Sex(BarberSetups.Umbraen, 2).SetupId));
        Assert.Equal((BarberSetups.PenumbraenMaleCrown, BarberSetups.PenumbraenFemaleCrown), (Sex(BarberSetups.Penumbraen, 1).SetupId, Sex(BarberSetups.Penumbraen, 2).SetupId));
        Assert.Equal(
            (BarberSetups.EmpyreanMaleFloatMotion, BarberSetups.EmpyreanFemaleFloatMotion),
            (Sex(BarberSetups.Empyrean, 1).MotionTableId, Sex(BarberSetups.Empyrean, 2).MotionTableId));

        var listed = data.Heritages.SelectMany(static h => h.Genders.Values).SelectMany(static g => g.HairStyles.Select(static s => s.AlternateSetup).Append(g.SetupId)).ToHashSet();
        foreach (var (heritage, gender) in new[] { (5u, 1u), (5u, 2u), (10u, 1u), (10u, 2u), (11u, 1u), (11u, 2u) })
        {
            var extras = BarberSetups.ExtraSetups(heritage, gender);
            Assert.Equal(heritage == BarberSetups.Undead ? 4 : 2, extras.Count);
            Assert.Equal(heritage == BarberSetups.Undead ? 2 : 1, extras.Count(listed.Contains)); // the flame or crown Setups are listed; their bare twins are the client's alone
        }

        var bald = data.Heritages.SelectMany(static h => h.Genders.Values).SelectMany(static g => g.HairStyles).Where(static s => s.Bald).ToList();
        Assert.NotEmpty(bald);
        Assert.All(bald, static s => Assert.Equal(CharGenAppearanceIds.BaldTexture, s.ObjDesc.TextureChanges[0].NewTexture));
    }
}
