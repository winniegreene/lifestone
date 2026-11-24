using System.Globalization;
using System.Text;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The pure rules of the skill page's stat header and rows (retail-gap S15, docs/retail-ui.md section 23.2): the full name and the heritage line of <c>gmStatManagementUI::UpdateCharacterInfo</c>
/// (11.6096 0x004F1400), the kill status of <c>gmStatManagementUI::UpdatePKStatus</c> (0x004F0D30) and a skill row's tooltip (<c>SkillInfoRegion::GetTooltip</c>, 0x004F2C40).
/// </summary>
public static class StatHeaderRules
{
    /// <summary>PropertyInt 113 Gender.</summary>
    public const uint GenderProperty = 113;

    /// <summary>PropertyInt 188 HeritageGroup.</summary>
    public const uint HeritageProperty = 188;

    /// <summary>PropertyInt 30 AllegianceRank.</summary>
    public const uint AllegianceRankProperty = 30;

    /// <summary>PropertyInt 134 PlayerKillerStatus.</summary>
    public const uint PlayerKillerStatusProperty = 134;

    /// <summary>The description bit <c>ACCWeenieObject::IsPK</c> (11.6096 0x0058D6E0) tests.</summary>
    public const uint PkBit = ExamineCreatureLines.PlayerKillerFlag;

    /// <summary>The description bit <c>ACCWeenieObject::IsPKLite</c> (11.6096 0x0058D6D0) tests.</summary>
    public const uint PkLiteBit = ExamineCreatureLines.PlayerKillerLiteFlag;

    /// <summary>The description bit <c>PublicWeenieDesc::SetPlayerKillerStatus</c> sets for the Free status (0x20; neither PK nor PK lite).</summary>
    public const uint FreePkBit = 0x00200000;

    /// <summary>The EnumMapper of the genders' names (<c>AppraisalSystem::InqGenderDisplayName</c>, 11.6096 0x005B5870).</summary>
    public const uint GenderNameMap = 0x10000001;

    /// <summary>The EnumMapper of the heritages' names (<c>AppraisalSystem::InqHeritageGroupDisplayName</c>, 11.6096 0x005B57C0).</summary>
    public const uint HeritageNameMap = 0x10000002;

    /// <summary>
    /// <c>AllegianceData::GetFullName</c> (11.6096 0x005B7A40): the allegiance rank's title for the heritage and gender (<c>AllegianceSystem::GetTitle</c>, 0x005B9F10;
    /// <see cref="ExamineCreatureLines.AllegianceTitle"/>), a space and the name; with no title, the name alone.
    /// </summary>
    public static string FullName(string name, int gender, int heritage, int rank) =>
        ExamineCreatureLines.AllegianceTitle(rank, heritage, gender) is { Length: > 0 } title ? title + " " + name : name;

