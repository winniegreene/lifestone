using System.Globalization;
using System.Text;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Checkout;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail-gap S07: the allegiance tab's layout in the user's dats (docs/retail-ui.md section 23.18.1): the ids <c>gmAllegianceUI::PostInit</c> (11.6096 0x00491170) finds and the classes it casts them to,
/// the two copies of the pass-up sub-field (one in each field), the tab table's order with its open flag on the allegiance header, the list's template and the vassal row's children. The row template is
/// dumped to <c>cache/social/</c> (gitignored; derived from the dats, never committed).
/// </summary>
public sealed class AllegianceTabLayoutTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static string CacheFolder()
    {
        var root = CheckoutLocator.EnclosingCheckouts(AppContext.BaseDirectory).FirstOrDefault()
            ?? throw new InvalidOperationException("TODO(panel-layout-dump): the test is not running inside a checkout");
        return Path.Combine(root, "cache", "social");
    }

    private UiElement EnterTab(LoginRig login)
    {
        login.Run(2.5);
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        Assert.True(login.RunUntil(() => screen.PanelHost?.ElementFor(GameAllegianceTab.Page) is not null, 5));
        var page = Assert.IsType<UiPanel>(screen.PanelHost!.ElementFor(GameAllegianceTab.Page));
        Assert.Equal((GameAllegianceTab.TabHeaderId, GameAllegianceTab.TabPageId), page.Pairs[0]); // the dats' first tab is allegiance
        return page.GetChildRecursive(GameAllegianceTab.TabPageId)!;
    }

    [RequiresLocalDatsFact]
    public void The_tab_holds_every_element_postinit_finds_with_retails_class()
    {
        using var login = new LoginRig(fixture, liveGame: true);
        var tab = EnterTab(login);
        Assert.Equal(GameAllegianceTab.ClassId, tab.ClassId);
        Assert.IsType<UiOptionCheckbox>(tab.GetChildRecursive(GameAllegianceTab.IgnoreBoxId));
        foreach (var id in new[] { GameAllegianceTab.AllegianceNameId, GameAllegianceTab.PlayerFollowersId, GameAllegianceTab.PlayerRankId, GameAllegianceTab.MonarchLabelId, GameAllegianceTab.MonarchNameId, GameAllegianceTab.MonarchFollowersId, GameAllegianceTab.PatronNameId })
        {
            Assert.IsAssignableFrom<UiTextElement>(tab.GetChildRecursive(id));
        }

        Assert.IsAssignableFrom<UiListBox>(tab.GetChildRecursive(GameAllegianceTab.VassalListId));
        foreach (var id in new[] { GameAllegianceTab.SwearButtonId, GameAllegianceTab.BreakButtonId, GameAllegianceTab.KickButtonId })
        {
            Assert.IsAssignableFrom<UiButton>(tab.GetChildRecursive(id));
        }

        // The pass-up sub-field and its value text are in both fields: the monarch's copy and the patron's are different elements.
        var monarch = tab.GetChildRecursive(GameAllegianceTab.MonarchFieldId)!;
        var patron = tab.GetChildRecursive(GameAllegianceTab.PatronFieldId)!;
        Assert.NotNull(monarch.GetChildRecursive(GameAllegianceTab.PassUpFieldId));
        Assert.NotNull(patron.GetChildRecursive(GameAllegianceTab.PassUpFieldId));
        Assert.NotSame(monarch.GetChildRecursive(GameAllegianceTab.PassUpTextId), patron.GetChildRecursive(GameAllegianceTab.PassUpTextId));
        Assert.Same(monarch.GetChildRecursive(GameAllegianceTab.PassUpTextId), tab.GetChildRecursive(GameAllegianceTab.PassUpTextId)); // a lookup from the root finds the monarch's

        // The rank text has the buffed state (0x10000014) and no Normal state.
        var rank = tab.GetChildRecursive(GameAllegianceTab.PlayerRankId)!;
        Assert.True(rank.Desc.States.ContainsKey(AllegianceRules.RankBuffedState));
    }

    [RequiresLocalDatsFact]
    public void The_vassal_list_template_is_the_row_with_its_three_texts_and_is_dumped()
    {
        var layouts = new UiLayouts(fixture.Dats);
        var layout = layouts.GetLayout(0x2100002F);
        Assert.True(layout.Elements.TryGetValue(0x10000266, out var row), "the vassal row 0x10000266 is not a top-level element of layout 0x2100002F");
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"# layout 0x2100002F element 0x10000266: the vassal row template, resolved (derived from the retail dats; never committed)\n");
        PanelLayoutDumpTests.Dump(layouts, row, 0, text);
        var dump = text.ToString();
        foreach (var id in new[] { GameAllegianceTab.RowNameId, GameAllegianceTab.RowPassUpId, GameAllegianceTab.RowOfflineId })
        {
            Assert.Contains($"0x{id:X8} | 0x0000000C", dump, StringComparison.Ordinal); // each a text element
        }

        var folder = CacheFolder();
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "template-vassal-row.txt"), dump);
    }

    [RequiresLocalDatsFact]
    public void The_tabs_strings_resolve_with_the_variables_the_rules_set()
    {
        using var login = new LoginRig(fixture, liveGame: true);
        var strings = login.Manager.Services.Strings!;
        foreach (var (token, names) in new[]
        {
            (AllegianceRules.CharacterName, new[] { "NAME" }), (AllegianceRules.Followers, ["FOLLOWERS"]), (AllegianceRules.Rank, ["TITLE", "RANK"]), (AllegianceRules.RankBuffed, ["TITLE", "RANK", "RANKBUFF"]),
            (AllegianceRules.VassalExperiencePassedUp, ["VALUE"]), (AllegianceRules.SwearConfirmation, ["PLAYER"]), (AllegianceRules.BreakConfirmation, ["PLAYER"]), (AllegianceRules.KickConfirmation, ["PLAYER"]),
            (AllegianceRules.AcceptSwearConfirmation, ["PLAYER"]), (AllegianceRules.MonarchLabel, []), (AllegianceRules.PatronSlashMonarchLabel, []),
        })
        {
            Assert.True(strings.TryReference(AllegianceRules.TableEnum, token, out var reference), token);
            var variables = new UiStringVariables();
            foreach (var name in names)
            {
                variables.SetText(name, "<" + name + ">");
            }

            Assert.True(strings.TryGetString(reference, variables, out var rendered), token);
            foreach (var name in names)
            {
                Assert.Contains("<" + name + ">", rendered, StringComparison.Ordinal); // every variable the rules set is the string's
            }
        }

        var option = PlayerOptionTable.All.Single(static o => o.Name == "IgnoreAllegianceRequests");
        Assert.True(strings.TryReference(GameOptionsPanel.OptionTableEnum, option.LabelToken, out _));
        Assert.True(strings.TryReference(GameOptionsPanel.OptionTableEnum, option.HelpToken, out _));
    }
}
