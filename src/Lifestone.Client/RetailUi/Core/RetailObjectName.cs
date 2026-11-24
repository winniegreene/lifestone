using System.Collections.Concurrent;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Core;

/// <summary>Which of an object's names <see cref="RetailObjectName"/> builds (<c>ACCWeenieObject::GetObjectName</c>'s name type).</summary>
public enum RetailNameType
{
    /// <summary>0: the name.</summary>
    Single = 0,

    /// <summary>1: the plural name.</summary>
    Plural = 1,

    /// <summary>2: the appropriate name: the plural for a stack above one, else the name.</summary>
    Appropriate = 2,
}

/// <summary>
/// An object's name as retail's UI writes it, the one owner of the rule: <c>ACCWeenieObject::GetObjectName</c> (11.6096 0x0058F510; <c>GetObjectNameWide</c> 0x0058F8E0 widens it). Every window, line and
/// tooltip that names an object builds the name here (docs/retail-ui.md section 23.5, "Names").
/// </summary>
/// <remarks>
/// <para><b>The rule.</b> With <c>_playerIsBackpack</c> the player itself is "Backpack". The appropriate name (type 2) of a stack above one is its plural (type 1), else the name. The plural is the plural
/// name when it is not empty; else the name with a plural ending (<see cref="Plural"/>), and an empty name stays empty and is returned at once. A material (MaterialType above 0) goes in front
/// (<c>AppraisalSystem::InqMaterialName</c> 0x005B5690): every copy of the material's name is taken out of the name, which is then trimmed at both ends only when something was taken (<c>PStringBase::replace</c>,
/// <c>trim(1, 1)</c>), and the result is "material name". Last, a name that starts with "+" on an object whose description has <see cref="HiddenAdminFlag"/> loses the "+". ACE's server-side twin of the
/// material step is <c>WorldObject.GetNameWithMaterial</c> (WorldObject_Properties.cs:1130-1143).</para>
/// <para><b>The plural ending.</b> Retail adds "es" only after a final lower-case "s", so "Box" makes "Boxs": a glitch, fixed by default ("es" after an "s" or an "x");
/// <c>--retail-object-plural</c> (<see cref="UiRetailGlitches.ObjectPlural"/>) restores retail's. The rule travels with the UI's name lookup: a caller that passes <see cref="UiServices.MaterialName"/> names
/// with the shell's rule, any other lookup (a test's, or none) with the fixed one, so every window names a plural the same way without a flag of its own.</para>
/// <para><b>The material's name.</b> The caller passes the UI's lookup, <see cref="UiServices.MaterialName"/>, which reads the dat's names and logs a miss. A material the dats do not name, or name with an
/// empty word, is a loud stub, not a fidelity fix: retail writes an empty word and a space before the name (<c>MaterialTypeToString</c> 0x005CE450 leaves the word empty, then "%s %s"), Lifestone leaves the
/// material out, and the lookup logs <c>TODO(material-name)</c>. The user's dats hold no empty name in either table (<c>ItemEnumMapsTests</c>).</para>
/// </remarks>
public static class RetailObjectName
{
    /// <summary>ObjectDescriptionFlag HiddenAdmin (0x40; ACE's <c>ObjectDescriptionFlag</c>, ObjectDescriptionFlag.cs:15): <c>GetObjectName</c> drops the leading "+" of such an object's name.</summary>
    public const uint HiddenAdminFlag = 0x40;

    /// <summary>The appropriate name of <paramref name="obj"/>; <paramref name="materialName"/> names a material type (null: no prefix).</summary>
    public static string Appropriate(WorldObject obj, Func<uint, string?>? materialName) => Of(obj, RetailNameType.Appropriate, materialName);

