using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.Appearance;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// <see cref="BarberRules"/>: the option row, the preview's and Apply's Setups and scripts for every heritage with an option, both genders, checked or not, skeleton or zombie
/// (<c>gmBarberUI::ListenToElementMessage</c>, 11.6096 0x004DFEF0; the constants read in the user's exe), the camera, the places, the texts and the head textures.
/// </summary>
public sealed class BarberRulesTests
{
    public static TheoryData<uint, uint, uint, bool, uint, uint, uint, bool, uint> ApplyRows => new()
    {
        // heritage, gender, state setup, checked -> setup, option1, script, destroy, motion table
        { 11, 1, BarberRules.UndeadMaleSkeleton, false, BarberRules.UndeadMaleSkeleton, 0, BarberRules.UndeadMaleSkeletonScript, true, 0 },
        { 11, 1, BarberRules.UndeadMaleSkeleton, true, BarberRules.UndeadMaleSkeletonNoFlame, 0, 0, true, 0 },
        { 11, 1, BarberRules.UndeadMaleZombie, false, BarberRules.UndeadMaleZombie, 0, BarberRules.UndeadMaleZombieScript, true, 0 },
        { 11, 1, BarberRules.UndeadMaleZombie, true, BarberRules.UndeadMaleZombieNoFlame, 0, 0, true, 0 },
        { 11, 2, BarberRules.UndeadFemaleSkeleton, false, BarberRules.UndeadFemaleSkeleton, 0, BarberRules.UndeadFemaleSkeletonScript, true, 0 },
        { 11, 2, BarberRules.UndeadFemaleSkeleton, true, BarberRules.UndeadFemaleSkeletonNoFlame, 0, 0, true, 0 },
        { 11, 2, BarberRules.UndeadFemaleZombie, false, BarberRules.UndeadFemaleZombie, 0, BarberRules.UndeadFemaleZombieScript, true, 0 },
        { 11, 2, BarberRules.UndeadFemaleZombieNoFlame, true, BarberRules.UndeadFemaleZombieNoFlame, 0, 0, true, 0 }, // a no-flame zombie is still a zombie
        { 5, 1, BarberRules.UmbraenMaleCrown, false, BarberRules.UmbraenMaleCrown, 0, BarberRules.UmbraenMaleCrownScript, true, 0 },
        { 5, 1, BarberRules.UmbraenMaleCrown, true, BarberRules.UmbraenMaleNoCrown, 0, BarberRules.UmbraenMaleNoCrownScript, true, 0 },
        { 5, 2, BarberRules.UmbraenFemaleCrown, false, BarberRules.UmbraenFemaleCrown, 0, BarberRules.UmbraenFemaleCrownScript, true, 0 },
        { 5, 2, BarberRules.UmbraenFemaleCrown, true, BarberRules.UmbraenFemaleNoCrown, 0, BarberRules.UmbraenFemaleNoCrownScript, true, 0 },
        { 10, 1, BarberRules.PenumbraenMaleCrown, false, BarberRules.PenumbraenMaleCrown, 0, BarberRules.PenumbraenMaleCrownScript, true, 0 },
        { 10, 1, BarberRules.PenumbraenMaleCrown, true, BarberRules.PenumbraenMaleNoCrown, 0, 0, true, 0 },
        { 10, 2, BarberRules.PenumbraenFemaleCrown, false, BarberRules.PenumbraenFemaleCrown, 0, BarberRules.PenumbraenFemaleCrownScript, true, 0 },
        { 10, 2, BarberRules.PenumbraenFemaleCrown, true, BarberRules.PenumbraenFemaleNoCrown, 0, 0, true, 0 },
        { 9, 1, 0x02001A16, false, 0x02001A16, 0, 0, false, BarberRules.EmpyreanMaleFloatMotion },
        { 9, 1, 0x02001A16, true, 0x02001A16, 1, 0, false, BarberRules.EmpyreanMaleBoundMotion },
        { 9, 2, 0x02001A10, false, 0x02001A10, 0, 0, false, BarberRules.EmpyreanFemaleFloatMotion },
        { 9, 2, 0x02001A10, true, 0x02001A10, 1, 0, false, BarberRules.EmpyreanFemaleBoundMotion },
        { 1, 1, 0x02000001, false, 0x02000001, 0, 0, false, 0 },
    };

