using System.Globalization;

namespace Lifestone.Client.RetailUi.Screens;

/// <summary>
/// A chosen face for character creation's appearance page: each face part's choice, the hair's and eyes' colours and the hair's and skin's shades,
/// set through the page's own controls (<see cref="CharGenAppearancePage.Step"/>, <see cref="CharGenAppearancePage.SetColor"/>,
/// <see cref="CharGenAppearancePage.SetShade"/>), as its arrows, colour spots and slider set them. The clothes stay the page's own.
/// </summary>
/// <param name="Hair">The hair style's choice.</param>
/// <param name="Eyes">The eyes' choice.</param>
/// <param name="Nose">The nose's choice.</param>
/// <param name="Mouth">The mouth's choice.</param>
/// <param name="HairColor">The hair's colour spot.</param>
/// <param name="HairShade">The hair's shade, 0 to 1.</param>
/// <param name="EyeColor">The eyes' colour spot.</param>
/// <param name="SkinShade">The skin's shade, 0 to 1.</param>
public sealed record CharGenFace(int Hair, int Eyes, int Nose, int Mouth, int HairColor, double HairShade, int EyeColor, double SkinShade)
{
    /// <summary>The look in words, for the log.</summary>
    public string Words => string.Create(CultureInfo.InvariantCulture, $"hair {Hair} colour {HairColor} shade {HairShade:0.##}, eyes {Eyes} colour {EyeColor}, nose {Nose}, mouth {Mouth}, skin shade {SkinShade:0.##}");

    /// <summary>Sets the look on <paramref name="page"/>'s face parts; null when every part took, else the first that did not, in words.</summary>
    /// <param name="page">The appearance page, its character's heritage and gender already chosen.</param>
    public string? ApplyTo(CharGenAppearancePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        foreach (var (part, target) in new[] { (CharGenAppearancePart.Hair, Hair), (CharGenAppearancePart.Eyes, Eyes), (CharGenAppearancePart.Nose, Nose), (CharGenAppearancePart.Mouth, Mouth) })
        {
            page.SetSelection(part);
            var choice = page.Choice(part);
            if (target < 0 || target >= choice.NumChoices)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{part} {target} is not one of its {choice.NumChoices} choices");
            }

            for (var i = 0; i < choice.NumChoices && choice.CurrentChoice != target; i++)
            {
                page.Step(part, 1);
            }

            if (choice.CurrentChoice != target)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{part} stayed at {choice.CurrentChoice}, not {target}");
            }
        }

        if (ColorOf(page, CharGenAppearancePart.Hair, HairColor) is { } hairWhy)
        {
            return hairWhy;
        }

        page.SetShade(Math.Clamp(HairShade, 0, 1));
        if (ColorOf(page, CharGenAppearancePart.Eyes, EyeColor) is { } eyeWhy)
        {
            return eyeWhy;
        }

        page.SetSelection(CharGenAppearancePart.Skin);
        page.SetShade(Math.Clamp(SkinShade, 0, 1));
        return null;
    }

    private static string? ColorOf(CharGenAppearancePage page, CharGenAppearancePart part, int color)
    {
        page.SetSelection(part);
        var colors = page.Choice(part).NumColors;
        if (color < 0 || color >= colors)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{part}'s colour {color} is not one of its {colors}");
        }

        page.SetColor(color);
        return null;
    }
}
