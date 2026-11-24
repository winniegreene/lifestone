using Lifestone.Data.Appearance;

namespace Lifestone.Data.CharacterCreation;

/// <summary>
/// The appearance ids a set of CharGen choices gives, as the barber's FinishBarber sends them (retail's <c>CharAppearanceData</c>, filled by
/// <see cref="CharGenAppearanceIds.GenerateBaseAppearanceData"/>). 0 is the null id.
/// </summary>
/// <param name="BasePalette">The sex's base palette.</param>
/// <param name="HeadObject">The hair style's anim-part change #0 part (null for the Gear Knights).</param>
/// <param name="EyesTexture">The eye strip's chosen texture change, new texture.</param>
/// <param name="DefaultEyesTexture">The same change, old texture.</param>
/// <param name="NoseTexture">The nose strip's chosen texture change, new texture.</param>
/// <param name="DefaultNoseTexture">The same change, old texture.</param>
/// <param name="MouthTexture">The mouth strip's chosen texture change, new texture.</param>
/// <param name="DefaultMouthTexture">The same change, old texture.</param>
/// <param name="SkinPalette">The skin PalSet's palette at the skin shade.</param>
/// <param name="HairPalette">The hair colour's PalSet's palette at the hair shade.</param>
/// <param name="EyesPalette">The eye colour's palette.</param>
public readonly record struct CharAppearanceIds(
    uint BasePalette,
    uint HeadObject,
    uint EyesTexture,
    uint DefaultEyesTexture,
    uint NoseTexture,
    uint DefaultNoseTexture,
    uint MouthTexture,
    uint DefaultMouthTexture,
    uint SkinPalette,
    uint HairPalette,
    uint EyesPalette);

/// <summary>
/// Retail's <c>ACCharGenData</c> appearance lookups, both ways, over one sex's CharGen lists: the ids a look gives
/// (<c>GenerateBaseAppearanceData</c>, 11.6096 0x005C38B0) and the indices and shades a server's ids come back to (<c>GetHairIndexFromID</c> 0x005C3DB0,
/// <c>GetEyeStripIndexFromID</c> 0x005C3EE0, <c>GetNoseStripIndexFromID</c> 0x005C4050, <c>GetMouthStripIndexFromID</c> 0x005C4170, <c>GetSkinShadeFromID</c>
/// 0x005C4290, <c>GetHairColorFromID</c> 0x005C4380, <c>GetEyeColorFromID</c> 0x005C44E0). The barber window uses them (docs/retail-ui.md section 23.22).
/// </summary>
/// <remarks>
/// <para>
/// A PalSet is read through a function that gives its palettes in order, or null when the set does not exist. A list entry with no k-th change is skipped (no
/// match) and named in <c>skipped</c>; retail reads through the null change there and crashes.
/// </para>
/// <para>
/// <b>Round trip.</b> A skin or hair shade comes back as (k + 1) / n for palette k of n, which <see cref="PaletteId"/> maps back to k. A skin palette outside the set
/// comes back as (n + 1) / n, above 1, which maps to the null id, as in retail.
/// </para>
/// </remarks>
public static class CharGenAppearanceIds
{
    /// <summary><c>BALD_TEXTURE_57</c> (read in the user's 11.6096 exe at 0x0081C8D0): the head texture of a bald hair style.</summary>
    public const uint BaldTexture = 0x050010B7;

    /// <summary>
    /// <c>UNDEAD_MALE_SKELETON_SETUP_1</c>, the global <c>GenerateBaseAppearanceData</c> (11.6096 0x005C38B0) compares a hair style's alternate Setup with
    /// (11.4186 decompile line 45842); its value is <see cref="BarberSetups.UndeadMaleSkeleton"/>.
    /// </summary>
    public const uint UndeadMaleSkeletonSetup = BarberSetups.UndeadMaleSkeleton;

    /// <summary><c>UNDEAD_FEMALE_SKELETON_SETUP_1</c>, read the same way (decompile line 45844); its value is <see cref="BarberSetups.UndeadFemaleSkeleton"/>.</summary>
    public const uint UndeadFemaleSkeletonSetup = BarberSetups.UndeadFemaleSkeleton;

    /// <summary>The Gear Knights, whose head object the barber never sends.</summary>
    public const uint GearKnightHeritage = BarberSetups.GearKnight;