    [Theory]
    [MemberData(nameof(ApplyRows))]
    public void Apply_takes_the_setup_script_and_motion_table_retail_does(uint heritage, uint gender, uint stateSetup, bool isChecked, uint setup, uint option1, uint script, bool destroy, uint motion) =>
        Assert.Equal(new BarberApply(setup, option1, script, destroy, motion), BarberRules.Apply(heritage, gender, stateSetup, isChecked));

    [Fact]
    public void The_option_click_maps_only_the_undead_skeleton_and_zombie_and_the_shadows()
    {
        Assert.Equal(BarberRules.UndeadMaleSkeletonNoFlame, BarberRules.PreviewSetup(11, 1, BarberRules.UndeadMaleSkeleton, true));
        Assert.Equal(BarberRules.UndeadFemaleZombieNoFlame, BarberRules.PreviewSetup(11, 2, BarberRules.UndeadFemaleZombie, true));
        Assert.Equal(BarberRules.UndeadMaleZombie, BarberRules.PreviewSetup(11, 1, BarberRules.UndeadMaleZombie, false));
        Assert.Equal(BarberRules.UmbraenFemaleNoCrown, BarberRules.PreviewSetup(5, 2, BarberRules.UmbraenFemaleCrown, true));
        Assert.Equal(BarberRules.PenumbraenMaleNoCrown, BarberRules.PreviewSetup(10, 1, BarberRules.PenumbraenMaleCrown, true));
        Assert.Equal(0x02001A16u, BarberRules.PreviewSetup(9, 1, 0x02001A16, true)); // an Empyrean's view takes its own Setup
    }

    [Fact]
    public void The_option_row_shows_for_four_heritages_with_its_label_and_checked_state()
    {
        Assert.Equal([5u, 9u, 10u, 11u], Enumerable.Range(1, 13).Select(static h => (uint)h).Where(BarberRules.HasOption).ToArray());
        Assert.Equal([5u, 10u, 11u], Enumerable.Range(1, 13).Select(static h => (uint)h).Where(BarberRules.PinsAlternateSetup).ToArray());
        Assert.Equal("ID_Barber_Empyrean_Earthbound", BarberRules.OptionToken(9));
        Assert.Equal("ID_Barber_Undead_NoFlame", BarberRules.OptionToken(11));
        Assert.Equal("ID_Barber_Shadow_NoCrown", BarberRules.OptionToken(5));
        Assert.Equal("ID_Barber_Shadow_NoCrown", BarberRules.OptionToken(10));
        Assert.Null(BarberRules.OptionToken(1));
        Assert.True(BarberRules.OptionChecked(9, 0, 1));
        Assert.False(BarberRules.OptionChecked(9, 0, 0));
        Assert.True(BarberRules.OptionChecked(11, BarberRules.UndeadMaleZombieNoFlame, 0));
        Assert.False(BarberRules.OptionChecked(11, BarberRules.UndeadMaleZombie, 0));
        Assert.True(BarberRules.OptionChecked(5, BarberRules.UmbraenFemaleNoCrown, 0));
        Assert.True(BarberRules.OptionChecked(10, BarberRules.PenumbraenMaleNoCrown, 0));
        Assert.False(BarberRules.OptionChecked(10, BarberRules.PenumbraenMaleCrown, 0));
    }

