using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Dat;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The header the attributes tab and the skills tab share (<c>gmStatManagementUI</c>, which both pages derive from): the name, the level, the player-kill status, the total experience and the experience to the next level
/// with its meter. <c>gmStatManagementUI::UpdateCharacterInfo</c> (11.6096 0x004F1400) writes the first three and <c>UpdateExperience</c> (0x004F1700) the rest. Each tab owns its copy of the header elements (the same ids
/// under its page element), so each tab makes one <see cref="StatHeader"/> over its own element and calls <see cref="Update"/> when it redraws (review 2.2-R3).
/// </summary>
/// <remarks>
/// <para><b>The name</b> is <c>AllegianceData::GetFullName</c> (11.6096 0x005B7A40): the allegiance rank's title (PropertyInt 30, for the heritage 188 and gender 113), a space and the name
/// (<see cref="StatHeaderRules.FullName"/>). <b>The heritage line</b> is <c>AppraisalSystem::InqGenderHeritageDisplay</c> (0x005B6B90) then, when the display title has text, a space and the title
/// (<see cref="StatHeaderRules.HeritageLine"/>; <c>gmStatManagementUI::RecvNotice_UpdateCharacterTitleTable</c> 0x004F09C0 and <c>RecvNotice_SetDisplayCharacterTitle</c> 0x004F09E0 keep the title).
/// <b>The kill status</b> is <c>gmStatManagementUI::UpdatePKStatus</c> (0x004F0D30) over the player's description bits (<c>IsPK</c> 0x20, <c>IsPKLite</c> 0x02000000): the player's CreateObject
/// bits with the player's own PropertyInt 134 applied as <c>PublicWeenieDesc::SetPlayerKillerStatus</c> (0x005AD870) applies it (<see cref="StatHeaderRules.PkBits"/>). Lifestone's reducer keeps the
/// player's own 134 in the qualities (the PlayerDescription's, <c>[SendOnLogin]</c>, and each PublicUpdatePropertyInt), not on the object, and ACE builds the CreateObject's bits from the same value, so
/// the result equals retail's bits in every case ACE produces. No player object: non-player killer, whatever 134 holds, as retail's fallback (<see cref="StatHeaderRules.PkTokenOf"/>).</para>
/// <para>A character below level 200 shows no luminance line. The writes happen only when a tab redraws, never on an idle frame. Without the dats' name maps the heritage line is empty, logged once
/// as <c>TODO(s15-header-name-tables)</c>.</para>
/// </remarks>
internal sealed class StatHeader
{
    /// <summary>The string table enum (0x10000001) of the <c>ID_StatManagement_*</c> strings.</summary>
    internal const uint StringTableEnum = 0x10000001;

    private const uint NameId = 0x10000231;
    private const uint HeritageId = 0x10000232;
    private const uint PkStatusId = 0x10000233;
    private const uint LevelId = 0x1000023B;
    private const uint TotalXpId = 0x10000235;
    private const uint XpToLevelId = 0x10000238;
    private const uint XpMeterId = 0x10000236;
    private const uint LuminanceLabelId = 0x100005C5;
    private const uint LuminanceId = 0x100005C6;

    private static readonly uint TotalExperienceVariable = StringHash.Tokenize("TOTAL_EXPERIENCE");
    private static readonly uint ExperienceToLevelVariable = StringHash.Tokenize("EXPERIENCE_TO_LEVEL");

    private readonly UiLoginContext _context;
    private readonly UiTextElement? _name;
    private readonly UiTextElement? _heritage;
    private readonly UiTextElement? _pk;
    private readonly UiTextElement? _level;
    private readonly UiTextElement? _totalXp;
    private readonly UiTextElement? _xpToLevel;
    private readonly UiMeter? _meter;
    private readonly UiTextElement? _luminanceLabel;
    private readonly UiTextElement? _luminance;
    private readonly UiStringVariables _variables = new();

