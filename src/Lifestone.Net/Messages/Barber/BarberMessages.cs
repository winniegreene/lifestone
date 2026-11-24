namespace Lifestone.Net.Messages;

/// <summary>
/// The sixteen words of the barber's two messages, one shape both ways: GameEvent 0x0075 StartBarber (ACE <c>GameEventStartBarber</c>, read by retail's
/// <c>CM_Character::DispatchUI_StartBarber</c>, 11.6096 0x006A2BF0) and GameAction 0x0311 FinishBarber (retail's <c>CM_Character::Event_FinishBarber</c>,
/// 0x006A2CE0, read by ACE's <c>Player.HandleActionFinishBarber</c>, <c>Player_Character.cs</c> 404-596). Every id is a dat DID; 0 is the null id.
/// </summary>
/// <param name="BasePalette">The base palette (ACE <c>PaletteBaseDID</c>).</param>
/// <param name="HeadObject">The head object, the hair style's GfxObj (ACE <c>HeadObjectDID</c>).</param>
/// <param name="HeadTexture">The hair texture (ACE <c>Character.HairTexture</c>).</param>
/// <param name="DefaultHeadTexture">The texture the hair texture replaces (ACE <c>Character.DefaultHairTexture</c>).</param>
/// <param name="EyesTexture">The eyes texture.</param>
/// <param name="DefaultEyesTexture">The texture the eyes texture replaces.</param>
/// <param name="NoseTexture">The nose texture.</param>
/// <param name="DefaultNoseTexture">The texture the nose texture replaces.</param>
/// <param name="MouthTexture">The mouth texture.</param>
/// <param name="DefaultMouthTexture">The texture the mouth texture replaces.</param>
/// <param name="SkinPalette">The skin palette, one of the sex's skin PalSet.</param>
/// <param name="HairPalette">The hair palette, one of a hair-colour PalSet.</param>
/// <param name="EyesPalette">The eyes palette, one of the sex's eye colours.</param>
/// <param name="SetupId">The body Setup.</param>
/// <param name="Option1">1 for an Empyrean on the earthbound motion table (StartBarber), or the Empyrean option checked (FinishBarber); else 0.</param>
/// <param name="Option2">Always 0 from both sides.</param>
public readonly record struct BarberAppearance(
    uint BasePalette,
    uint HeadObject,
    uint HeadTexture,
    uint DefaultHeadTexture,
    uint EyesTexture,
    uint DefaultEyesTexture,
    uint NoseTexture,
    uint DefaultNoseTexture,
    uint MouthTexture,
    uint DefaultMouthTexture,
    uint SkinPalette,
    uint HairPalette,
    uint EyesPalette,
    uint SetupId,
    uint Option1,
    uint Option2)
{
    /// <summary>The number of words on the wire.</summary>
    public const int WordCount = 16;

    /// <summary>The words in wire order.</summary>
    public uint[] ToWords() =>
    [
        BasePalette, HeadObject, HeadTexture, DefaultHeadTexture, EyesTexture, DefaultEyesTexture, NoseTexture, DefaultNoseTexture,
        MouthTexture, DefaultMouthTexture, SkinPalette, HairPalette, EyesPalette, SetupId, Option1, Option2,
    ];

    /// <summary>The appearance of <see cref="WordCount"/> words in wire order.</summary>
    /// <exception cref="ArgumentException">Not exactly sixteen words.</exception>
    public static BarberAppearance FromWords(ReadOnlySpan<uint> w) =>
        w.Length != WordCount
            ? throw new ArgumentException($"a barber appearance is {WordCount} words, not {w.Length}", nameof(w))
            : new(w[0], w[1], w[2], w[3], w[4], w[5], w[6], w[7], w[8], w[9], w[10], w[11], w[12], w[13], w[14], w[15]);

    /// <summary>The words in hexadecimal, for the log.</summary>
    public override string ToString() => string.Join(" ", ToWords().Select(static v => "0x" + v.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)));
}

/// <summary>GameEvent 0x0075 StartBarber: the server seats the player at the barber with its appearance now.</summary>
/// <param name="Appearance">The player's appearance as ACE writes it.</param>
public readonly record struct StartBarberEvent(BarberAppearance Appearance);
