using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The support pages' layouts in the user's dats (docs/retail-ui.md section 23.23): the ids, states and field limits the controllers rely on, the strings they show,
/// and where the portal storm indicator and the admin window are, which is nowhere the end-of-retail gameplay root reaches.
/// </summary>
public sealed class SupportPagesLayoutTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint TextLimit = 0x1E;
    private const uint ElementHide = 0x3B;

    private static UiElementDesc? Find(UiLayouts layouts, UiElementDesc local, Func<UiElementDesc, bool> match)
    {
        var full = layouts.RequireFullDesc(local);
        if (match(full))
        {
            return full;
        }

        foreach (var child in full.Children.Values)
        {
            if (Find(layouts, child, match) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static bool FindPath(UiLayouts layouts, UiElementDesc local, Func<UiElementDesc, bool> match, List<UiElementDesc> path)
    {
        var full = layouts.RequireFullDesc(local);
        path.Add(full);
        if (match(full))
        {
            return true;
        }

        foreach (var child in full.Children.Values)
        {
            if (FindPath(layouts, child, match, path))
            {
                return true;
            }
        }

        path.RemoveAt(path.Count - 1);
        return false;
    }

    private static void Classes(UiLayouts layouts, UiElementDesc local, SortedSet<uint> into)
    {
        var full = layouts.RequireFullDesc(local);
        into.Add(full.Type);
        foreach (var child in full.Children.Values)
        {
            Classes(layouts, child, into);
        }
    }

    private static UiElementDesc Page(UiLayouts layouts, uint classId) =>
        Find(layouts, layouts.GetRootDesc(UiLayoutEnums.GameplayRoot), d => d.Type == classId) ?? throw new Xunit.Sdk.XunitException($"class 0x{classId:X8} is not under the gameplay root");

    private static UiElementDesc Child(UiLayouts layouts, UiElementDesc page, uint id) =>
        Find(layouts, page, d => d.ElementId == id) ?? throw new Xunit.Sdk.XunitException($"element 0x{id:X8} is not in page 0x{page.ElementId:X8}");

    private static int Limit(UiElementDesc text) => Assert.IsType<UiIntegerProperty>(text.Properties[TextLimit]).Value;

    [RequiresLocalDatsFact]
    public void The_abuse_page_holds_its_three_states_its_boxes_and_its_buttons()
    {
        var layouts = new UiLayouts(fixture.Dats);
        var page = Page(layouts, SupportPageRules.AbuseClassId);

        Assert.Equal(0x10000181u, page.ElementId);
        foreach (var state in new[] { SupportPageRules.AbusePageOne, SupportPageRules.AbusePageTwo, SupportPageRules.AbusePageThree })
        {
            Assert.True(page.States[state].PassToChildren, $"state 0x{state:X8} passes to the children");
        }

        // The three sub-pages show one per state (property 0x3B, ElementHide).
        foreach (var (field, shownIn) in new[] { (0x100000FFu, SupportPageRules.AbusePageOne), (0x10000103u, SupportPageRules.AbusePageTwo), (0x1000010Au, SupportPageRules.AbusePageThree) })
        {
            var sub = Child(layouts, page, field);
            Assert.Equal(SupportPageRules.AbusePageOne, sub.DefaultState);
            foreach (var (state, desc) in sub.States)
            {
                Assert.Equal(state != shownIn, Assert.IsType<UiBoolProperty>(desc.Properties[ElementHide]).Value);
            }
        }

        Assert.Equal(32, Limit(Child(layouts, page, SupportPageRules.AbuseNameBox)));
        Assert.Equal(255, Limit(Child(layouts, page, SupportPageRules.AbuseComplaintBox)));
        Assert.Equal(13u, Child(layouts, page, SupportPageRules.AbuseContinueButton).DefaultState);
        foreach (var id in new[] { SupportPageRules.AbuseReportButton, SupportPageRules.AbuseCancelButton, SupportPageRules.AbuseResultText, SupportPageRules.AbuseDoneButton })
        {
            Child(layouts, page, id);
        }
    }

    [RequiresLocalDatsFact]
    public void The_assistance_page_holds_its_three_states_its_box_and_its_buttons()
    {
        var layouts = new UiLayouts(fixture.Dats);
        var page = Page(layouts, SupportPageRules.AssistanceClassId);

        Assert.Equal(0x10000189u, page.ElementId);
        foreach (var state in new[] { SupportPageRules.AssistancePageOne, SupportPageRules.AssistancePageTwo, SupportPageRules.AssistancePageThree })
        {
            Assert.True(page.States[state].PassToChildren, $"state 0x{state:X8} passes to the children");
        }

        Assert.Equal(255, Limit(Child(layouts, page, SupportPageRules.AssistanceEntryBox)));
        Assert.Equal(13u, Child(layouts, page, SupportPageRules.AssistanceContinueButton).DefaultState);
        foreach (var id in new[] { SupportPageRules.AssistanceOkButton, SupportPageRules.AssistanceCancelButton, SupportPageRules.AssistanceDoneButton })
        {
            Child(layouts, page, id);
        }
    }

    [RequiresLocalDatsFact]
    public void The_link_page_holds_its_text_and_each_page_holds_only_the_classes_pinned()
    {
        var layouts = new UiLayouts(fixture.Dats);
        var link = Page(layouts, GameLinkStatusPage.ClassId);
        Assert.Equal(0x10000187u, link.ElementId);
        Assert.Equal(0x0Cu, Child(layouts, link, GameLinkStatusPage.TextId).Type); // UIElement_Text

        // 0x01 button, 0x03 field, 0x0B scroll bar (the boxes'), 0x0C text, and the page's own class.
        foreach (var (classId, pinned) in new[]
        {
            (SupportPageRules.AbuseClassId, new uint[] { 0x01, 0x03, 0x0B, 0x0C, SupportPageRules.AbuseClassId }),
            (GameLinkStatusPage.ClassId, new uint[] { 0x01, 0x03, 0x0C, GameLinkStatusPage.ClassId }),
            (SupportPageRules.AssistanceClassId, new uint[] { 0x01, 0x03, 0x0B, 0x0C, SupportPageRules.AssistanceClassId }),
        })
        {
            var classes = new SortedSet<uint>();
            Classes(layouts, Page(layouts, classId), classes);
            Assert.True(pinned.Order().SequenceEqual(classes), $"page class 0x{classId:X8} holds [{string.Join(", ", classes.Select(c => $"0x{c:X8}"))}]");
        }
    }

    [RequiresLocalDatsFact]
    public void The_pages_strings_exist_and_the_loss_and_ping_variables_are_the_strings_own()
    {
        var tables = new UiStringTables(fixture.Dats);
        var strings = new UiStrings(tables);
        foreach (var token in LinkStatusPageRules.Tokens.Concat([SupportPageRules.AbuseWaitToken, "ID_Abuse_Response_NoSuchCharacter", "ID_Abuse_Response_Self", "ID_Abuse_Response_Success"]))
        {
            var reference = tables.Reference(UiStringTables.UiEnum, token);
            Assert.True(tables.TryGetTable(reference.TableId, out var table), token);
            Assert.True(table.TryGetEntry(reference.StringId, out _), token);
        }

        var language = UiLanguageInfo.Load(fixture.Dats);
        var loss = strings.Render(tables.Reference(UiStringTables.UiEnum, "ID_LinkStatus_PacketLoss"), new UiStringVariables().SetFloat(StringHash.Tokenize(LinkStatusPageRules.LossVariable), 0, 2, language));
        Assert.True(loss.Succeeded, $"{loss.Status} {loss.Detail}");
        var ping = strings.Render(tables.Reference(UiStringTables.UiEnum, "ID_LinkStatus_Ping"), new UiStringVariables().SetText(LinkStatusPageRules.PingVariable, LinkStatusPageRules.UnknownPing));
        Assert.True(ping.Succeeded, $"{ping.Status} {ping.Detail}");
        Assert.Contains(LinkStatusPageRules.UnknownPing, ping.Text, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_storm_indicator_is_not_under_the_gameplay_root_and_the_admin_window_is_a_hidden_window_nothing_shows()
    {
        var layouts = new UiLayouts(fixture.Dats);
        var root = layouts.GetRootDesc(UiLayoutEnums.GameplayRoot);

        Assert.Null(Find(layouts, root, static d => d.Type == UiPortalStormIndicator.RetailClassId));
        Assert.Contains(layouts.GetLayout(0x21000015).AllElements().Select(layouts.RequireFullDesc), static d => d.ElementId == UiPortalStormIndicator.RetailInstanceId && d.Type == UiPortalStormIndicator.RetailClassId);

        // The admin field 0x100004AF sits in window 0x100004D1 of the gameplay root, a copy of layout 0x21000058's root 0x100004AC: hidden (0x3B), with no visibility-toggle
        // action (0x57) to show it. The 11.6096 exe holds no dword 0x100004D1, 0x100004AC or 0x100004AF, so no code shows it either.
        var path = new List<UiElementDesc>();
        Assert.True(FindPath(layouts, root, static d => d.Type == 0x1000003F, path));
        Assert.Equal([0x10000495u, 0x100004D1u, 0x100004D5u, 0x100004AFu], path.Select(static e => e.ElementId));
        var window = path[1];
        var local = layouts.RequireFullDesc(root).Children[0x100004D1];
        Assert.Equal((0x100004ACu, 0x21000058u), (local.BaseElement, local.BaseLayout));
        Assert.True(Assert.IsType<UiBoolProperty>(window.Properties[ElementHide]).Value);
        Assert.False(window.Properties.ContainsKey(0x57));
        Assert.All(window.States.Values, static s => Assert.False(s.Properties.ContainsKey(ElementHide)));
    }
}
