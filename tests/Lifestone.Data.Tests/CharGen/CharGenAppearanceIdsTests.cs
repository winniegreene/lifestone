using Lifestone.Data.Appearance;
using Lifestone.Data.CharacterCreation;
using DrwPalSet = DatReaderWriter.DBObjs.PalSet;

namespace Lifestone.Data.Tests.CharacterCreation;

/// <summary>
/// <see cref="CharGenAppearanceIds"/>: retail's <c>ACCharGenData</c> appearance lookups (11.6096 0x005C38B0 to 0x005C44E0) on a made-up sex, then each list of every
/// heritage and gender of the user's dats through the ids and back.
/// </summary>
public sealed class CharGenAppearanceIdsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint SkinSet = 0x0F000001, HairSetA = 0x0F000002, HairSetB = 0x0F000003;

    private static readonly Dictionary<uint, IReadOnlyList<uint>> Sets = new()
    {
        [SkinSet] = [0x04000101, 0x04000102, 0x04000103, 0x04000104],
        [HairSetA] = [0x04000201, 0x04000202],
        [HairSetB] = [0x04000301, 0x04000302, 0x04000303],
    };

    private static IReadOnlyList<uint>? Palettes(uint set) => Sets.TryGetValue(set, out var p) ? p : null;

    private static CharGenObjDesc Desc(uint[] parts, params (uint Old, uint New)[] textures) =>
        new(0, [], [.. textures.Select(static t => new CharGenTextureChange(16, t.Old, t.New))], [.. parts.Select(static p => new CharGenAnimPartChange(16, p))]);

    /// <summary>Styles: 0 plain, 1 bald on the same head object, 2 a skeleton style, 3 no anim-part change. Eye strip 1 has only change #0.</summary>
    private static CharGenGender Sex() => new(
        1, "Test", 100, 0x02000001, 0, 0, 0x0400007E, SkinSet, 0, 0, 0, CharGenObjDesc.Empty,
        [HairSetA, HairSetB],
        [
            new CharGenHairStyle(0, false, 0, Desc([0x01000010], (0x05000001, 0x05000011))),
            new CharGenHairStyle(0, true, 0, Desc([0x01000010], (0x05000001, CharGenAppearanceIds.BaldTexture))),
            new CharGenHairStyle(0, false, CharGenAppearanceIds.UndeadMaleSkeletonSetup, Desc([0x01000020], (0x05000002, 0x05000022))),
            new CharGenHairStyle(0, false, 0, Desc([], (0x05000003, 0x05000033))),
        ],
        [0x04000401, 0x04000402, 0x04000403],
        [
            new CharGenEyeStrip(0, 0, Desc([], (0x05000100, 0x05000101), (0x05000110, 0x05000111)), Desc([], (0x05000100, 0x05000181), (0x05000110, 0x05000191))),
            new CharGenEyeStrip(0, 0, Desc([], (0x05000100, 0x05000102)), Desc([], (0x05000100, 0x05000182))),
        ],
        [new CharGenFaceStrip(0, Desc([], (0x05000200, 0x05000201), (0x05000210, 0x05000211))), new CharGenFaceStrip(0, Desc([], (0x05000200, 0x05000202)))],
        [new CharGenFaceStrip(0, Desc([], (0x05000300, 0x05000301))), new CharGenFaceStrip(0, Desc([], (0x05000300, 0x05000302), (0x05000310, 0x05000312)))],
        [], [], [], [], []);

    private static CharGenLook Look(int hair = 0, int eyes = 0, int nose = 0, int mouth = 0, int hairColor = 0, double hairShade = 0.5, int eyeColor = 0, double skinShade = 0.5) =>
        new(1, 1, hair, hairColor, hairShade, eyes, eyeColor, nose, mouth, skinShade, GearChoice.None, GearChoice.None, GearChoice.None, GearChoice.None);

    [Fact]
    public void The_ids_take_change_0_and_the_palettes_by_shade()
    {
        Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 1, Look(hairColor: 1, hairShade: 1.0, eyeColor: 2, skinShade: 0.25), Palettes, out var ids));
        Assert.Equal(new CharAppearanceIds(0x0400007E, 0x01000010, 0x05000101, 0x05000100, 0x05000201, 0x05000200, 0x05000301, 0x05000300, 0x04000101, 0x04000303, 0x04000403), ids);
    }

    [Fact]
    public void A_bald_style_takes_the_bald_eyes_and_a_gear_knight_sends_no_head_object()
    {
        Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 1, Look(hair: 1), Palettes, out var bald));
        Assert.Equal((0x05000181u, 0x05000100u), (bald.EyesTexture, bald.DefaultEyesTexture));
        Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), CharGenAppearanceIds.GearKnightHeritage, Look(), Palettes, out var gear));
        Assert.Equal(0u, gear.HeadObject);
        Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 1, Look(hair: 3), Palettes, out var noPart));
        Assert.Equal(0u, noPart.HeadObject); // no anim-part change #0: the head object stays null
    }

    [Fact]
    public void A_skeleton_style_takes_change_1_and_falls_back_to_change_0_where_there_is_none()
    {
        Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 11, Look(hair: 2, eyes: 0, nose: 0, mouth: 0), Palettes, out var skeleton));
        Assert.Equal((0x05000111u, 0x05000110u, 0x05000211u, 0x05000301u), (skeleton.EyesTexture, skeleton.DefaultEyesTexture, skeleton.NoseTexture, skeleton.MouthTexture));
        Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 11, Look(hair: 2, eyes: 1, nose: 1, mouth: 1), Palettes, out var fallback));
        Assert.Equal((0x05000102u, 0x05000202u, 0x05000312u), (fallback.EyesTexture, fallback.NoseTexture, fallback.MouthTexture));
    }

    [Fact]
    public void A_missing_pal_set_or_an_index_outside_its_list_gives_nothing()
    {
        Assert.False(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 1, Look(), static _ => null, out _));
        Assert.False(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 1, Look(hair: 4), Palettes, out _));
        Assert.False(CharGenAppearanceIds.GenerateBaseAppearanceData(Sex(), 1, Look(hairColor: -1), Palettes, out _));
    }

    [Fact]
    public void The_hair_lookup_needs_change_0_and_the_bald_flag()
    {
        var skipped = new List<string>();
        Assert.Equal(0, CharGenAppearanceIds.HairIndexFromId(Sex(), 0x01000010, bald: false, skipped));
        Assert.Equal(1, CharGenAppearanceIds.HairIndexFromId(Sex(), 0x01000010, bald: true, skipped));
        Assert.Equal(2, CharGenAppearanceIds.HairIndexFromId(Sex(), 0x01000020, bald: false, skipped));
        Assert.Equal(0, CharGenAppearanceIds.HairIndexFromId(Sex(), 0x01000020, bald: true, skipped)); // a bald mismatch is no match
        Assert.Equal(0, CharGenAppearanceIds.HairIndexFromId(Sex(), 0x01009999, bald: false, skipped)); // a miss: 0, after skipping the style with no change
        Assert.Equal("hair style 3 has no anim-part change #0", Assert.Single(skipped.Distinct()));
        Assert.Equal(0, CharGenAppearanceIds.HairIndexFromId(Sex(), 0, bald: false)); // the null id
    }

    [Fact]
    public void The_strip_lookups_take_change_k_and_skip_a_strip_without_it()
    {
        var skipped = new List<string>();
        Assert.Equal(1, CharGenAppearanceIds.EyeStripIndexFromId(Sex(), 0x05000102, useAlternateTexture: false, bald: false));
        Assert.Equal(1, CharGenAppearanceIds.EyeStripIndexFromId(Sex(), 0x05000182, useAlternateTexture: false, bald: true));
        Assert.Equal(0, CharGenAppearanceIds.EyeStripIndexFromId(Sex(), 0x05000111, useAlternateTexture: true, bald: false, skipped));
        Assert.Equal(0, CharGenAppearanceIds.EyeStripIndexFromId(Sex(), 0x05000102, useAlternateTexture: true, bald: false, skipped)); // strip 1 has no change #1: skipped, no throw
        Assert.Equal(["eye strip 1 has no texture change #1"], skipped.Distinct());
        Assert.Equal(1, CharGenAppearanceIds.NoseStripIndexFromId(Sex(), 0x05000202, useAlternateTexture: false));
        Assert.Equal(1, CharGenAppearanceIds.MouthStripIndexFromId(Sex(), 0x05000312, useAlternateTexture: true));
        Assert.Equal(0, CharGenAppearanceIds.MouthStripIndexFromId(Sex(), 0, useAlternateTexture: false));
    }

    [Fact]
    public void Shades_come_back_as_k_plus_one_over_n_and_a_skin_miss_as_n_plus_one_over_n()
    {
        Assert.Equal(2 / 4.0, CharGenAppearanceIds.SkinShadeFromId(Sex(), 0x04000102, Palettes));
        Assert.Equal(5 / 4.0, CharGenAppearanceIds.SkinShadeFromId(Sex(), 0x04009999, Palettes));
        Assert.Equal(0u, CharGenAppearanceIds.PaletteId(Sets[SkinSet], 5 / 4.0)); // above 1: the null id, which ACE's ValidateSkinPalette refuses
        Assert.Equal(0.0, CharGenAppearanceIds.SkinShadeFromId(Sex(), 0, Palettes));
        Assert.Equal((1, 2 / 3.0), CharGenAppearanceIds.HairColorFromId(Sex(), 0x04000302, Palettes));
        Assert.Equal((0, 0.0), CharGenAppearanceIds.HairColorFromId(Sex(), 0x04009999, Palettes));
        Assert.Equal(2, CharGenAppearanceIds.EyeColorFromId(Sex(), 0x04000403));
        Assert.Equal(0, CharGenAppearanceIds.EyeColorFromId(Sex(), 0x04009999));
        for (var k = 0; k < 4; k++)
        {
            Assert.Equal(Sets[SkinSet][k], CharGenAppearanceIds.PaletteId(Sets[SkinSet], (k + 1) / 4.0));
        }
    }

    /// <summary>
    /// For every heritage and gender of the user's dats, each list varied alone (the others at their first entry) goes to the ids and back to the same index, colour
    /// and palette. The exceptions are the step-1 facts of cache/ui/build/S20-barber/notes.md: styles that share their change #0 part and bald flag come back as the
    /// first of them (Gear Knight, Lugian, acid Olthoi), and the Gear Knights send no head object.
    /// </summary>
    [RequiresDatsFact]
    public void Every_list_of_the_dats_round_trips_through_the_ids()
    {
        var data = CharGenData.Load(fixture.Dats);
        IReadOnlyList<uint>? Read(uint set) => fixture.Dats.TryGetPortal<DrwPalSet>(set, out var p) ? [.. p.Palettes.Select(static x => (uint)x)] : null;
        var failures = new List<string>();
        foreach (var heritage in data.Heritages)
        {
            foreach (var (gender, sex) in heritage.Genders)
            {
                var name = $"{heritage.Id}/{gender}";
                var skin = Read(sex.SkinPalSetId)!;
                var baseLook = new CharGenLook((int)heritage.Id, (int)gender, 0, 0, 1.0 / Read(sex.HairColors[0])!.Count, 0, 0, 0, 0, 1.0 / skin.Count, GearChoice.None, GearChoice.None, GearChoice.None, GearChoice.None);
                for (var h = 0; h < sex.HairStyles.Count; h++)
                {
                    var look = baseLook with { HairStyle = h };
                    Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(sex, heritage.Id, look, Read, out var ids), name);
                    var headTexture = sex.HairStyles[h].ObjDesc.TextureChanges.Count > 0 ? sex.HairStyles[h].ObjDesc.TextureChanges[0].NewTexture : 0;
                    var back = CharGenAppearanceIds.HairIndexFromId(sex, ids.HeadObject, headTexture == CharGenAppearanceIds.BaldTexture);
                    var first = FirstTwin(sex, h);
                    if (back != (heritage.Id == CharGenAppearanceIds.GearKnightHeritage ? 0 : first))
                    {
                        failures.Add($"{name} hair {h} -> {back}");
                    }
                }

                var second = sex.HairStyles[0].AlternateSetup is CharGenAppearanceIds.UndeadMaleSkeletonSetup or CharGenAppearanceIds.UndeadFemaleSkeletonSetup;
                var bald = sex.HairStyles[0].Bald;
                for (var e = 0; e < sex.EyeStrips.Count; e++)
                {
                    Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(sex, heritage.Id, baseLook with { EyeStrip = e }, Read, out var ids), name);
                    Check(failures, $"{name} eyes {e}", e, CharGenAppearanceIds.EyeStripIndexFromId(sex, ids.EyesTexture, second, bald), sex.EyeStrips.Select(s => bald ? s.BaldObjDesc : s.ObjDesc).ToArray(), second);
                }

                for (var n = 0; n < sex.NoseStrips.Count; n++)
                {
                    Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(sex, heritage.Id, baseLook with { NoseStrip = n }, Read, out var ids), name);
                    Check(failures, $"{name} nose {n}", n, CharGenAppearanceIds.NoseStripIndexFromId(sex, ids.NoseTexture, second), sex.NoseStrips.Select(static s => s.ObjDesc).ToArray(), second);
                }

                for (var m = 0; m < sex.MouthStrips.Count; m++)
                {
                    Assert.True(CharGenAppearanceIds.GenerateBaseAppearanceData(sex, heritage.Id, baseLook with { MouthStrip = m }, Read, out var ids), name);
                    Check(failures, $"{name} mouth {m}", m, CharGenAppearanceIds.MouthStripIndexFromId(sex, ids.MouthTexture, second), sex.MouthStrips.Select(static s => s.ObjDesc).ToArray(), second);
                }

                for (var k = 0; k < skin.Count; k++)
                {
                    var shade = CharGenAppearanceIds.SkinShadeFromId(sex, skin[k], Read);
                    if (CharGenAppearanceIds.PaletteId(skin, shade) != skin[k])
                    {
                        failures.Add($"{name} skin {k}");
                    }
                }

                for (var c = 0; c < sex.HairColors.Count; c++)
                {
                    var set = Read(sex.HairColors[c])!;
                    for (var k = 0; k < set.Count; k++)
                    {
                        var (color, shade) = CharGenAppearanceIds.HairColorFromId(sex, set[k], Read);
                        if (CharGenAppearanceIds.PaletteId(Read(sex.HairColors[color])!, shade) != set[k])
                        {
                            failures.Add($"{name} hair colour {c} palette {k} -> colour {color}");
                        }
                    }
                }

                for (var c = 0; c < sex.EyeColors.Count; c++)
                {
                    if (sex.EyeColors[CharGenAppearanceIds.EyeColorFromId(sex, sex.EyeColors[c])] != sex.EyeColors[c])
                    {
                        failures.Add($"{name} eye colour {c}");
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>The first style with the same change #0 part and bald flag (the one retail's lookup finds).</summary>
    private static int FirstTwin(CharGenGender sex, int h)
    {
        var part = sex.HairStyles[h].ObjDesc.AnimPartChanges[0].PartId;
        for (var i = 0; i < sex.HairStyles.Count; i++)
        {
            if (sex.HairStyles[i].ObjDesc.AnimPartChanges[0].PartId == part && sex.HairStyles[i].Bald == sex.HairStyles[h].Bald)
            {
                return i;
            }
        }

        return h;
    }

    /// <summary>A strip comes back as itself, or as an earlier strip with the same change #k new texture.</summary>
    private static void Check(List<string> failures, string what, int index, int back, CharGenObjDesc[] descs, bool second)
    {
        if (back == index)
        {
            return;
        }

        var k = second && descs[index].TextureChanges.Count > 1 ? 1 : 0;
        if (back > index || descs[back].TextureChanges[k].NewTexture != descs[index].TextureChanges[k].NewTexture)
        {
            failures.Add($"{what} -> {back}");
        }
    }
}