    [Fact]
    public void The_camera_places_texts_and_constants_are_retails()
    {
        Assert.Equal(new Vector3(0f, -0.65f, 1.7f), BarberRules.Camera(1));
        Assert.Equal(new Vector3(0f, -0.8f, 1.5f), BarberRules.Camera(6));
        Assert.Equal(new Vector3(0f, -0.8f, 1.5f), BarberRules.Camera(13));
        Assert.Equal((352, 274), BarberRules.ApplyPlace(false));
        Assert.Equal((352, 298), BarberRules.ApplyPlace(true));
        Assert.Equal((232, 274), BarberRules.CancelPlace(false));
        Assert.Equal((232, 298), BarberRules.CancelPlace(true));
        Assert.Equal(("ID_CharGen_GearText_HairButton", "ID_CharGen_GearText_EyesButton", "ID_CharGen_GearText_SkinButton"), BarberRules.SpinnerTokens(6));
        Assert.Equal(("ID_CharGen_OlthoiText_HairButton", "ID_CharGen_OlthoiText_EyesButton", "ID_CharGen_OlthoiText_SkinButton"), BarberRules.SpinnerTokens(12));
        Assert.Equal(88, BarberRules.SkinSpinnerRestrictedY);
        Assert.Equal(3.0, BarberRules.TurnSeconds);
        Assert.True(BarberRules.IsSkeleton(BarberRules.UndeadFemaleSkeletonNoFlame));
        Assert.False(BarberRules.IsSkeleton(BarberRules.UndeadFemaleZombie));
    }

    [Fact]
    public void Head_textures_are_the_styles_change_0_and_none_for_the_gear_knights_and_olthoi()
    {
        var style = new CharGenHairStyle(0, false, 0, new CharGenObjDesc(0, [], [new CharGenTextureChange(16, 0x05000001, 0x05000011)], [new CharGenAnimPartChange(16, 0x01000010)]));
        var sex = new CharGenGender(1, "Test", 100, 0x02000001, 0, 0, 0x0400007E, 0, 0, 0, 0, CharGenObjDesc.Empty, [], [style], [], [], [], [], [], [], [], [], []);
        Assert.Equal((0x05000011u, 0x05000001u), BarberRules.HeadTextures(sex, 1, 0));
        Assert.Equal((0u, 0u), BarberRules.HeadTextures(sex, 6, 0));
        Assert.Equal((0u, 0u), BarberRules.HeadTextures(sex, 12, 0));
        Assert.Equal((0u, 0u), BarberRules.HeadTextures(sex, 13, 0));
        Assert.Equal((0u, 0u), BarberRules.HeadTextures(sex, 1, 1));
    }

    [Fact]
    public void Compose_sends_the_ids_the_head_textures_and_applys_setup()
    {
        var desc = static (uint old, uint now, uint[] parts) => new CharGenObjDesc(0, [], [new CharGenTextureChange(16, old, now)], [.. parts.Select(static p => new CharGenAnimPartChange(16, p))]);
        var sex = new CharGenGender(
            1, "Test", 100, BarberRules.UndeadMaleZombie, 0, 0, 0x0400007E, 0x0F000001, 0, 0, 0, CharGenObjDesc.Empty,
            [0x0F000002],
            [new CharGenHairStyle(0, false, BarberRules.UndeadMaleZombie, desc(0x05000001, 0x05000011, [0x01000010]))],
            [0x04000401],
            [new CharGenEyeStrip(0, 0, desc(0x05000100, 0x05000101, []), desc(0x05000100, 0x05000181, []))],
            [new CharGenFaceStrip(0, desc(0x05000200, 0x05000201, []))],
            [new CharGenFaceStrip(0, desc(0x05000300, 0x05000301, []))],
            [], [], [], [], []);
        IReadOnlyList<uint>? Sets(uint id) => id switch { 0x0F000001 => [0x04000101], 0x0F000002 => [0x04000201], _ => null };
        var look = new CharGenLook(11, 1, 0, 0, 1.0, 0, 0, 0, 0, 1.0, GearChoice.None, GearChoice.None, GearChoice.None, GearChoice.None);
        Assert.True(BarberRules.Compose(sex, 11, look, BarberRules.UndeadMaleZombie, true, Sets, out var ids, out var apply));
        Assert.Equal(
            [0x0400007Eu, 0x01000010, 0x05000011, 0x05000001, 0x05000101, 0x05000100, 0x05000201, 0x05000200, 0x05000301, 0x05000300, 0x04000101, 0x04000201, 0x04000401, BarberRules.UndeadMaleZombieNoFlame, 0, 0],
            ids.ToWords());
        Assert.True(apply.DestroyParticles);
        Assert.False(BarberRules.Compose(sex, 11, look, BarberRules.UndeadMaleZombie, true, static _ => null, out _, out _)); // no PalSets: nothing to send, as retail
    }
}
