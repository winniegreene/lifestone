namespace Lifestone.Data.CharacterCreation;

/// <summary>
/// The barber's game ids that the client's exe holds and the CharGen record does not all list: the heritages with special rules, the Undead, Umbraen and Penumbraen
/// Setups with and without their flame or crown, and the Empyrean motion tables. One home for the window's rules and the stand-in's copy of ACE's checks
/// (docs/retail-ui.md section 23.22).
/// </summary>
/// <remarks>
/// The values were read in the user's 11.6096 exe (<c>.data</c> 0x0081C8D0 to 0x0081C9A0, which <c>gmBarberUI::ListenToElementMessage</c> 0x004DFEF0 and
/// <c>gmBarberUI::InitializePage</c> 0x004E0CD0 read) and equal ACE's <c>SetupConst</c> and the motion tables of <c>Player.HandleActionFinishBarber</c>
/// (<c>Player_Character.cs</c> 542-577). Those the dats also hold are pinned to the dats by <c>BarberSetupsDatTests</c>.
/// </remarks>
public static class BarberSetups
{
    /// <summary>The heritages with a barber rule of their own.</summary>
    public const uint Umbraen = 5, GearKnight = 6, Empyrean = 9, Penumbraen = 10, Undead = 11, Olthoi = 12, OlthoiAcid = 13;

    /// <summary>The female gender id; retail treats every other gender as male.</summary>
    public const uint Female = 2;

    /// <summary>Empyrean float motion tables (male, female).</summary>
    public const uint EmpyreanMaleFloatMotion = 0x0900020B, EmpyreanFemaleFloatMotion = 0x0900020A;

    /// <summary>Empyrean earthbound ("bound") motion tables (male, female).</summary>
    public const uint EmpyreanMaleBoundMotion = 0x0900020E, EmpyreanFemaleBoundMotion = 0x0900020D;

    /// <summary>Undead male Setups.</summary>
    public const uint UndeadMaleSkeleton = 0x02001A9C, UndeadMaleSkeletonNoFlame = 0x02001A9E, UndeadMaleZombie = 0x02001A9D, UndeadMaleZombieNoFlame = 0x02001A96;

    /// <summary>Undead female Setups.</summary>
    public const uint UndeadFemaleSkeleton = 0x02001AA0, UndeadFemaleSkeletonNoFlame = 0x02001A9F, UndeadFemaleZombie = 0x02001AA1, UndeadFemaleZombieNoFlame = 0x02001AA2;

    /// <summary>Umbraen Setups.</summary>
    public const uint UmbraenMaleCrown = 0x0200196F, UmbraenMaleNoCrown = 0x02001A5F, UmbraenFemaleCrown = 0x02001970, UmbraenFemaleNoCrown = 0x02001A5E;

    /// <summary>Penumbraen Setups.</summary>
    public const uint PenumbraenMaleCrown = 0x0200196E, PenumbraenMaleNoCrown = 0x02001A5D, PenumbraenFemaleCrown = 0x0200196D, PenumbraenFemaleNoCrown = 0x02001A5C;

    /// <summary>
    /// The Gear Knights and the Olthoi, whose "hair style" is a body style of several parts: retail's barber hides their nose and mouth, and ACE stores no head object for
    /// them (<c>SexCG.GetHeadObject</c>), accepts a null head object and a null hair texture (<c>Player_Character.cs</c> 718-737) and draws the body from PropertyInt
    /// Hairstyle, which a FinishBarber never changes (<c>WorldObject_Networking.cs</c> 984-1000).
    /// </summary>
    public static bool HasBodyStyle(uint heritage) => heritage is GearKnight or Olthoi or OlthoiAcid;

    /// <summary>
    /// ACE's <c>ValidHeritageSetups</c> (<c>Player_Character.cs</c> 616-644): the client's Setups for <paramref name="heritage"/> and <paramref name="gender"/> that the
    /// dats do not list as a sex's Setup, the flame and crown variants.
    /// </summary>
    public static IReadOnlyList<uint> ExtraSetups(uint heritage, uint gender)
    {
        var female = gender == Female;
        return heritage switch
        {
            Umbraen => female ? [UmbraenFemaleCrown, UmbraenFemaleNoCrown] : [UmbraenMaleCrown, UmbraenMaleNoCrown],
            Penumbraen => female ? [PenumbraenFemaleCrown, PenumbraenFemaleNoCrown] : [PenumbraenMaleCrown, PenumbraenMaleNoCrown],
            Undead => female
                ? [UndeadFemaleSkeleton, UndeadFemaleSkeletonNoFlame, UndeadFemaleZombie, UndeadFemaleZombieNoFlame]
                : [UndeadMaleSkeleton, UndeadMaleSkeletonNoFlame, UndeadMaleZombie, UndeadMaleZombieNoFlame],
            _ => [],
        };
    }
}
