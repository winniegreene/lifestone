using System.Numerics;
using Lifestone.Data.Appearance;
using Lifestone.Data.CharacterCreation;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What retail's Apply does to the player locally before it sends FinishBarber (<c>gmBarberUI::ListenToElementMessage</c>, 11.6096 0x004DFEF0).</summary>
/// <param name="SetupId">The Setup FinishBarber sends.</param>
/// <param name="Option1">FinishBarber's option word: 1 for an Empyrean with the option checked, else 0.</param>
/// <param name="ScriptId">The physics script retail plays on the player, or 0 for none.</param>
/// <param name="DestroyParticles">Whether retail destroys the player's particles first (<c>CPhysicsObj::destroy_particle_manager</c>, 0x00511820).</param>
/// <param name="MotionTableId">The motion table retail gives the player (<c>CPhysicsObj::SetMotionTableID</c>, 0x00513280), or 0 for no change.</param>
public readonly record struct BarberApply(uint SetupId, uint Option1, uint ScriptId, bool DestroyParticles, uint MotionTableId);

/// <summary>
/// The barber window's rules (<c>GameBarberWindow</c>, docs/retail-ui.md section 23.22): the client's constants, the option row each heritage has, the
/// Setup the preview and Apply choose, the camera, the buttons' places and the sixteen words Apply sends. Pure: no element, no session.
/// </summary>
/// <remarks>
/// The scripts were read in the user's 11.6096 exe (<c>.data</c> 0x0081C8D0 to 0x0081C9A0; the six null scripts are <c>.bss</c> 0x008415DC to 0x008415F0, never
/// written); the Setups and motion tables are <see cref="BarberSetups"/>'s. The mappings re-express <c>gmBarberUI::InitializePage</c> (0x004E0CD0) and
/// <c>gmBarberUI::ListenToElementMessage</c> (0x004DFEF0).
/// </remarks>
public static class BarberRules
{
    /// <summary>The heritages with a barber rule (<see cref="BarberSetups"/>).</summary>
    public const uint Umbraen = BarberSetups.Umbraen, GearKnight = BarberSetups.GearKnight, Empyrean = BarberSetups.Empyrean, Penumbraen = BarberSetups.Penumbraen,
        Undead = BarberSetups.Undead, Olthoi = BarberSetups.Olthoi, OlthoiAcid = BarberSetups.OlthoiAcid;

    /// <summary>The female gender id; retail treats every other gender as male.</summary>
    public const uint Female = BarberSetups.Female;

    /// <summary>Empyrean float motion tables (male, female).</summary>
    public const uint EmpyreanMaleFloatMotion = BarberSetups.EmpyreanMaleFloatMotion, EmpyreanFemaleFloatMotion = BarberSetups.EmpyreanFemaleFloatMotion;

    /// <summary>Empyrean earthbound ("bound") motion tables (male, female).</summary>
    public const uint EmpyreanMaleBoundMotion = BarberSetups.EmpyreanMaleBoundMotion, EmpyreanFemaleBoundMotion = BarberSetups.EmpyreanFemaleBoundMotion;

    /// <summary>Undead male Setups.</summary>
    public const uint UndeadMaleSkeleton = BarberSetups.UndeadMaleSkeleton, UndeadMaleSkeletonNoFlame = BarberSetups.UndeadMaleSkeletonNoFlame,
        UndeadMaleZombie = BarberSetups.UndeadMaleZombie, UndeadMaleZombieNoFlame = BarberSetups.UndeadMaleZombieNoFlame;

    /// <summary>Undead female Setups.</summary>
    public const uint UndeadFemaleSkeleton = BarberSetups.UndeadFemaleSkeleton, UndeadFemaleSkeletonNoFlame = BarberSetups.UndeadFemaleSkeletonNoFlame,
        UndeadFemaleZombie = BarberSetups.UndeadFemaleZombie, UndeadFemaleZombieNoFlame = BarberSetups.UndeadFemaleZombieNoFlame;

    /// <summary>Umbraen Setups.</summary>
    public const uint UmbraenMaleCrown = BarberSetups.UmbraenMaleCrown, UmbraenMaleNoCrown = BarberSetups.UmbraenMaleNoCrown,
        UmbraenFemaleCrown = BarberSetups.UmbraenFemaleCrown, UmbraenFemaleNoCrown = BarberSetups.UmbraenFemaleNoCrown;

