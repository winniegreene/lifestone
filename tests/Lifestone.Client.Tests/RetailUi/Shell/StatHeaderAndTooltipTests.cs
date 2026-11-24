using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Shell;

/// <summary>
/// Retail-gap S15 over the real skill page: every skill row's tooltip is <c>SkillInfoRegion::GetTooltip</c>'s (11.6096 0x004F2C40) with the row's tooltips on (the 38 tooltips go to the cache dump,
/// with any formula whose additive part is not 0), and the stat header of both tabs shows the full name, the gender and heritage, and the kill status the player's PropertyInt 134 gives.
/// </summary>
public sealed class StatHeaderAndTooltipTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Page = 11;
    private const uint SkillsTab = 0x10000229;

    private static InboundContext Context => new(0, MessageQueue.SmartBox, 0);

    private SkillTableData Skills => _skills ??= SkillTableData.Load(fixture.Dats);

    private SkillTableData? _skills;

    private static PlayerDescriptionMsg Description(ImmutableDictionary<uint, int> ints) => new()
    {
        Options1 = StandInPlayerStats.AceDefaultOptions1,
        Options2 = PlayerOptionTable.DefaultWord2,
        IntProperties = ints.SetItem(25, 30),
        Int64Properties = ImmutableDictionary<uint, long>.Empty.Add(2, 1_000_000).Add(1, 5_000_000),
        Attributes =
        [
            new AttributeDesc(1, 0, 90, 0), new AttributeDesc(2, 0, 80, 0), new AttributeDesc(3, 0, 80, 0),
            new AttributeDesc(4, 0, 90, 0), new AttributeDesc(5, 0, 70, 0), new AttributeDesc(6, 0, 100, 0),
        ],
        Vitals = [new VitalDesc(1, 5, 0, 0, 52), new VitalDesc(3, 0, 0, 0, 120), new VitalDesc(5, 0, 0, 0, 75)],
        Skills = [new SkillDesc(34, 10, 1, SkillRules.SpecializedClass, 0, 10, 0, 0.0)],
        Enchantments = [],
    };

    private const uint Player = 0x50000001;

    private (LoginRig Rig, GamePlayScreen Screen, IInboundMessageHandler Handler) Enter(ImmutableDictionary<uint, int> ints, bool playerObject = false)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        rig.Session.UseStatTablesFrom(fixture.Dats);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        if (playerObject)
        {
            handler!.OnPlayerCreate(Context, new PlayerCreateMsg(Player));
            handler.OnCreateObject(Context, ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester"), isUpdate: false);
        }

        handler!.OnPlayerDescription(Context, new GameEventHeader(1, 1, 0x0013), Description(ints));
        rig.Frame();
        Assert.True(screen.PanelHost!.Toggle(Page));
        rig.Frame();
        return (rig, screen, handler);
    }

    private static void OpenSkills(LoginRig rig, GamePlayScreen screen)
    {
        Assert.True(Assert.IsType<UiPanel>(screen.PanelHost!.ElementFor(Page)).OpenTab(SkillsTab));
        rig.Frame();
        rig.Frame();
    }

    private static string Rendered(LoginRig rig, string token)
    {
        var strings = rig.Manager.Services.Strings!;
        Assert.True(strings.TryReference(StatHeader.StringTableEnum, token, out var reference), token);
        Assert.True(strings.TryGetString(reference, null, out var text), token);
        return text;
    }

    [RequiresLocalDatsFact]
    public void Every_skill_row_carries_retail_s_tooltip_with_tooltips_on()
    {
        var (rig, screen, _) = Enter(ImmutableDictionary<uint, int>.Empty);
        using var _ = rig;
        OpenSkills(rig, screen);
        var tab = Assert.Single(screen.PanelControllers!.ControllersOf(Page).OfType<GameSkillsTab>());
        Assert.True(tab.IsBuilt);

        var dump = new List<string>();
        var additive = new List<string>();
        foreach (var entry in Skills.Skills.OrderBy(static s => s.Id))
        {
            var row = Assert.IsAssignableFrom<Lifestone.Client.RetailUi.Core.UiElement>(tab.RowOf(entry.Id));
            Assert.True(row.TooltipsOn, entry.Name);
            Assert.Equal(StatHeaderRules.SkillTooltip(entry), row.TooltipText?.Literal);
            dump.Add($"{entry.Id} {entry.Name}: {StatHeaderRules.SkillTooltip(entry).Replace("\n", " | ", StringComparison.Ordinal)}");
            if (entry.Formula.AdditiveBonus != 0)
            {
                additive.Add($"{entry.Id} {entry.Name} w={entry.Formula.AdditiveBonus}");
            }
        }

        File.WriteAllLines(Path.Combine(CacheDir(), "skill-tooltips.txt"), [$"skills: {dump.Count} (SkillTable 0x0E000004)", $"formulas with an additive part: {additive.Count}", .. additive, .. dump]);
        Assert.Equal(Skills.Skills.Count, dump.Count);
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(m3-skill-tooltips)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsTheory]
    [InlineData(null, true, "ID_StatManagement_Header_PKStatus_NPK")]
    [InlineData(4, true, "ID_StatManagement_Header_PKStatus_PK")]
    [InlineData(0x40, true, "ID_StatManagement_Header_PKStatus_PKL")]
    [InlineData(0x20, true, "ID_StatManagement_Header_PKStatus_NPK")]
    [InlineData(4, false, "ID_StatManagement_Header_PKStatus_NPK")] // no player object: UpdatePKStatus (11.6096 0x004F0D30) reads NPK
    public void Both_headers_show_the_full_name_the_gender_and_heritage_and_the_kill_status(int? status, bool playerObject, string token)
    {
        var ints = ImmutableDictionary<uint, int>.Empty.Add(StatHeaderRules.GenderProperty, 2).Add(StatHeaderRules.HeritageProperty, 1).Add(StatHeaderRules.AllegianceRankProperty, 2);
        if (status is { } s)
        {
            ints = ints.Add(StatHeaderRules.PlayerKillerStatusProperty, s);
        }

        var (rig, screen, _) = Enter(ints, playerObject);
        using var _ = rig;
        var attributes = Assert.Single(screen.PanelControllers!.ControllersOf(Page).OfType<GameAttributesTab>());
        var names = new ExamineNameTables(rig.Manager.Services.EnumNames!, rig.Manager.Services.Strings);
        var heritage = StatHeaderRules.GenderHeritage(2, 1, names);
        Assert.False(string.IsNullOrEmpty(heritage));
        var name = StatHeaderRules.FullName(rig.Session.State.Self.Name ?? string.Empty, 2, 1, 2);
        Assert.Equal(name, attributes.NameText);
        Assert.Equal(heritage, attributes.HeritageText); // no title table: the gender and heritage alone
        Assert.Equal(Rendered(rig, token), attributes.PkStatusText);

        OpenSkills(rig, screen);
        var skills = Assert.Single(screen.PanelControllers!.ControllersOf(Page).OfType<GameSkillsTab>());
        Assert.Equal(name, skills.NameText);
        Assert.Equal(heritage, skills.HeritageText);
        Assert.Equal(Rendered(rig, token), skills.PkStatusText);
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(m3-attribute-heritage)", StringComparison.Ordinal) || l.Contains("TODO(m3-pk-status)", StringComparison.Ordinal));
    }

    private static string CacheDir()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, ".git")) && !File.Exists(Path.Combine(dir, ".git")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var path = Path.Combine(dir ?? Path.GetTempPath(), "cache", "ui", "s15");
        Directory.CreateDirectory(path);
        return path;
    }
}
