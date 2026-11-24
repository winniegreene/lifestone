using Lifestone.Data.Dat;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The chat logs' font (<c>ChatInterface::RecvNotice_FontSettingsChanged</c>, 11.6096 0x004F50C0; docs/retail-ui.md section 21.2.1): the Config tab's face and size choices name the font
/// <c>Chat_&lt;face&gt;_&lt;size&gt;</c> of the EnumIDMap that <c>DBObj::GetByEnum(0x10000001, 2, EnumIDMap)</c> reads (group 2, UNIQUEDB, gives map 0x25000012, <c>UI_ChatFonts</c>).
/// </summary>
public static class ChatFontRules
{
    /// <summary>The preference of the face (<c>gmClient::sm_nFontFace</c>).</summary>
    public const string FacePreference = "UI.ChatFontFace";

    /// <summary>The preference of the size (<c>gmClient::sm_nFontSize</c>).</summary>
    public const string SizePreference = "UI.ChatFontSize";

    /// <summary>The enum group retail reads the font map through (master map key 2, <c>UNIQUEDB</c>).</summary>
    public static readonly EnumGroup MapGroup = new(2);

    /// <summary>The font map's enum in <see cref="MapGroup"/>.</summary>
    public const uint MapEnum = 0x10000001;

    /// <summary>The face names, by choice (<c>UI_ChatFontFace_Choices_2</c>, the 11.4186 initialiser at acclient.c:781399).</summary>
    public static IReadOnlyList<string> Faces { get; } = ["Arial", "CourierNew", "PalatinoLinotype", "Tahoma", "TimesNewRoman"];

    /// <summary>The size names, by choice (<c>UI_ChatFontSize_Choices_2</c>, acclient.c:781410). Not the file's names: the largest is <c>XL</c> here and <c>XLarge</c> in the file.</summary>
    public static IReadOnlyList<string> Sizes { get; } = ["Tiny", "Small", "Medium", "Large", "XL"];

    /// <summary>
    /// The font's name for choices <paramref name="face"/> and <paramref name="size"/>, or null outside the tables. Retail's bound is 5 for both, one past its five names, an index the menus
    /// cannot give; Lifestone stops at the last name.
    /// </summary>
    public static string? FontName(uint face, uint size) => face < Faces.Count && size < Sizes.Count ? $"Chat_{Faces[(int)face]}_{Sizes[(int)size]}" : null;

    /// <summary>The font's DID for the choices (<c>EnumIDMap::NameToEnum</c>, then <c>EnumToDID</c>); false when the map, the name or the font is absent.</summary>
    public static bool TryFontDid(EnumIdMaps maps, uint face, uint size, out uint did)
    {
        ArgumentNullException.ThrowIfNull(maps);
        did = 0;
        return FontName(face, size) is { } name && maps.TryResolve(MapGroup, MapEnum, out var map) && maps.TryResolveNameInMap(map, name, out did);
    }
}
