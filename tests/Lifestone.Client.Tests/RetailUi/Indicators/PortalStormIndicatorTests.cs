using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Tests.RetailUi.Panels;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.RetailUi.Indicators;

/// <summary>
/// The portal storm indicator (<see cref="UiPortalStormIndicator"/>, class 0x10000005) built from its one instance in the dats (element 0x100000F1 of layout 0x21000015), and the shell's
/// driver of it (<see cref="PortalStormNotices"/>): lit by a level above 0 for 120 s, ghosted by 0; the end-of-retail shell has none, and the storm's line still reaches the spew box
/// (docs/retail-ui.md section 23.23).
/// </summary>
public sealed class PortalStormIndicatorTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint IndicatorsLayout = 0x21000015;
    private const uint IndicatorsRoot = 0x100000F0;

    private static UiElement Indicators(SupportPagesRig rig) =>
        rig.Login.Manager.CreateRootElementByDataId(IndicatorsLayout, IndicatorsRoot) ?? throw new Xunit.Sdk.XunitException("layout 0x21000015 has no element 0x100000F0");

    private static void Storm(SupportPagesRig rig, PortalStormStage stage, float extent = 0f)
    {
        rig.Sink.OnPortalStorm(rig.Context, rig.Header(0x02C9u + (uint)stage), new PortalStormEvent(stage, extent));
        rig.Login.Frame();
    }

    [RequiresLocalDatsFact]
    public void The_indicator_is_ghosted_by_default_lit_by_a_level_above_0_and_out_120_seconds_later()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var indicator = Assert.IsType<UiPortalStormIndicator>(Indicators(rig).GetChildRecursive(UiPortalStormIndicator.RetailInstanceId));
        Assert.Equal(UiStateIds.Ghosted, indicator.State);

        indicator.Update(0.4f);
        Assert.True(indicator.Lit);
        Assert.Equal(UiStateIds.Normal, indicator.State);
        rig.Login.Frame(UiPortalStormIndicator.TimeoutSeconds - 1);
        Assert.True(indicator.Lit);
        rig.Login.Frame(1);
        Assert.False(indicator.Lit);
        Assert.Equal(UiStateIds.Ghosted, indicator.State);

        indicator.Update(0.6f);
        indicator.Update(0f);
        Assert.Equal(UiStateIds.Ghosted, indicator.State);
    }

    [RequiresLocalDatsFact]
    public void The_driver_follows_each_stage_and_hears_nothing_once_disposed()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        using var notices = new PortalStormNotices(rig.Login.Session, Indicators(rig), rig.Login.Log);
        var indicator = notices.Indicator!;

        Storm(rig, PortalStormStage.Brewing, 0.4f);
        Assert.True(indicator.Lit);
        Storm(rig, PortalStormStage.Stormed);
        Assert.False(indicator.Lit);
        Storm(rig, PortalStormStage.Imminent, 0.6f);
        Assert.True(indicator.Lit);
        Storm(rig, PortalStormStage.Subsided);
        Assert.False(indicator.Lit);
        Assert.Equal(4, notices.Heard);

        notices.Dispose();
        Storm(rig, PortalStormStage.Brewing, 0.4f);
        Assert.False(indicator.Lit);
        Assert.Equal(4, notices.Heard);
    }

    [RequiresLocalDatsFact]
    public void The_end_of_retail_shell_has_no_indicator_and_the_storms_line_reaches_the_spew_box()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var storm = rig.Controller<GameLinkStatusPage>(GameLinkStatusPage.Page).Storm;
        Assert.Null(storm.Indicator);
        Assert.Contains(rig.Login.Log.Lines, static l => l.Contains("the end-of-retail layout has no portal storm indicator", StringComparison.Ordinal));

        Storm(rig, PortalStormStage.Brewing, 0.4f);
        rig.Login.Frame();
        Assert.Equal(1, storm.Heard);
        Assert.True(rig.Screen.Chat!.Spew!.Contains("This area is getting too crowded - a Portal Storm is brewing."));
    }
}