    /// <summary>
    /// <c>PalSet::GetPaletteID</c> (11.6096 0x005AD620) over a set's palettes: palette ⌊(n - 0.000001) · shade⌋, or the null id for an empty set or a shade outside
    /// 0 to 1 (as <c>PaletteSets.GetPaletteId</c>).
    /// </summary>
    public static uint PaletteId(IReadOnlyList<uint> palettes, double shade)
    {
        ArgumentNullException.ThrowIfNull(palettes);
        var n = palettes.Count;
        return n == 0 || !(shade >= 0.0 && shade <= 1.0) ? 0 : palettes[(int)(ulong)((n - 0.000001) * shade)];
    }

    /// <summary>
    /// <c>ACCharGenData::GenerateBaseAppearanceData</c>: the ids <paramref name="look"/> gives. False when the look's hair style, eye strip, nose, mouth or hair colour is
    /// outside its list (retail would read past it) or the skin or hair PalSet does not exist (retail returns false there, and the barber sends nothing).
    /// </summary>
    /// <param name="sex">The look's sex.</param>
    /// <param name="heritage">The heritage (the Gear Knights send no head object).</param>
    /// <param name="look">The choices.</param>
    /// <param name="palSetPalettes">A PalSet's palettes in order, or null when it does not exist.</param>
    /// <param name="ids">The ids, when true.</param>
    public static bool GenerateBaseAppearanceData(CharGenGender sex, uint heritage, in CharGenLook look, Func<uint, IReadOnlyList<uint>?> palSetPalettes, out CharAppearanceIds ids)
    {
        ArgumentNullException.ThrowIfNull(sex);
        ArgumentNullException.ThrowIfNull(palSetPalettes);
        ids = default;
        if (!In(sex.HairStyles, look.HairStyle) || !In(sex.EyeStrips, look.EyeStrip) || !In(sex.NoseStrips, look.NoseStrip) || !In(sex.MouthStrips, look.MouthStrip)
            || !In(sex.HairColors, look.HairColor) || !In(sex.EyeColors, look.EyeColor))
        {
            return false;
        }

        var style = sex.HairStyles[look.HairStyle];
        var head = style.ObjDesc.AnimPartChanges.Count > 0 && heritage != GearKnightHeritage ? style.ObjDesc.AnimPartChanges[0].PartId : 0u;
        var second = style.AlternateSetup is UndeadMaleSkeletonSetup or UndeadFemaleSkeletonSetup;
        var eyeStrip = sex.EyeStrips[look.EyeStrip];
        var (eyes, defaultEyes) = Texture(style.Bald ? eyeStrip.BaldObjDesc : eyeStrip.ObjDesc, second);
        var (nose, defaultNose) = Texture(sex.NoseStrips[look.NoseStrip].ObjDesc, second);
        var (mouth, defaultMouth) = Texture(sex.MouthStrips[look.MouthStrip].ObjDesc, second);
        if (palSetPalettes(sex.SkinPalSetId) is not { } skin || palSetPalettes(sex.HairColors[look.HairColor]) is not { } hair)
        {
            return false;
        }

        ids = new CharAppearanceIds(
            sex.BasePaletteId, head, eyes, defaultEyes, nose, defaultNose, mouth, defaultMouth,
            PaletteId(skin, look.SkinShade), PaletteId(hair, look.HairShade), sex.EyeColors[look.EyeColor]);
        return true;
    }