    /// <summary>The appropriate name of <paramref name="obj"/> shown as a stack of <paramref name="stack"/>.</summary>
    public static string Appropriate(WorldObject obj, int stack, Func<uint, string?>? materialName)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var name = obj.NameFields();
        return Build(name.Name, name.PluralName, stack, name.MaterialType, name.DescriptionFlags, RetailNameType.Appropriate, materialName);
    }

    /// <summary><paramref name="obj"/>'s name of <paramref name="type"/>; <paramref name="materialName"/> names a material type (null: no prefix).</summary>
    public static string Of(WorldObject obj, RetailNameType type, Func<uint, string?>? materialName, bool playerIsBackpack = false)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (playerIsBackpack && obj.IsSelf)
        {
            return "Backpack";
        }

        var (stack, _, _) = obj.StackFields();
        return Build(obj.Name, obj.ItemFields().PluralName, stack, obj.MaterialOf(), obj.DescriptionFlags, type, materialName);
    }

    /// <summary>The rule over the description's fields (see the class remarks), with the plural ending of <paramref name="materialName"/>'s shell (<see cref="RetailPlural"/>).</summary>
    public static string Build(string? name, string? pluralName, int stack, uint materialType, uint descriptionFlags, RetailNameType type, Func<uint, string?>? materialName) =>
        Build(name, pluralName, stack, materialType, descriptionFlags, type, materialName, RetailPlural(materialName));

    /// <summary>The rule over the description's fields; <paramref name="retailPlural"/> true writes retail's plural ending (<see cref="Plural"/>).</summary>
    public static string Build(string? name, string? pluralName, int stack, uint materialType, uint descriptionFlags, RetailNameType type, Func<uint, string?>? materialName, bool retailPlural)
    {
        name ??= string.Empty;
        if (type == RetailNameType.Appropriate)
        {
            type = stack > 1 ? RetailNameType.Plural : RetailNameType.Single;
        }

        var text = type == RetailNameType.Plural ? Plural(name, pluralName, retailPlural) : name;
        if (type == RetailNameType.Plural && name.Length == 0 && string.IsNullOrEmpty(pluralName))
        {
            return text;
        }

        if ((int)materialType > 0 && materialName?.Invoke(materialType) is { Length: > 0 } word)
        {
            var without = text.Replace(word, string.Empty, StringComparison.Ordinal);
            text = word + " " + (without.Length != text.Length ? without.Trim() : text);
        }

        return text.Length > 0 && text[0] == '+' && (descriptionFlags & HiddenAdminFlag) != 0 ? text[1..] : text;
    }

    /// <summary>
    /// <c>GetObjectName</c>'s NAME_PLURAL before the material: <paramref name="pluralName"/> when it is not empty; an empty <paramref name="name"/> stays empty; else the name and "es" after a final lower-case "s",
    /// with <paramref name="retail"/> false after a final "x" too, and "s" otherwise.
    /// </summary>
    public static string Plural(string? name, string? pluralName, bool retail)
    {
        if (!string.IsNullOrEmpty(pluralName))
        {
            return pluralName;
        }

        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        return name + (name[^1] == 's' || (!retail && name[^1] == 'x') ? "es" : "s");
    }

    /// <summary>True when <paramref name="materialName"/> is the lookup of a shell that restores retail's plural ending (<see cref="UiRetailGlitches.ObjectPlural"/>).</summary>
    public static bool RetailPlural(Func<uint, string?>? materialName) => materialName?.Target is UiNameLookup { RetailPlural: true };
}

/// <summary>
/// The UI's name lookup behind <see cref="UiServices.MaterialName"/>: the material names of <c>MaterialTypeEnumMapper::MaterialTypeToString</c> (11.6096 0x005CE450) over the dats' <see cref="Lifestone.Data.Dat.ItemEnumMaps"/>,
/// carrying the shell's plural ending (<see cref="RetailObjectName.RetailPlural"/>). A miss logs <c>TODO(material-name)</c> once per type. Safe from any thread.
/// </summary>
internal sealed class UiNameLookup(Lifestone.Data.Dat.ItemEnumMaps? maps, ILogSink log, bool retailPlural)
{
    private readonly ConcurrentDictionary<uint, byte> _missed = new();

    /// <summary>True when the shell restores retail's plural ending.</summary>
    public bool RetailPlural { get; } = retailPlural;

    /// <summary>The material's name, or null (logged once per type).</summary>
    public string? MaterialName(uint type)
    {
        var name = maps?.MaterialName(type);
        if (name is { Length: > 0 })
        {
            return name;
        }

        if (_missed.TryAdd(type, 0))
        {
            var why = maps is null ? "this host has no dats" : !maps.MaterialsResolved ? "the dat's master map does not resolve group 0x10000001 enum 1" : name is null ? "the dat's map does not name it" : "the dat's map names it with an empty word";
            log.Write(LogSeverity.Warning, "retailui", $"TODO(material-name): MaterialTypeToString (11.6096 0x005CE450) has no name for material {type} ({why}); names show without that material, where retail writes an empty word and a space before the name", []);
        }

        return null;
    }
}
