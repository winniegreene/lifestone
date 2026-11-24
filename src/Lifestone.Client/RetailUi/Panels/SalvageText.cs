using System.Globalization;
using System.Text;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The salvage window's texts (docs/retail-ui.md section 23.20): the spew-box lines of <c>gmSalvageUI</c> and the result lines of
/// <c>ClientUISystem::Handle_Inventory__Recv_SalvageOperationsResultData</c> (11.6096 0x005663C0), with <c>GenerateMaterialsSalvagedString</c> (0x005660A0),
/// <c>GenerateNonSuitablesString</c> (0x00566220) and <c>AppraisalSystem::SkillToString</c> (0x005B5AE0) re-expressed. The literals are retail's client strings.
/// Numbers in the invariant culture. Retail ends each result line with a newline; the chat window breaks before every line itself
/// (<c>GameChatWindow</c>), so the trailing newline is dropped.
/// </summary>
public static class SalvageText
{
    /// <summary><c>gmSalvageUI::DragItemAcceptable</c> (0x004CC240): an item the player does not own, on a release (text type 0x1A).</summary>
    public const string NotOwned = "You can only salvage items that you own!";

    /// <summary><c>gmSalvageUI::_AddContainedItems</c> (0x004CC0E0): a container dropped on the list (text type 0x1A); <c>{0}</c> is its name.</summary>
    public const string AddingContentsFormat = "Adding contents of {0}";

    /// <summary>The obtain line: the materials, the skill's word, the augmentation sentence (retail's "You obtain %hs using your knowledge of %hs.%s").</summary>
    public const string ObtainFormat = "You obtain {0} using your knowledge of {1}.{2}";

    /// <summary>The augmentation sentence (retail's " Your augmentation has given you a return bonus of %d%%!").</summary>
    public const string AugFormat = " Your augmentation has given you a return bonus of {0}%!";

    /// <summary>The not-suitable line's start (<c>GenerateNonSuitablesString</c>).</summary>
    public const string NotSuitablePrefix = " The following were not suitable for salvaging";

    /// <summary>The line when the event names neither a result nor an unsuitable item.</summary>
    public const string Failed = "Salvaging Failed!";

    /// <summary>The material name retail keeps when the dats do not name it (<c>GenerateMaterialsSalvagedString</c> starts from it).</summary>
    public const string UnknownMaterial = "Unknown";

    /// <summary>The text type of the result lines (<c>ClientSystem::AddTextToScroll(msg, 0, ...)</c>, 0x005649F0).</summary>
    public const int ResultTextType = 0;

    /// <summary>The text type of the window's own lines (the spew box).</summary>
    public const int SpewTextType = 0x1A;

    /// <summary>The text type the result lines are squelched by (<c>gmCCommunicationSystem::IsSquelched(..., 0x19)</c>; ACE <c>ChatMessageType.Salvaging</c>).</summary>
    public const int SalvagingTextType = 0x19;

    /// <summary>The "Adding contents of" line for the container named <paramref name="name"/>.</summary>
    public static string AddingContents(string name) => string.Format(CultureInfo.InvariantCulture, AddingContentsFormat, name);

    /// <summary>
    /// The lines retail adds for <paramref name="results"/>, in order: the obtain line (none without results), the not-suitable line (none when no id names a
    /// known object), and "Salvaging Failed!" when both lists are empty.
    /// </summary>
    /// <param name="results">The event.</param>
    /// <param name="materialName">A material's name from the dats, or null (then "Unknown").</param>
    /// <param name="objectName">A known object's name, or null for an id the client does not know.</param>
    public static List<string> ResultLines(SalvageResults results, Func<uint, string?> materialName, Func<uint, string?> objectName)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(materialName);
        ArgumentNullException.ThrowIfNull(objectName);
        var lines = new List<string>(2);
        if (results.Results.Length > 0)
        {
            var aug = results.AugBonus != 0 ? string.Format(CultureInfo.InvariantCulture, AugFormat, results.AugBonus) : string.Empty;
            lines.Add(string.Format(CultureInfo.InvariantCulture, ObtainFormat, Materials(results, materialName), SkillWord(results.Skill), aug));
        }

        if (results.NotSalvageable.Length > 0 && NotSuitable(results, objectName) is { } notSuitable)
        {
            lines.Add(notSuitable);
        }

        if (results.Results.Length == 0 && results.NotSalvageable.Length == 0)
        {
            lines.Add(Failed);
        }