    /// <summary>The header under <paramref name="tab"/> (the tab's page element); an element the layout lacks is skipped.</summary>
    internal StatHeader(UiLoginContext context, UiElement tab)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(tab);
        _context = context;
        _name = tab.GetChildRecursive(NameId) as UiTextElement;
        _heritage = tab.GetChildRecursive(HeritageId) as UiTextElement;
        _pk = tab.GetChildRecursive(PkStatusId) as UiTextElement;
        _level = tab.GetChildRecursive(LevelId) as UiTextElement;
        _totalXp = tab.GetChildRecursive(TotalXpId) as UiTextElement;
        _xpToLevel = tab.GetChildRecursive(XpToLevelId) as UiTextElement;
        _meter = tab.GetChildRecursive(XpMeterId) as UiMeter;
        _luminanceLabel = tab.GetChildRecursive(LuminanceLabelId) as UiTextElement;
        _luminance = tab.GetChildRecursive(LuminanceId) as UiTextElement;
    }

    internal string NameText => _name?.Text ?? string.Empty;

    internal string HeritageText => _heritage?.Text ?? string.Empty;

    internal string PkStatusText => _pk?.Text ?? string.Empty;

    internal string LevelText => _level?.Text ?? string.Empty;

    internal string TotalExperienceText => _totalXp?.Text ?? string.Empty;

    internal string ExperienceToLevelText => _xpToLevel?.Text ?? string.Empty;

    internal double MeterPosition => _meter?.Position ?? 0;

    /// <summary>Writes the header from <paramref name="q"/>.</summary>
    internal void Update(PlayerQualities q)
    {
        // gmStatManagementUI::UpdateCharacterInfo (0x004F1400): the full name, the gender, heritage and title, the level; then UpdatePKStatus (0x004F0D30).
        var state = _context.Session.State;
        var gender = q.TryGetInt(StatHeaderRules.GenderProperty, out var g) ? g : 0;
        var heritage = q.TryGetInt(StatHeaderRules.HeritageProperty, out var h) ? h : 0;
        var rank = q.TryGetInt(StatHeaderRules.AllegianceRankProperty, out var r) ? r : 0;
        _name?.SetText(StatHeaderRules.FullName(state.Self.Name ?? string.Empty, gender, heritage, rank));
        if (_heritage is not null)
        {
            var services = _context.Manager.Services;
            if (services.EnumNames is { } maps)
            {
                var names = new ExamineNameTables(maps, services.Strings);
                _heritage.SetText(StatHeaderRules.HeritageLine(StatHeaderRules.GenderHeritage(gender, heritage, names), CharacterTitleRules.TitleText(state.Titles.DisplayTitle, names)));
            }
            else
            {
                _heritage.ClearAllText();
                _context.Manager.LogOnce("attributes:heritage", LogSeverity.Warning, "gmStatManagementUI::UpdateCharacterInfo: the dats' enum maps are not loaded (UiServices.EnumNames), so the gender, heritage and title line shows empty (TODO(s15-header-name-tables))");
            }
        }

        _level?.SetText(q.TryGetInt(PlayerQualities.LevelProperty, out var level) ? level.ToString(CultureInfo.InvariantCulture) : "???");
        if (_pk is not null)
        {
            uint? flags = state.Objects.TryGet(state.Self.Guid, out var self) ? self.DescriptionFlags : null;
            int? status = q.TryGetInt(StatHeaderRules.PlayerKillerStatusProperty, out var pk) ? pk : null;
            var token = StatHeaderRules.PkTokenOf(flags, status);
            _pk.SetText(RenderPlain(token, token switch
            {
                "ID_StatManagement_Header_PKStatus_PK" => "Player Killer",
                "ID_StatManagement_Header_PKStatus_PKL" => "Player Killer Lite",
                _ => "Non-Player Killer",
            }));
        }

        // UpdateExperience (0x004F1700).
        var total = q.TotalExperience;
        var throne = _context.CharGen?.HasThroneOfDestiny ?? true;
        if (!throne && total > uint.MaxValue)
        {
            total = uint.MaxValue;
        }

        var table = _context.Session.XpTable;
        ulong toLevel = 0;
        var levelNow = q.Level;
        double meter = 0;
        if (table is not null && levelNow >= 0 && levelNow + 1 < table.CharacterLevelXpList.Count)
        {
            var from = table.XpForLevel(levelNow);
            var next = table.XpForLevel(levelNow + 1);
            toLevel = next > (ulong)Math.Max(total, 0) ? next - (ulong)Math.Max(total, 0) : 0;
            meter = next > from ? Math.Clamp(((double)Math.Max(total, 0) - from) / (next - from), 0.0, 1.0) : 0;
            if (!throne && levelNow == 126)
            {
                toLevel = 0;
            }
        }
        else
        {
            _context.Manager.LogOnce("attributes:level-xp", LogSeverity.Warning, "gmStatManagementUI::UpdateExperience: the XpTable is not loaded or the level is unknown; the experience to the next level shows as infinite (TODO(m3-stat-tables))");
        }

        _totalXp?.SetText(Render("ID_StatManagement_Header_TotalXPValue", TotalExperienceVariable, total, $"{total}"));
        _xpToLevel?.SetText(toLevel != 0
            ? Render("ID_StatManagement_Header_XPToLevelMeterValue", ExperienceToLevelVariable, (long)toLevel, $"{toLevel}")
            : Render("ID_StatManagement_Header_XPToLevelMeterInfinity", 0, 0, "Infinity!"));
        _meter?.SetFloatProperty(UiPropertyIds.MeterPosition, (float)meter);
        _luminanceLabel?.ClearAllText(); // a character below level 200 shows no luminance line
        _luminance?.ClearAllText();
    }

    private string RenderPlain(string token, string fallback)
    {
        var strings = _context.Manager.Services.Strings;
        if (strings is not null && strings.TryReference(StringTableEnum, token, out var reference) && strings.TryGetString(reference, null, out var text))
        {
            return text;
        }

        _context.Manager.LogOnce("attributes:" + token, LogSeverity.Warning, $"gmStatManagementUI: the string {token} does not render in the string tables; it shows '{fallback}' (TODO(m3-attributes-strings))");
        return fallback;
    }

    private string Render(string token, uint variable, long value, string fallback)
    {
        var strings = _context.Manager.Services.Strings;
        if (strings is not null && strings.TryReference(StringTableEnum, token, out var reference))
        {
            if (strings.Language is { } language)
            {
                _variables.SetInteger(variable, value, language);
            }
            else
            {
                _variables.SetText(variable, value.ToString(CultureInfo.InvariantCulture));
            }

            if (strings.TryGetString(reference, _variables, out var text))
            {
                return text;
            }
        }

        _context.Manager.LogOnce("attributes:" + token, LogSeverity.Warning, $"gmStatManagementUI: the string {token} does not render in the string tables; it shows '{fallback}' (TODO(m3-attributes-strings))");
        return fallback;
    }
}
