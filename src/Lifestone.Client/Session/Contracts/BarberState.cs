using System.Globalization;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The sixteen words of the barber's StartBarber (GameEvent 0x0075) and FinishBarber (GameAction 0x0311), as the state contract carries them (the retail UI may not
/// name the net layer's type). The layout and its sources are the net layer's <c>BarberAppearance</c>; docs/retail-ui.md section 23.22.
/// </summary>
/// <param name="BasePalette">The base palette.</param>
/// <param name="HeadObject">The head object (the hair style's GfxObj).</param>
/// <param name="HeadTexture">The hair texture.</param>
/// <param name="DefaultHeadTexture">The texture the hair texture replaces.</param>
/// <param name="EyesTexture">The eyes texture.</param>
/// <param name="DefaultEyesTexture">The texture the eyes texture replaces.</param>
/// <param name="NoseTexture">The nose texture.</param>
/// <param name="DefaultNoseTexture">The texture the nose texture replaces.</param>
/// <param name="MouthTexture">The mouth texture.</param>
/// <param name="DefaultMouthTexture">The texture the mouth texture replaces.</param>
/// <param name="SkinPalette">The skin palette.</param>
/// <param name="HairPalette">The hair palette.</param>
/// <param name="EyesPalette">The eyes palette.</param>
/// <param name="SetupId">The body Setup.</param>
/// <param name="Option1">The Empyrean option word.</param>
/// <param name="Option2">Always 0.</param>
public readonly record struct BarberIds(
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
    /// <summary>The words in wire order.</summary>
    public uint[] ToWords() =>
    [
        BasePalette, HeadObject, HeadTexture, DefaultHeadTexture, EyesTexture, DefaultEyesTexture, NoseTexture, DefaultNoseTexture,
        MouthTexture, DefaultMouthTexture, SkinPalette, HairPalette, EyesPalette, SetupId, Option1, Option2,
    ];

    /// <summary>The ids of sixteen words in wire order.</summary>
    /// <exception cref="ArgumentException">Not exactly sixteen words.</exception>
    public static BarberIds FromWords(ReadOnlySpan<uint> w) =>
        w.Length != 16
            ? throw new ArgumentException($"the barber's ids are 16 words, not {w.Length}", nameof(w))
            : new(w[0], w[1], w[2], w[3], w[4], w[5], w[6], w[7], w[8], w[9], w[10], w[11], w[12], w[13], w[14], w[15]);

    /// <summary>The words in hexadecimal, for the log.</summary>
    public override string ToString() => string.Join(" ", ToWords().Select(static v => "0x" + v.ToString("X8", CultureInfo.InvariantCulture)));
}

/// <summary>The server seated the player at the barber (GameEvent 0x0075 StartBarber): read <see cref="GameState.BarberStart"/>.</summary>
/// <param name="Appearance">The player's appearance as the server wrote it.</param>
public readonly record struct BarberStarted(BarberIds Appearance) : IGameEvent;

/// <summary>The last StartBarber of this world entry (ACE then holds <c>BarberActive</c> until a FinishBarber or the next login).</summary>
/// <param name="Appearance">The player's appearance as the server wrote it.</param>
/// <param name="Revision">Counts the StartBarbers of the session, from 1.</param>
public sealed record BarberStart(BarberIds Appearance, int Revision)
{
    /// <summary>
    /// True once a FinishBarber went out for this start: ACE clears <c>BarberActive</c> at every FinishBarber it reads, refused (<c>Player_Character.cs</c> 490) or applied (594),
    /// so a second one needs a new StartBarber. Only a check that throws (728) leaves it set, which the client cannot tell from a silent refusal.
    /// </summary>
    public bool Finished { get; init; }
}
