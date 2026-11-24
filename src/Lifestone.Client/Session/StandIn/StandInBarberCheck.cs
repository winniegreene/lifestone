using Lifestone.Client.Session.Contracts;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// ACE's checks of a FinishBarber, re-expressed over the user's CharGen data for the stand-in (<c>Player.HandleActionFinishBarber</c> and its validators,
/// <c>WorldObjects/Player_Character.cs</c> 404-765; not a port). Every check runs and one failure refuses the whole request (449-482). ACE's rules differ from retail's
/// lookups, and these copy ACE's: the hair style is the first with any anim-part change of the head object, whatever its bald flag (<c>ValidateHairStyle</c>, 646-671).
/// </summary>
public static class StandInBarberCheck
{
    /// <summary>ACE's refusal of <paramref name="requested"/> for a player of <paramref name="heritage"/> and <paramref name="sex"/>, or null when ACE accepts it.</summary>
    /// <param name="heritage">The player's heritage.</param>
    /// <param name="sex">The player's CharGen sex.</param>
    /// <param name="requested">The sixteen words.</param>
    /// <param name="palSetPalettes">A PalSet's palettes, or null when it does not exist.</param>
    public static StandInBarberRefusal? Refusal(uint heritage, CharGenGender sex, BarberIds requested, Func<uint, IReadOnlyList<uint>?> palSetPalettes)
    {
        ArgumentNullException.ThrowIfNull(sex);
        ArgumentNullException.ThrowIfNull(palSetPalettes);
        var failed = new List<string>();
        if (sex.BasePaletteId != requested.BasePalette)
        {
            failed.Add("base palette");
        }

        // ValidateHairStyle (646-671): 0 is accepted for heritages 6, 12 and 13 with no style; otherwise the first style with any anim-part change of the id.
        CharGenHairStyle? style = null;
        var headValid = requested.HeadObject == 0 && BarberSetups.HasBodyStyle(heritage);
        if (!headValid)
        {
            style = sex.HairStyles.FirstOrDefault(s => s.ObjDesc.AnimPartChanges.Any(a => a.PartId == requested.HeadObject));
            headValid = style is not null;
        }

        if (!headValid)
        {
            failed.Add("head object");
        }

        var bald = style?.Bald ?? false;
        Check(failed, "eyes texture", sex.EyeStrips.Any(e => (bald ? e.BaldObjDesc : e.ObjDesc).TextureChanges.Any(t => t.NewTexture == requested.EyesTexture)));
        Check(failed, "default eyes texture", sex.EyeStrips.Any(e => (bald ? e.BaldObjDesc : e.ObjDesc).TextureChanges.Any(t => t.OldTexture == requested.DefaultEyesTexture)));
        Check(failed, "nose texture", sex.NoseStrips.Any(n => n.ObjDesc.TextureChanges.Any(t => t.NewTexture == requested.NoseTexture)));
        Check(failed, "default nose texture", sex.NoseStrips.Any(n => n.ObjDesc.TextureChanges.Any(t => t.OldTexture == requested.DefaultNoseTexture)));
        Check(failed, "mouth texture", sex.MouthStrips.Any(m => m.ObjDesc.TextureChanges.Any(t => t.NewTexture == requested.MouthTexture)));
        Check(failed, "default mouth texture", sex.MouthStrips.Any(m => m.ObjDesc.TextureChanges.Any(t => t.OldTexture == requested.DefaultMouthTexture)));

        // ValidateHairTexture (718-737): 0 is accepted for heritages 6, 12 and 13; a texture with no style is refused; 0 with no style otherwise throws (728).
        foreach (var (texture, old, what) in new[] { (requested.HeadTexture, false, "hair texture"), (requested.DefaultHeadTexture, true, "default hair texture") })
        {
            if (texture == 0 && BarberSetups.HasBodyStyle(heritage))
            {
                continue;
            }

            if (style is null)
            {
                if (texture == 0)
                {
                    return new StandInBarberRefusal($"ACE throws here (Player_Character.cs 728): {what} 0 with no hair style", AceThrows: true);
                }

                failed.Add(what);
                continue;
            }

            Check(failed, what, style.ObjDesc.TextureChanges.Any(t => (old ? t.OldTexture : t.NewTexture) == texture));
        }

        Check(failed, "skin palette", palSetPalettes(sex.SkinPalSetId)?.Contains(requested.SkinPalette) == true);
        Check(failed, "eyes palette", sex.EyeColors.Contains(requested.EyesPalette));
        Check(failed, "hair palette", sex.HairColors.Any(h => palSetPalettes(h)?.Contains(requested.HairPalette) == true));

        // ValidateSetupTable (598-614) with ValidHeritageSetups (616-644).
        var setup = requested.SetupId;
        var setupValid = (style is { AlternateSetup: > 0 } && style.AlternateSetup == setup) || sex.SetupId == setup || BarberSetups.ExtraSetups(heritage, sex.Id).Contains(setup);
        Check(failed, "setup", setupValid);
        return failed.Count == 0 ? null : new StandInBarberRefusal("ACE refuses the " + string.Join(", ", failed), AceThrows: false);
    }

    private static void Check(List<string> failed, string what, bool valid)
    {
        if (!valid)
        {
            failed.Add(what);
        }
    }
}
