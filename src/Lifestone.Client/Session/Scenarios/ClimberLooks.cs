using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// How a climber looks at creation: her gender and her face on the appearance page, chosen on the owner's word of 2026-11-28. Cosmetic
/// only: ACE gives a character nothing for its gender or face. A climber with no entry keeps the intent's gender and the face character creation rolls.
/// </summary>
public static class ClimberLooks
{
    /// <summary>One climber's look.</summary>
    /// <param name="Gender">The gender (1 male, 2 female), or null for the intent's.</param>
    /// <param name="Look">The face.</param>
    public sealed record ClimberLook(uint? Gender, CharGenFace Look);

    /// <summary>
    /// Qwinnie: a woman with auburn pigtails, large blue eyes, a small nose and a small mouth, picked from every face option of the Aluvian woman rendered
    /// offline (the appearance page's own lists: 50 hair styles, 17 eyes, 22 noses, 26 mouths, 4 hair colours, 8 eye colours).
    /// </summary>
    public static ClimberLook Qwinnie { get; } = new(2, new CharGenFace(Hair: 20, Eyes: 13, Nose: 1, Mouth: 2, HairColor: 3, HairShade: 0.5, EyeColor: 0, SkinShade: 0.5));

    /// <summary>The look of <paramref name="name"/>, from her policy (<see cref="CharacterPolicy.Look"/>), or null for none.</summary>
    /// <param name="name">The climber's name.</param>
    public static ClimberLook? Of(string name) => CharacterPolicy.For(name).Look;
}