    /// <summary>
    /// <c>AppraisalSystem::InqGenderHeritageDisplay</c> (11.6096 0x005B6B90) with no creature type: the gender's name (EnumMapper 0x10000001), a space and the heritage's display name (the client's
    /// spellings for 2, 5 and 13, else EnumMapper 0x10000002). A name the map lacks adds no text and no separator; both 0: empty.
    /// </summary>
    public static string GenderHeritage(int gender, int heritage, IExamineNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var genderName = gender != 0 ? names.EnumName(GenderNameMap, gender) : null;
        var heritageName = heritage != 0 ? ExamineCreatureLines.HeritageDisplayName(names, heritage) : null;
        return (genderName, heritageName) switch
        {
            ({ } g, { } h) => g + " " + h,
            ({ } g, null) => g,
            (null, { } h) => h,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// The heritage line (text 0x10000232): the gender and heritage, then, when the display title has text, a space and the title (<c>UpdateCharacterInfo</c> appends " " and the title after
    /// setting the gender and heritage, so an empty first part leaves the leading space, as retail).
    /// </summary>
    public static string HeritageLine(string genderHeritage, string? titleText) =>
        string.IsNullOrEmpty(titleText) ? genderHeritage : genderHeritage + " " + titleText;

    /// <summary>
    /// The description bits after <c>PublicWeenieDesc::SetPlayerKillerStatus</c> (11.6096 0x005AD870) applied <paramref name="playerKillerStatus"/> (PropertyInt 134) to <paramref name="flags"/>, as
    /// <c>ACCWeenieObject::OnStatUpdated</c> (0x0058ED50) does for it: 4 (PK) sets 0x20 and clears 0x02000000 and 0x00200000; 0x40 (PK lite) sets 0x02000000 and clears the other two; 0x20 (Free) sets
    /// 0x00200000 and clears the other two; any other value clears all three. No status: the bits unchanged.
    /// </summary>
    public static uint PkBits(uint flags, int? playerKillerStatus)
    {
        if (playerKillerStatus is not { } status)
        {
            return flags;
        }

        const uint all = PkBit | PkLiteBit | FreePkBit;
        return status switch
        {
            4 => (flags & ~all) | PkBit,
            0x40 => (flags & ~all) | PkLiteBit,
            0x20 => (flags & ~all) | FreePkBit,
            _ => flags & ~all,
        };
    }

    /// <summary><c>gmStatManagementUI::UpdatePKStatus</c> (11.6096 0x004F0D30): the PK string when <c>IsPK</c>, else the PK lite string when <c>IsPKLite</c>, else the NPK string (table 0x10000001).</summary>
    public static string PkToken(uint flags) =>
        (flags & PkBit) != 0 ? "ID_StatManagement_Header_PKStatus_PK"
        : (flags & PkLiteBit) != 0 ? "ID_StatManagement_Header_PKStatus_PKL"
        : "ID_StatManagement_Header_PKStatus_NPK";

    /// <summary>
    /// <c>UpdatePKStatus</c> over the player's object: the NPK string when there is no object (<c>GetWeenieObject</c> returns nothing), else <see cref="PkToken"/> over the object's
    /// <paramref name="objectFlags"/> with <paramref name="playerKillerStatus"/> applied (<see cref="PkBits"/>).
    /// </summary>
    public static string PkTokenOf(uint? objectFlags, int? playerKillerStatus) =>
        objectFlags is { } flags ? PkToken(PkBits(flags, playerKillerStatus)) : "ID_StatManagement_Header_PKStatus_NPK";

    /// <summary>
    /// <c>SkillSystem::InqSkillFormula</c> (11.6096 0x005C9990; the wide form 0x005C9C90 widens it): the skill's formula as text, or null when neither attribute counts (an attribute counts when its
    /// multiplier is at least 1 and its id is not 0). "( ", "(" when both count, each counting attribute as its name (multiplier 1) or "(N x Name)", " + " between them, ")" when both, " / z" when the
    /// divisor is not 1, "+w" when the additive part is not 0, then " )". Retail's fields are unsigned, so the dat's values are compared and printed as such.
    /// </summary>
    public static string? SkillFormulaText(SkillTableFormula formula)
    {
        var x = unchecked((uint)formula.Attribute1Multiplier);
        var y = unchecked((uint)formula.Attribute2Multiplier);
        var z = unchecked((uint)formula.Divisor);
        var w = unchecked((uint)formula.AdditiveBonus);
        var first = x >= 1 && formula.Attribute1 != 0;
        var second = y >= 1 && formula.Attribute2 != 0;
        if (!first && !second)
        {
            return null;
        }

        var text = new StringBuilder("( ");
        if (first && second)
        {
            text.Append('(');
        }

        if (first)
        {
            AppendAttribute(text, x, formula.Attribute1);
            if (second)
            {
                text.Append(" + ");
            }
        }

        if (second)
        {
            AppendAttribute(text, y, formula.Attribute2);
        }

        if (first && second)
        {
            text.Append(')');
        }

        if (z != 1)
        {
            text.Append(" / ").Append(z.ToString(CultureInfo.InvariantCulture));
        }

        if (w != 0)
        {
            text.Append('+').Append(w.ToString(CultureInfo.InvariantCulture));
        }

        return text.Append(" )").ToString();
    }

    /// <summary><c>SkillInfoRegion::GetTooltip</c> (11.6096 0x004F2C40): the formula and a newline when the skill has one, then the SkillTable's description (<c>SkillSystem::InqSkillDescription</c>, 0x005C9750).</summary>
    public static string SkillTooltip(SkillTableEntry skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return SkillFormulaText(skill.Formula) is { } formula ? formula + "\n" + skill.Description : skill.Description;
    }

    /// <summary><c>SkillSystem::InqAttributeName</c> (11.6096 0x005C97E0): 1 Strength ... 6 Self; any other id leaves the text empty.</summary>
    public static string AttributeName(uint attribute) => attribute switch
    {
        1 => "Strength",
        2 => "Endurance",
        3 => "Quickness",
        4 => "Coordination",
        5 => "Focus",
        6 => "Self",
        _ => string.Empty,
    };

    private static void AppendAttribute(StringBuilder text, uint multiplier, uint attribute)
    {
        if (multiplier <= 1)
        {
            text.Append(AttributeName(attribute));
        }
        else
        {
            text.Append('(').Append(multiplier.ToString(CultureInfo.InvariantCulture)).Append(" x ").Append(AttributeName(attribute)).Append(')');
        }
    }
}