    /// <summary>Penumbraen Setups.</summary>
    public const uint PenumbraenMaleCrown = BarberSetups.PenumbraenMaleCrown, PenumbraenMaleNoCrown = BarberSetups.PenumbraenMaleNoCrown,
        PenumbraenFemaleCrown = BarberSetups.PenumbraenFemaleCrown, PenumbraenFemaleNoCrown = BarberSetups.PenumbraenFemaleNoCrown;

    /// <summary>The Undead flame scripts (skeleton, zombie; male, female). The four no-flame scripts are null.</summary>
    public const uint UndeadMaleSkeletonScript = 0x330012D4, UndeadMaleZombieScript = 0x330012D3, UndeadFemaleSkeletonScript = 0x330012D5, UndeadFemaleZombieScript = 0x330012D6;

    /// <summary>The Umbraen scripts.</summary>
    public const uint UmbraenMaleCrownScript = 0x33001256, UmbraenMaleNoCrownScript = 0x330012BB, UmbraenFemaleCrownScript = 0x33001257, UmbraenFemaleNoCrownScript = 0x330012BA;

    /// <summary>The Penumbraen crown scripts. The two no-crown scripts are null.</summary>
    public const uint PenumbraenMaleCrownScript = 0x33001255, PenumbraenFemaleCrownScript = 0x33001254;

    /// <summary>The seconds of a whole turn (<c>m_dRotationPerSec</c>, set by the constructor, 11.6096 0x004DEED8; character creation's appearance page takes 5).</summary>
    public const double TurnSeconds = 3.0;

    /// <summary>The figure's heading at each open, in degrees (<c>gmBarberUI::PostInit</c>, 0x004DEFC6, and <c>gmCG3DView::Initialize</c>).</summary>
    public const float Heading = 180f;

    /// <summary>The skin spinner's y for the Gear Knights and the Olthoi (pushed at 0x004E1218 and 0x004E13B4; character creation's is 90).</summary>
    public const int SkinSpinnerRestrictedY = 88;

    /// <summary>The string table the option row's labels come from (STRINGTABLE enum 0x10000001).</summary>
    public const uint OptionTableEnum = 0x10000001;

    /// <summary>The wheel entry the hair colours are sampled at (<c>SetSelection</c>).</summary>
    public const int HairSampleEntry = 208;

    /// <summary>The palette entry the eye colours are sampled at.</summary>
    public const int EyeSampleEntry = 259;

    /// <summary>The wheel entry the skin swatch (nose, mouth and skin) is sampled at.</summary>
    public const int SkinSampleEntry = 176;

    /// <summary>The Gear Knights and the Olthoi: no nose or mouth, other texts, the skin spinner moved up, the eyes' arrows ghosted.</summary>
    public static bool IsRestricted(uint heritage) => BarberSetups.HasBodyStyle(heritage);

    /// <summary>Whether the heritage has the option row (option 1 only; options 2 and 3 always hide).</summary>
    public static bool HasOption(uint heritage) => heritage is Empyrean or Undead or Umbraen or Penumbraen;

    /// <summary>Whether the open pins the view's alternate Setup to the server's (heritages 11, 5 and 10).</summary>
    public static bool PinsAlternateSetup(uint heritage) => heritage is Undead or Umbraen or Penumbraen;

    /// <summary>The option row's label token in <see cref="OptionTableEnum"/>, or null for a heritage without one.</summary>
    public static string? OptionToken(uint heritage) => heritage switch
    {
        Empyrean => "ID_Barber_Empyrean_Earthbound",
        Undead => "ID_Barber_Undead_NoFlame",
        Umbraen or Penumbraen => "ID_Barber_Shadow_NoCrown",
        _ => null,
    };

    /// <summary>Whether the open shows the option checked: an Empyrean on the bound motion table (the event's option word), an Undead on a no-flame Setup, an Umbraen or Penumbraen on its no-crown Setup.</summary>
    public static bool OptionChecked(uint heritage, uint setupId, uint option1) => heritage switch
    {
        Empyrean => option1 != 0,
        Undead => setupId is UndeadFemaleSkeletonNoFlame or UndeadFemaleZombieNoFlame or UndeadMaleSkeletonNoFlame or UndeadMaleZombieNoFlame,
        Umbraen => setupId == UmbraenMaleNoCrown || setupId == UmbraenFemaleNoCrown, // retail tests the male Setup, then the female one
        Penumbraen => setupId == PenumbraenMaleNoCrown || setupId == PenumbraenFemaleNoCrown,
        _ => false,
    };