    /// <summary>
    /// <c>ACCharGenData::GetHairIndexFromID</c>: the first hair style whose anim-part change #0 is <paramref name="headObject"/> and whose bald flag is
    /// <paramref name="bald"/>; 0 for the null id or no match. A style with no anim-part change is skipped.
    /// </summary>
    public static int HairIndexFromId(CharGenGender sex, uint headObject, bool bald, ICollection<string>? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(sex);
        if (headObject == 0)
        {
            return 0;
        }

        for (var i = 0; i < sex.HairStyles.Count; i++)
        {
            var style = sex.HairStyles[i];
            if (style.ObjDesc.AnimPartChanges.Count == 0)
            {
                skipped?.Add($"hair style {i} has no anim-part change #0");
                continue;
            }

            if (style.ObjDesc.AnimPartChanges[0].PartId == headObject && style.Bald == bald)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// <c>ACCharGenData::GetEyeStripIndexFromID</c>: the first eye strip whose texture change #k (k = 1 with <paramref name="useAlternateTexture"/>, else 0) of its
    /// bald or normal desc has <paramref name="texture"/> as its new texture; 0 for the null id or no match.
    /// </summary>
    public static int EyeStripIndexFromId(CharGenGender sex, uint texture, bool useAlternateTexture, bool bald, ICollection<string>? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(sex);
        return StripIndex(sex.EyeStrips.Select(e => bald ? e.BaldObjDesc : e.ObjDesc).ToArray(), texture, useAlternateTexture, "eye strip", skipped);
    }

    /// <summary><c>ACCharGenData::GetNoseStripIndexFromID</c>: as <see cref="EyeStripIndexFromId"/> over the nose strips.</summary>
    public static int NoseStripIndexFromId(CharGenGender sex, uint texture, bool useAlternateTexture, ICollection<string>? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(sex);
        return StripIndex(sex.NoseStrips.Select(static n => n.ObjDesc).ToArray(), texture, useAlternateTexture, "nose strip", skipped);
    }

    /// <summary><c>ACCharGenData::GetMouthStripIndexFromID</c>: as <see cref="EyeStripIndexFromId"/> over the mouth strips.</summary>
    public static int MouthStripIndexFromId(CharGenGender sex, uint texture, bool useAlternateTexture, ICollection<string>? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(sex);
        return StripIndex(sex.MouthStrips.Select(static m => m.ObjDesc).ToArray(), texture, useAlternateTexture, "mouth strip", skipped);
    }

    /// <summary>
    /// <c>ACCharGenData::GetSkinShadeFromID</c>: (k + 1) / n for palette k of the sex's n skin palettes; (n + 1) / n when <paramref name="palette"/> is not among them;
    /// 0 for the null id or a skin PalSet that does not exist.
    /// </summary>
    public static double SkinShadeFromId(CharGenGender sex, uint palette, Func<uint, IReadOnlyList<uint>?> palSetPalettes)
    {
        ArgumentNullException.ThrowIfNull(sex);
        ArgumentNullException.ThrowIfNull(palSetPalettes);
        if (palette == 0 || palSetPalettes(sex.SkinPalSetId) is not { Count: > 0 } palettes)
        {
            return 0.0;
        }

        var k = 0;
        while (k < palettes.Count && palettes[k] != palette)
        {
            k++;
        }

        return (k + 1) / (double)palettes.Count;
    }

    /// <summary>
    /// <c>ACCharGenData::GetHairColorFromID</c>: the first hair colour whose PalSet holds <paramref name="palette"/> as its palette k of n, with shade (k + 1) / n; colour 0
    /// and shade 0 for the null id or no match.
    /// </summary>
    public static (int Color, double Shade) HairColorFromId(CharGenGender sex, uint palette, Func<uint, IReadOnlyList<uint>?> palSetPalettes)
    {
        ArgumentNullException.ThrowIfNull(sex);
        ArgumentNullException.ThrowIfNull(palSetPalettes);
        if (palette == 0)
        {
            return (0, 0.0);
        }

        for (var color = 0; color < sex.HairColors.Count; color++)
        {
            if (palSetPalettes(sex.HairColors[color]) is not { } palettes)
            {
                continue;
            }

            for (var k = 0; k < palettes.Count; k++)
            {
                if (palettes[k] == palette)
                {
                    return (color, (k + 1) / (double)palettes.Count);
                }
            }
        }

        return (0, 0.0);
    }

    /// <summary><c>ACCharGenData::GetEyeColorFromID</c>: the index of <paramref name="palette"/> among the sex's eye colours; 0 for the null id or no match.</summary>
    public static int EyeColorFromId(CharGenGender sex, uint palette)
    {
        ArgumentNullException.ThrowIfNull(sex);
        if (palette == 0)
        {
            return 0;
        }

        for (var i = 0; i < sex.EyeColors.Count; i++)
        {
            if (sex.EyeColors[i] == palette)
            {
                return i;
            }
        }

        return 0;
    }

    private static int StripIndex(IReadOnlyList<CharGenObjDesc> descs, uint texture, bool useAlternateTexture, string what, ICollection<string>? skipped)
    {
        if (texture == 0)
        {
            return 0;
        }

        var k = useAlternateTexture ? 1 : 0;
        for (var i = 0; i < descs.Count; i++)
        {
            var changes = descs[i].TextureChanges;
            if (changes.Count <= k)
            {
                skipped?.Add($"{what} {i} has no texture change #{k}");
                continue;
            }

            if (changes[k].NewTexture == texture)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>Change #1 when <paramref name="second"/> and it exists, else #0, as (new, old); (0, 0) when the desc has none.</summary>
    private static (uint New, uint Old) Texture(CharGenObjDesc desc, bool second)
    {
        var changes = desc.TextureChanges;
        if (second && changes.Count > 1)
        {
            return (changes[1].NewTexture, changes[1].OldTexture);
        }

        return changes.Count > 0 ? (changes[0].NewTexture, changes[0].OldTexture) : (0u, 0u);
    }

    private static bool In<T>(IReadOnlyList<T> list, int index) => index >= 0 && index < list.Count;
}