        return lines;
    }

    /// <summary><c>GenerateMaterialsSalvagedString</c>: per result its separator (none before the first, " and " before the last, ", " otherwise), the units, the name and the workmanship to two places.</summary>
    public static string Materials(SalvageResults results, Func<uint, string?> materialName)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(materialName);
        var text = new StringBuilder(64);
        var list = results.Results;
        for (var i = 0; i < list.Length; i++)
        {
            var line = list[i];
            text.Append(i == 0 ? string.Empty : i == list.Length - 1 ? " and " : ", ")
                .Append(line.Units.ToString(CultureInfo.InvariantCulture))
                .Append(' ')
                .Append(materialName(line.Material) ?? UnknownMaterial)
                .Append(" (ws ")
                .Append(line.Workmanship.ToString("F2", CultureInfo.InvariantCulture))
                .Append(')');
        }

        return text.ToString();
    }

    /// <summary>
    /// True when <paramref name="workmanship"/> lies exactly halfway between two values of two places (8.125 is one: ACE sends a float sum over a
    /// count), where .NET's "F2" and the "%.2lf" of retail's C runtime may round apart: <c>TODO(salvage-ws-tie)</c>, the runtime's rule is not read.
    /// </summary>
    public static bool IsTwoPlaceTie(double workmanship)
    {
        var thousandths = workmanship * 1000;
        return thousandths == Math.Floor(thousandths) && Math.Abs(thousandths) < long.MaxValue && Math.Abs((long)thousandths % 10) == 5;
    }

    /// <summary><c>GenerateNonSuitablesString</c>: the prefix, ": " before the first known object's name and ", " before each next, then "."; null when no id names a known object.</summary>
    public static string? NotSuitable(SalvageResults results, Func<uint, string?> objectName)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(objectName);
        var text = new StringBuilder(NotSuitablePrefix, 96);
        var named = 0;
        foreach (var id in results.NotSalvageable)
        {
            if (objectName(id) is { } name)
            {
                text.Append(named == 0 ? ": " : ", ").Append(name);
                named++;
            }
        }

        return named == 0 ? null : text.Append('.').ToString();
    }

    /// <summary>
    /// <c>AppraisalSystem::SkillToString</c> (11.6096 0x005B5AE0): the English name of every skill 1 to 0x36 except 0x30, the decompile's literals; any other value
    /// is the empty word (retail appends nothing).
    /// </summary>
    public static string SkillWord(uint skill) => skill switch
    {
        0x01 => "Axe",
        0x02 => "Bow",
        0x03 => "Crossbow",
        0x04 => "Dagger",
        0x05 => "Mace",
        0x06 => "Melee Defense",
        0x07 => "Missile Defense",
        0x08 => "Sling",
        0x09 => "Spear",
        0x0A => "Staff",
        0x0B => "Sword",
        0x0C => "Thrown Weapon",
        0x0D => "Unarmed Combat",
        0x0E => "Arcane Lore",
        0x0F => "Magic Defense",
        0x10 => "Mana Conversion",
        0x11 => "Spellcraft",
        0x12 => "Item Tinkering",
        0x13 => "Person Appraisal",
        0x14 => "Deception",
        0x15 => "Healing",
        0x16 => "Jump",
        0x17 => "Lockpick",
        0x18 => "Run",
        0x19 => "Awareness",
        0x1A => "Armor Repair",
        0x1B => "Creature Appraisal",
        0x1C => "Weapon Tinkering",
        0x1D => "Armor Tinkering",
        0x1E => "Magic Item Tinkering",
        0x1F => "Creature Enchantment",
        0x20 => "Item Enchantment",
        0x21 => "Life Magic",
        0x22 => "War Magic",
        0x23 => "Leadership",
        0x24 => "Loyalty",
        0x25 => "Fletching",
        0x26 => "Alchemy",
        0x27 => "Cooking",
        0x28 => "Salvaging",
        0x29 => "Two Handed Combat",
        0x2A => "Gearcraft",
        0x2B => "Void Magic",
        0x2C => "Heavy Weapons",
        0x2D => "Light Weapons",
        0x2E => "Finesse Weapons",
        0x2F => "Missile Weapons",
        0x31 => "Dual Wield",
        0x32 => "Recklessness",
        0x33 => "Sneak Attack",
        0x34 => "Dirty Fighting",
        0x35 => "Challenge",
        0x36 => "Summoning",
        _ => string.Empty,
    };
}
