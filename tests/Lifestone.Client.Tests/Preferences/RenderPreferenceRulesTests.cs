using Lifestone.Client.Objects;
using Lifestone.Client.Preferences;
using Lifestone.Data.Models;

namespace Lifestone.Client.Tests.Preferences;

/// <summary>What the Config tab's graphics and texture preferences do (<c>Render::UpdateFromPreferences</c>; docs/retail-ui.md section 21.8.1), over the preference table's own choices.</summary>
public sealed class RenderPreferenceRulesTests
{
    [Fact]
    public void Each_texture_detail_choice_halves_the_landscape_by_imageshift_and_a_surface_by_the_scale()
    {
        // Choices VeryLow..VeryHigh store 4..0 (Render_*TextureDetail_Values); the scale is value - 1 floored at 0, High and VeryHigh alike.
        // Retail draws a two-level SurfaceTexture's high-resolution level only at VeryHigh (Render::ShouldDropHighDetail is true for any other value).
        var detail = PreferenceTable.Find("Render.LandscapeTextureDetail")!;
        var table = Enumerable.Range(0, detail.ChoiceCount).Select(i => (detail.FileChoices[i], detail.ChoiceValue(i))).ToArray();
        (string Choice, int Land, int Surface, bool HighRes)[] expected = [("VeryLow", 4, 3, false), ("Low", 2, 2, false), ("Medium", 1, 1, false), ("High", 0, 0, false), ("VeryHigh", 0, 0, true)];
        Assert.Equal(expected.Select(static e => e.Choice), table.Select(static t => t.Item1));
        foreach (var ((choice, value), (_, land, surface, highRes)) in table.Zip(expected))
        {
            Assert.True(land == RenderPreferenceRules.LandscapeTextureShift(value), $"{choice}: landscape");
            Assert.True(surface == RenderPreferenceRules.SurfaceTextureShift(value), $"{choice}: surface");
            Assert.True(highRes == RenderPreferenceRules.RetailDrawsHighResLevel(value), $"{choice}: high-resolution level");
        }

        // Retail's start values: the landscape at Medium is drawn from its half-size merged texture, the surfaces at High in full.
        Assert.Equal(1, RenderPreferenceRules.LandscapeTextureShift((uint)detail.Start));
        Assert.Equal(0, RenderPreferenceRules.SurfaceTextureShift((uint)PreferenceTable.Find("Render.EnvironmentTextureDetail")!.Start));
    }

    [Fact]
    public void Each_filter_choice_sets_the_mip_filter_the_bias_and_the_anisotropy_as_setsamplerfiltermode_and_beginscene_do()
    {
        var filtering = PreferenceTable.Find("Render.TextureFiltering")!;
        Assert.Equal(["Bilinear", "Trilinear", "Sharp", "Anisotropic"], filtering.FileChoices);
        Assert.Equal(new TextureFilterRule(0, PointMip: true, 0f, Anisotropic: false), RenderPreferenceRules.FilterOf(0));
        Assert.Equal(new TextureFilterRule(1, PointMip: false, 0f, Anisotropic: false), RenderPreferenceRules.FilterOf(1));
        Assert.Equal(new TextureFilterRule(2, PointMip: false, -1.4f, Anisotropic: false), RenderPreferenceRules.FilterOf(2));
        Assert.Equal(new TextureFilterRule(3, PointMip: false, 0f, Anisotropic: true), RenderPreferenceRules.FilterOf(3));
        Assert.Equal(RenderPreferenceRules.FilterOf(1), RenderPreferenceRules.FilterOf(7));
        Assert.Equal(RenderPreferenceRules.FilterOf(1), RenderPreferenceRules.FilterOf((uint)filtering.Start)); // retail starts Trilinear

        // A sharp creature view (CreatureMode::Render): its own -1.4 under Bilinear and Trilinear, Sharp's global -1.4, and nothing under Anisotropic.
        Assert.Equal([-1.4f, -1.4f, -1.4f, 0f], Enumerable.Range(0, 4).Select(static i => RenderPreferenceRules.SharpViewMipBias(RenderPreferenceRules.FilterOf((uint)i))));
    }

    [Fact]
    public void The_draw_distance_choice_is_mid_radius_itself()
    {
        var draw = PreferenceTable.Find("Render.LandscapeDrawDistance")!;
        Assert.Equal([3, 5, 8, 11, 15, 25], Enumerable.Range(0, draw.ChoiceCount).Select(i => RenderPreferenceRules.DrawRadius(draw.ChoiceValue(i))));
        Assert.Equal(Lifestone.Client.Streaming.StreamingSettings.RetailDefaultLoadRadius, RenderPreferenceRules.DrawRadius((uint)draw.Start));
    }

    [Fact]
    public void Automatic_degrades_choose_at_deg_mul_and_manual_ones_at_the_player_s_bias_with_the_threshold_at_deg_mul()
    {
        var automatic = RenderPreferenceRules.DegradesOf(automatic: true, userBias: -0.5f, degradeDistance: 50f);
        Assert.Equal((DegradeSelector.SteadyStateBias, 50f, DegradeSelector.ObjectDegradeDistance()), (automatic.Bias, automatic.DegradeDistance, automatic.ObjectDistance));
        Assert.Equal(ObjectLodSettings.Retail, RenderPreferenceRules.DegradesOf(automatic: true, userBias: 0f, degradeDistance: 50f)); // retail's start values change nothing

        var manual = RenderPreferenceRules.DegradesOf(automatic: false, userBias: -0.5f, degradeDistance: 20f);
        Assert.Equal((-0.5f, 20f), (manual.Bias, manual.DegradeDistance));
        Assert.Equal(DegradeSelector.ObjectDegradeDistance(DegradeSelector.SteadyStateBias), manual.ObjectDistance); // Render::SetDegradeLevelInternal reads deg_mul alone

        // The slider's ends hold; a value past them (a hand-edited file) is clamped.
        Assert.Equal((1f, 0f), (RenderPreferenceRules.DegradesOf(false, 3f, -5f).Bias, RenderPreferenceRules.DegradesOf(false, 3f, -5f).DegradeDistance));
        Assert.Equal(-1f, RenderPreferenceRules.DegradesOf(false, -3f, 50f).Bias);
    }
}