    /// <summary>The pregame tokens of the hair, eyes and skin spinners' labels: the Gear Knights' or the Olthoi's, or the usual ones.</summary>
    public static (string Hair, string Eyes, string Skin) SpinnerTokens(uint heritage)
    {
        var stem = heritage == GearKnight ? "ID_CharGen_GearText_" : heritage is Olthoi or OlthoiAcid ? "ID_CharGen_OlthoiText_" : null;
        return stem is null ? ("ID_CharGen_HairStyle", "ID_CharGen_Eyes", "ID_CharGen_Skin") : (stem + "HairButton", stem + "EyesButton", stem + "SkinButton");
    }

    /// <summary>The camera, in AC space (immediates at 0x004E107E and 0x004E1086; the Gear Knights' and the Olthoi's at 0x004E111C and 0x004E12B8).</summary>
    public static Vector3 Camera(uint heritage) => IsRestricted(heritage) ? new Vector3(0f, -0.8f, 1.5f) : new Vector3(0f, -0.65f, 1.7f);

    /// <summary>Apply's place in the window (pushed at 0x004E1832 to 0x004E1AFA): below the option row when it shows.</summary>
    public static (int X, int Y) ApplyPlace(bool hasOption) => (352, hasOption ? 298 : 274);

    /// <summary>Cancel's place in the window.</summary>
    public static (int X, int Y) CancelPlace(bool hasOption) => (232, hasOption ? 298 : 274);

    /// <summary>Whether a Setup is one of the four Undead skeleton Setups (the strips' lookups then read texture change #1).</summary>
    public static bool IsSkeleton(uint setupId) => setupId is UndeadMaleSkeleton or UndeadMaleSkeletonNoFlame or UndeadFemaleSkeleton or UndeadFemaleSkeletonNoFlame;

    /// <summary>Whether a Setup is one of the four Undead zombie Setups.</summary>
    public static bool IsZombie(uint setupId) => setupId is UndeadFemaleZombie or UndeadFemaleZombieNoFlame or UndeadMaleZombie or UndeadMaleZombieNoFlame;

    /// <summary>
    /// The option's click (<c>ListenToElementMessage</c> case 0x100005C9): the view's new alternate Setup from the state's Setup (<c>CharGenState::GetSetupID</c>) and the
    /// option. Checked, an Undead skeleton or zombie takes its no-flame Setup and an Umbraen or Penumbraen its no-crown Setup; otherwise the state's Setup. 0 leaves the
    /// view as it is.
    /// </summary>
    public static uint PreviewSetup(uint heritage, uint gender, uint stateSetup, bool isChecked)
    {
        if (!isChecked)
        {
            return stateSetup;
        }

        var female = gender == Female;
        return heritage switch
        {
            Undead when female && stateSetup == UndeadFemaleSkeleton => UndeadFemaleSkeletonNoFlame,
            Undead when female && stateSetup == UndeadFemaleZombie => UndeadFemaleZombieNoFlame,
            Undead when !female && stateSetup == UndeadMaleSkeleton => UndeadMaleSkeletonNoFlame,
            Undead when !female && stateSetup == UndeadMaleZombie => UndeadMaleZombieNoFlame,
            Umbraen => female ? UmbraenFemaleNoCrown : UmbraenMaleNoCrown,
            Penumbraen => female ? PenumbraenFemaleNoCrown : PenumbraenMaleNoCrown,
            _ => stateSetup,
        };
    }

