using Lifestone.Client.RetailUi.Screens;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The looks a character's settings file can choose at creation (<c>look</c>): a gender and a face on the appearance page, chosen on the owner's word of 2026-11-28. Cosmetic
/// only: ACE gives a character nothing for its gender or face. A character with no look keeps the intent's gender and the face character creation rolls.
/// </summary>
public static class ClimberLooks
{
    /// <summary>One look.</summary>
    /// <param name="Gender">The gender (1 male, 2 female), or null for the intent's.</param>
    /// <param name="Look">The face.</param>
    public sealed record ClimberLook(uint? Gender, CharGenFace Look);

    /// <summary>The file's word for no look.</summary>
    public const string NoneWord = "none";

    /// <summary>The file's word for <see cref="AuburnPigtails"/>.</summary>
    public const string AuburnPigtailsWord = "auburn-pigtails";

    /// <summary>
    /// A woman with auburn pigtails, large blue eyes, a small nose and a small mouth, picked from every face option of the Aluvian woman rendered
    /// offline (the appearance page's own lists: 50 hair styles, 17 eyes, 22 noses, 26 mouths, 4 hair colours, 8 eye colours).
    /// </summary>
    public static ClimberLook AuburnPigtails { get; } = new(2, new CharGenFace(Hair: 20, Eyes: 13, Nose: 1, Mouth: 2, HairColor: 3, HairShade: 0.5, EyeColor: 0, SkinShade: 0.5));

    /// <summary>Every look, by the word the file names it with.</summary>
    public static IReadOnlyList<(string Word, ClimberLook Look)> All { get; } = [(AuburnPigtailsWord, AuburnPigtails)];

    /// <summary>The look the file's <paramref name="word"/> names (any case), or null when it names none or <paramref name="known"/> is false.</summary>
    /// <param name="word">The file's word.</param>
    /// <param name="known">True when the word is <see cref="NoneWord"/> or a look's.</param>
    public static ClimberLook? Named(string word, out bool known)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (string.Equals(word, NoneWord, StringComparison.OrdinalIgnoreCase))
        {
            known = true;
            return null;
        }

        foreach (var (name, look) in All)
        {
            if (string.Equals(name, word, StringComparison.OrdinalIgnoreCase))
            {
                known = true;
                return look;
            }
        }

        known = false;
        return null;
    }

    /// <summary>The file's word for <paramref name="look"/>: <see cref="NoneWord"/> for none.</summary>
    /// <param name="look">The look, or null.</param>
    public static string WordOf(ClimberLook? look) => look is null ? NoneWord : All.FirstOrDefault(l => ReferenceEquals(l.Look, look)).Word ?? NoneWord;
}
