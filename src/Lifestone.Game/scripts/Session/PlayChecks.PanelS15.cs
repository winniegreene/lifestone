using System.Globalization;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Game.Sessions;

// Retail-gap S15 (character-stats): The titles tab, attribute and skill tooltips, the heritage line, augmentation bonuses, the player-killer line, character information's augmentation lines. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
public sealed partial class PlayChecks
{
    /// <summary>
    /// The slice's checks on the stand-in (docs/retail-ui.md sections 23.2, 23.2.1 and 21.8): the titles tab lists the stand-in's placeholder titles sorted and sets one through its button (the
    /// stand-in answers as ACE's AddTitle; the original display title is set back after); the stat header shows the full name, the gender, heritage and title, and the kill status its rules give over
    /// the session; a skill row carries SkillInfoRegion::GetTooltip's text; the character information shows retail's played time and the luminance header. Each check reads what is on screen.
    /// </summary>
    private async Task PanelS15ChecksAsync(GamePlayScreen shell)
    {
        const string titlesName = "the-titles-tab-lists-the-stand-ins-titles-and-sets-one";
        const string headerName = "the-stat-header-shows-the-full-name-heritage-title-and-kill-status";
        const string tooltipName = "a-skill-row-has-retail-s-tooltip";
        const string infoName = "the-character-information-shows-retail-s-played-time-and-augmentation-header";
        var panels = shell.PanelControllers;
        var titles = panels?.ControllersOf(GameAttributesTab.SkillPagePanelId).OfType<GameCharacterTitlesTab>().FirstOrDefault();
        var attributes = panels?.ControllersOf(GameAttributesTab.SkillPagePanelId).OfType<GameAttributesTab>().FirstOrDefault();
        var skills = panels?.ControllersOf(GameAttributesTab.SkillPagePanelId).OfType<GameSkillsTab>().FirstOrDefault();
        if (titles is null || attributes is null || skills is null || _host.Session is not { } session)
        {
            foreach (var name in (ReadOnlySpan<string>)[titlesName, headerName, tooltipName, infoName])
            {
                Check(name, false, "the skill page's titles, attributes or skills controller, or the session, is missing");
            }

            return;
        }

        var opened = await OpenPanelAsync(shell, GameAttributesTab.SkillPagePanelId, 8);
        if (shell.PanelHost?.ElementFor(GameAttributesTab.SkillPagePanelId) is not UiPanel panel || panel.Manager is not { } manager)
        {
            foreach (var name in (ReadOnlySpan<string>)[titlesName, headerName, tooltipName])
            {
                Check(name, false, $"page 11 is not a tabbed page (opened={opened})");
            }

            await ClosePanelAsync(shell, GameAttributesTab.SkillPagePanelId);
            await CharacterInfoCheckAsync(shell, infoName);
            return;
        }

        var services = manager.Services;
        var names = services.EnumNames is { } maps ? new ExamineNameTables(maps, services.Strings) : null;

        // 1. The titles tab: rows sorted by text, the button ghosted until another title is selected, a click sets it (the stand-in's 0x002B), and the header follows.
        var table = session.State.Titles;
        var original = table.DisplayTitle;
        var openedTitles = panel.OpenTab(GameAttributesTab.TitlesTabId);
        for (var i = 0; i < 120 && !titles.Rows.Any(); i++)
        {
            await Frames(1);
        }

        var rows = titles.Rows.ToList();
        var texts = rows.Select(static r => r.Text).ToList();
        var sorted = texts.SequenceEqual(texts.Order(StringComparer.Ordinal));
        var wantDisplay = CharacterTitleRules.TitleText(original, names) ?? CharacterTitleRules.UnknownTitleText;
        var firstText = titles.DisplayText; // gmCharacterTitleUI::Refresh (11.6096 0x0049AE30), read before any select or click
        var firstDisplayOk = firstText == wantDisplay;
        var ghostedFirst = titles.Button?.State == UiStateIds.Ghosted;
        var other = rows.FirstOrDefault(r => r.Title != original);
        var normalAfterSelect = false;
        var setOk = false;
        var setDetail = "no other title";
        if (other.Title != 0 && titles.Button is { } button)
        {
            titles.Select(other.Title);
            await Frames(1);
            normalAfterSelect = button.State == UiStateIds.Normal;
            await ClickAsync(this, manager, button);
            for (var i = 0; i < 120 && session.State.Titles.DisplayTitle != other.Title; i++)
            {
                await Frames(1);
            }

            await Frames(2);
            setOk = session.State.Titles.DisplayTitle == other.Title && titles.DisplayText == other.Text;
            setDetail = $"set={other.Title} display_now={session.State.Titles.DisplayTitle} text='{titles.DisplayText}' action={titles.LastAction?.Outcome?.Kind}";
        }

        Check(
            titlesName,
            opened && openedTitles && table.IsKnown && rows.Count > 0 && sorted && firstDisplayOk && ghostedFirst && normalAfterSelect && setOk,
            $"opened={opened}/{openedTitles} known={table.IsKnown} rows=[{string.Join(", ", rows.Select(static r => $"{r.Title}:{r.Text}"))}] sorted={sorted} first_display='{firstText}' want='{wantDisplay}' ghosted_first={ghostedFirst} normal_after_select={normalAfterSelect} {setDetail}");

        // 2. The header on the attributes tab: the rules over the session's state (the title now the one just set).
        panel.OpenTab(GameAttributesTab.TabId);
        await Frames(4);
        attributes.Refresh();
        var q = session.State.Self.Qualities;
        int Int(uint id) => q.TryGetInt(id, out var v) ? v : 0;
        var gender = Int(StatHeaderRules.GenderProperty);
        var heritage = Int(StatHeaderRules.HeritageProperty);
        var wantName = StatHeaderRules.FullName(session.State.Self.Name ?? string.Empty, gender, heritage, Int(StatHeaderRules.AllegianceRankProperty));
        var wantHeritage = names is null ? string.Empty : StatHeaderRules.HeritageLine(StatHeaderRules.GenderHeritage(gender, heritage, names), CharacterTitleRules.TitleText(session.State.Titles.DisplayTitle, names));
        uint? flags = session.State.Objects.TryGet(session.State.Self.Guid, out var self) ? self.DescriptionFlags : null;
        int? status = q.TryGetInt(StatHeaderRules.PlayerKillerStatusProperty, out var pk) ? pk : null;
        var token = StatHeaderRules.PkTokenOf(flags, status);
        var wantPk = services.Strings is { } strings && strings.TryReference(GameAttributesTab.StringTableEnum, token, out var pkRef) && strings.TryGetString(pkRef, null, out var pkText) ? pkText : null;
        Check(
            headerName,
            attributes.NameText == wantName && attributes.HeritageText == wantHeritage && wantHeritage.Length > 0 && wantPk is not null && attributes.PkStatusText == wantPk,
            string.Create(CultureInfo.InvariantCulture, $"name='{attributes.NameText}' want='{wantName}' heritage='{attributes.HeritageText}' want='{wantHeritage}' pk='{attributes.PkStatusText}' want='{wantPk}' ({token}, flags={(flags is { } f ? $"0x{f:X8}" : "no object")}, 134={status?.ToString(CultureInfo.InvariantCulture) ?? "none"})"));

        // 3. A skill row's tooltip (the skills tab): the first skill of the SkillTable with a formula that the list shows.
        panel.OpenTab(0x10000229);
        await Frames(4);
        skills.Refresh();
        var entry = session.SkillTable?.Skills.FirstOrDefault(s => StatHeaderRules.SkillFormulaText(s.Formula) is not null && skills.RowOf(s.Id) is not null);
        var row = entry is null ? null : skills.RowOf(entry.Id);
        var wantTooltip = entry is null ? null : StatHeaderRules.SkillTooltip(entry);
        Check(
            tooltipName,
            row is not null && row.TooltipsOn && row.TooltipText?.Literal == wantTooltip,
            $"skill={entry?.Id.ToString(CultureInfo.InvariantCulture) ?? "none"} tooltips_on={row?.TooltipsOn} tooltip='{row?.TooltipText?.Literal?.Replace('\n', '|')}' want='{wantTooltip?.Replace('\n', '|')}'");

        // Leave the stand-in's titles as they were (the check set one).
        if (session.State.Titles.DisplayTitle != original && original != 0)
        {
            session.Actions.SetDisplayTitle(original, ActionSource.Host);
            for (var i = 0; i < 120 && session.State.Titles.DisplayTitle != original; i++)
            {
                await Frames(1);
            }
        }

        panel.OpenTab(GameAttributesTab.TabId);
        await ClosePanelAsync(shell, GameAttributesTab.SkillPagePanelId);
        await CharacterInfoCheckAsync(shell, infoName);
    }