    /// <summary>
    /// Apply's Setup, option word and local effects (<c>ListenToElementMessage</c> case 0x100005A6): an Empyrean sends the option and takes the bound or float motion table;
    /// an Undead takes the skeleton or zombie Setup the state's Setup names (zombie when it is one of the four zombie Setups), with or without its flame; an Umbraen or
    /// Penumbraen its crown or no-crown Setup. Those three destroy the player's particles and play the Setup's script when it is not null.
    /// </summary>
    public static BarberApply Apply(uint heritage, uint gender, uint stateSetup, bool isChecked)
    {
        var female = gender == Female;
        switch (heritage)
        {
            case Empyrean:
                return new BarberApply(
                    stateSetup, isChecked ? 1u : 0u, 0, false,
                    isChecked ? (female ? EmpyreanFemaleBoundMotion : EmpyreanMaleBoundMotion) : (female ? EmpyreanFemaleFloatMotion : EmpyreanMaleFloatMotion));
            case Undead:
                var zombie = IsZombie(stateSetup);
                var (setup, script) = (isChecked, female, zombie) switch
                {
                    (true, true, false) => (UndeadFemaleSkeletonNoFlame, 0u),
                    (true, true, true) => (UndeadFemaleZombieNoFlame, 0u),
                    (true, false, false) => (UndeadMaleSkeletonNoFlame, 0u),
                    (true, false, true) => (UndeadMaleZombieNoFlame, 0u),
                    (false, true, false) => (UndeadFemaleSkeleton, UndeadFemaleSkeletonScript),
                    (false, true, true) => (UndeadFemaleZombie, UndeadFemaleZombieScript),
                    (false, false, false) => (UndeadMaleSkeleton, UndeadMaleSkeletonScript),
                    (false, false, true) => (UndeadMaleZombie, UndeadMaleZombieScript),
                };
                return new BarberApply(setup, 0, script, true, 0);
            case Umbraen:
                return isChecked
                    ? new BarberApply(female ? UmbraenFemaleNoCrown : UmbraenMaleNoCrown, 0, female ? UmbraenFemaleNoCrownScript : UmbraenMaleNoCrownScript, true, 0)
                    : new BarberApply(female ? UmbraenFemaleCrown : UmbraenMaleCrown, 0, female ? UmbraenFemaleCrownScript : UmbraenMaleCrownScript, true, 0);
            case Penumbraen:
                return isChecked
                    ? new BarberApply(female ? PenumbraenFemaleNoCrown : PenumbraenMaleNoCrown, 0, 0, true, 0)
                    : new BarberApply(female ? PenumbraenFemaleCrown : PenumbraenMaleCrown, 0, female ? PenumbraenFemaleCrownScript : PenumbraenMaleCrownScript, true, 0);
            default:
                return new BarberApply(stateSetup, 0, 0, false, 0);
        }
    }

    /// <summary>
    /// The head texture Apply sends and the texture it replaces: the hair style's texture change #0 (new, old), or (0, 0) for the Gear Knights, the Olthoi, a style
    /// outside the list or one with no texture change.
    /// </summary>
    public static (uint Texture, uint Default) HeadTextures(CharGenGender sex, uint heritage, int hairStyle)
    {
        ArgumentNullException.ThrowIfNull(sex);
        if (IsRestricted(heritage) || hairStyle < 0 || hairStyle >= sex.HairStyles.Count || sex.HairStyles[hairStyle].ObjDesc.TextureChanges.Count == 0)
        {
            return (0, 0);
        }

        var change = sex.HairStyles[hairStyle].ObjDesc.TextureChanges[0];
        return (change.NewTexture, change.OldTexture);
    }

    /// <summary>
    /// The sixteen words Apply sends for <paramref name="look"/>: <see cref="CharGenAppearanceIds.GenerateBaseAppearanceData"/>'s ids, the head textures, Apply's Setup and
    /// option word, and 0. False, with nothing to send, when the ids cannot be made (retail sends nothing then).
    /// </summary>
    /// <param name="sex">The player's sex.</param>
    /// <param name="heritage">The player's heritage.</param>
    /// <param name="look">The window's choices.</param>
    /// <param name="stateSetup">The state's Setup (<c>CharGenState::GetSetupID</c>).</param>
    /// <param name="isChecked">Whether the option row is checked.</param>
    /// <param name="palSetPalettes">A PalSet's palettes, or null when it does not exist.</param>
    /// <param name="appearance">The words, when true.</param>
    /// <param name="apply">Apply's Setup and local effects, whatever the result.</param>
    public static bool Compose(CharGenGender sex, uint heritage, in CharGenLook look, uint stateSetup, bool isChecked, Func<uint, IReadOnlyList<uint>?> palSetPalettes, out BarberIds appearance, out BarberApply apply)
    {
        apply = Apply(heritage, (uint)look.Sex, stateSetup, isChecked);
        appearance = default;
        if (!CharGenAppearanceIds.GenerateBaseAppearanceData(sex, heritage, look, palSetPalettes, out var ids))
        {
            return false;
        }

        var (head, defaultHead) = HeadTextures(sex, heritage, look.HairStyle);
        appearance = new BarberIds(
            ids.BasePalette, ids.HeadObject, head, defaultHead, ids.EyesTexture, ids.DefaultEyesTexture, ids.NoseTexture, ids.DefaultNoseTexture,
            ids.MouthTexture, ids.DefaultMouthTexture, ids.SkinPalette, ids.HairPalette, ids.EyesPalette, apply.SetupId, apply.Option1, 0);
        return true;
    }
}
