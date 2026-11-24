using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// The shell side of the options' effects (<see cref="OptionEffectsController"/>, docs/retail-ui.md section 21.8) in a real shell: it serves the options page, resolves the toggle keys and registers no
/// input map (S04's world keys are map 0x10000008's one sink), gates the language filter by FilterLanguage, and drives the world view's name tooltip from the hover object as ShowTooltips says
/// (<c>RecvNotice_SmartBoxObjectFound</c> 11.6096 0x004E6760), clearing it when the option turns off unless <c>--retail-option-stale-text</c>.
/// </summary>
public sealed class OptionEffectsControllerTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Chest = 0x80000C01;
    private const uint Arrows = 0x80000C02;

    private (LoginRig Rig, GamePlayScreen Screen, IInboundMessageHandler Handler) EnterGame(UiRetailGlitches glitches = UiRetailGlitches.None, uint options1 = StandInPlayerStats.AceDefaultOptions1, uint options2 = PlayerOptionTable.DefaultWord2)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        Describe(handler!, options1, options2);
        rig.Frame();
        return (rig, screen, handler!);
    }

    private static void Describe(IInboundMessageHandler handler, uint options1, uint options2) =>
        handler.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), new PlayerDescriptionMsg
        {
            Options1 = options1,
            Options2 = options2,
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(25, 10),
        });

    // The player's own create first: the reducer holds other creates until the player is known.
    private static void EnterPlayer(IInboundMessageHandler handler)
    {
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        handler.OnPlayerCreate(context, new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        handler.OnCreateObject(context, ReducerHarness.Create(ReducerHarness.PlayerGuid, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Tester"), isUpdate: false);
    }

    private static void Create(IInboundMessageHandler handler, uint guid, string name, ushort? stack = null, string? plural = null, uint flags = 0)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD, 12, 20), name: name);
        handler.OnCreateObject(new InboundContext(0, MessageQueue.SmartBox, 0), basis with { Weenie = basis.Weenie with { StackSize = stack, PluralName = plural, ObjectDescriptionFlags = flags } }, isUpdate: false);
    }

    private static OptionEffectsController Controller(GamePlayScreen screen) =>
        screen.PanelControllers!.ControllersOf(GameOptionsPanel.PanelId).OfType<OptionEffectsController>().Single();

    [RequiresLocalDatsFact]
    public void The_controller_serves_the_options_page_resolves_the_keys_and_the_world_keys_alone_register_the_toggle_map()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        var controller = Controller(screen);
        Assert.Equal(GameOptionsPanel.PanelId, controller.PanelId);
        Assert.Single(rig.Manager.Input.InputMaps, static m => m.InputMapId == PlayerOptionTable.ToggleInputMap && m.Callback is Lifestone.Client.RetailUi.Panels.GameWorldKeys); // S04's world keys are the map's one sink
        Assert.True(controller.Toggles.TryToggle(PlayerOptionTable.ToggleRun.ToggleAction)); // handled (the rig's stand-in refuses the send itself: no world part)
        Assert.Equal(1, controller.Toggles.Toggles);
        Assert.Contains(rig.Log.Lines, static l => l.Contains("the toggle key 0x1000007B flipped ToggleRun", StringComparison.Ordinal));
        Assert.Equal("blat", controller.FilterLine("blat")); // FilterLanguage is off by default
        Assert.Equal(0, controller.Filtered);
    }

    [RequiresLocalDatsFact]
    public void The_language_filter_runs_only_with_the_option_and_names_the_missing_table_once()
    {
        var (rig, screen, _) = EnterGame(options2: PlayerOptionTable.DefaultWord2 | PlayerOptionTable.FilterLanguage.Mask);
        using var _ = rig;
        var controller = Controller(screen);
        Assert.Equal("a line", controller.FilterLine("a line\n")); // the rig has no TabooTable service: unchanged
        controller.FilterLine("again");
        Assert.Equal(2, controller.Filtered);
        Assert.Single(rig.Log.Lines, static l => l.Contains("TODO(s23-taboo-table-missing)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_world_tooltip_names_the_hover_object_and_clears_when_the_option_turns_off()
    {
        var (rig, screen, handler) = EnterGame();
        using var _ = rig;
        var controller = Controller(screen);
        rig.Frame();
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(s23-world-tooltip-hover)", StringComparison.Ordinal)); // the cursor's hover search is the provider
        Assert.Equal(rig.Manager.CursorState.FoundObject, controller.FoundObject!());
        EnterPlayer(handler);
        Create(handler, Chest, "Chest");
        Create(handler, Arrows, "Arrow", stack: 3, plural: "Arrows");
        Assert.True(rig.Session.State.Objects.Contains(Chest));
        var found = Chest;
        controller.FoundObject = () => found;
        rig.Frame();
        Assert.Equal("Chest", controller.TooltipShown);
        Assert.Equal("Chest", screen.SmartBoxViewport!.TooltipText?.Literal);
        found = Arrows;
        rig.Frame();
        Assert.Equal("Arrows", controller.TooltipShown); // a stack above 1: the plural name
        found = 0;
        rig.Frame();
        Assert.Null(controller.TooltipShown);
        const uint hidden = Chest + 0x100;
        Create(handler, hidden, "Hidden", flags: Lifestone.Client.RetailUi.Core.ItemUseRules.DescUiHidden);
        found = Chest;
        rig.Frame();
        found = hidden;
        rig.Frame();
        Assert.Null(controller.TooltipShown); // a UiHidden object counts as nothing found (RecvNotice_SmartBoxObjectFound 0x004E6760)

        found = Chest;
        rig.Frame();
        Describe(handler, StandInPlayerStats.AceDefaultOptions1 & ~PlayerOptionTable.ShowTooltips.Mask, PlayerOptionTable.DefaultWord2);
        rig.Frame();
        Assert.Null(controller.TooltipShown); // cleared at once (retail keeps it until the object changes)
    }

    [RequiresLocalDatsFact]
    public void Retails_flag_keeps_the_name_until_the_object_changes()
    {
        var (rig, screen, handler) = EnterGame(UiRetailGlitches.OptionStaleText);
        using var _ = rig;
        var controller = Controller(screen);
        EnterPlayer(handler);
        Create(handler, Chest, "Chest");
        var found = Chest;
        controller.FoundObject = () => found;
        rig.Frame();
        Describe(handler, StandInPlayerStats.AceDefaultOptions1 & ~PlayerOptionTable.ShowTooltips.Mask, PlayerOptionTable.DefaultWord2);
        rig.Frame();
        Assert.Equal("Chest", controller.TooltipShown);
        found = 0;
        rig.Frame();
        Assert.Null(controller.TooltipShown);
    }
}