    /// <summary>
    /// The character information page: the report holds no raw meta-language, the played line holds the session's own Age (PropertyInt 125) rendered through ID_DurationFormat, and the luminance
    /// header's text is there.
    /// </summary>
    private async Task CharacterInfoCheckAsync(GamePlayScreen shell, string name)
    {
        var opened = await OpenPanelAsync(shell, (uint)GameCharacterInfo.PanelId, 8);
        var info = shell.CharacterInfo;
        info?.Update();
        var report = info?.Report ?? string.Empty;
        var strings = shell.PanelHost?.ElementFor((uint)GameCharacterInfo.PanelId)?.Manager?.Services.Strings;
        var header = strings is not null && strings.TryReference(GameCharacterInfo.TableEnum, "ID_CharacterInfo_Luminance_Header", out var reference) && strings.TryGetString(reference, null, out var text) ? text.Trim() : null;
        var played = report.Split('\n').FirstOrDefault(static l => l.Contains("played", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        int? age = _host.Session is { } session && session.State.Self.Qualities.TryGetInt(0x7D, out var seconds) ? seconds : null; // PropertyInt 125 Age
        var wantDuration = age is { } a && strings is not null ? DurationText.Render(a, strings) : null;
        var playedOk = played.Length > 0 && !played.Contains('#', StringComparison.Ordinal) && wantDuration is { Length: > 0 } && played.Contains(wantDuration, StringComparison.Ordinal);
        Check(
            name,
            opened && info is not null && report.Length > 0 && !report.Contains('{', StringComparison.Ordinal) && playedOk && header is { Length: > 0 } && report.Contains(header, StringComparison.Ordinal),
            string.Create(CultureInfo.InvariantCulture, $"opened={opened} report_chars={report.Length} age={age?.ToString(CultureInfo.InvariantCulture) ?? "none"} played='{played}' want_duration='{wantDuration}' header='{header}'"));
        await ClosePanelAsync(shell, (uint)GameCharacterInfo.PanelId);
    }
}
