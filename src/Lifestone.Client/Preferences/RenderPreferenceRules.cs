using Lifestone.Client.Objects;
using Lifestone.Data.Models;

namespace Lifestone.Client.Preferences;

/// <summary>The texture filter the Config tab's <c>Render.TextureFiltering</c> chooses.</summary>
/// <param name="Choice">The preference's value: 0 Bilinear, 1 Trilinear, 2 Sharp, 3 Anisotropic.</param>
/// <param name="PointMip">The mip filter is POINT, so one level is sampled (Bilinear).</param>
/// <param name="MipBias">The mip LOD bias every sampler draws at (Sharp's -1.4, else 0).</param>
/// <param name="Anisotropic">The min and mag filters are ANISOTROPIC at the device's highest anisotropy.</param>
public readonly record struct TextureFilterRule(uint Choice, bool PointMip, float MipBias, bool Anisotropic);

/// <summary>
/// What the Config tab's graphics and texture preferences do to the world as <c>Render::UpdateFromPreferences</c> (11.6096 0x0054E460; 11.4186 0x0054D850) applies them each frame
/// (docs/retail-ui.md section 21.8.1, the effects table). Pure: the Godot side turns these into shader globals, the streaming radius and the degrade settings.
/// </summary>
public static class RenderPreferenceRules
{
    /// <summary>The mip LOD bias of the Sharp filter (<c>RenderDeviceD3D::BeginScene</c>, 11.6096 0x005A0D90, sets every sampler's bias to -1.4 while <c>TextureFiltering</c> is 2).</summary>
    public const float SharpMipBias = -1.4f;

    /// <summary>
    /// The halvings of the merged landscape texture for a <c>Render.LandscapeTextureDetail</c> value (VeryHigh 0 to VeryLow 4): the scale is value - 1 floored at 0 (<c>ImgTex::fLandTextureScale</c>), and the
    /// landscape shifts its <c>base_tex_size</c> by <c>ImageShift[scale]</c>, the table { 0, 1, 2, 4, 8 } (acclient.c:40343; <c>CLandBlockStruct</c>'s texture size, acclient.c:306252). So Medium halves once
    /// and VeryLow shifts by 4.
    /// </summary>
    public static int LandscapeTextureShift(uint value) => ImageShift[Scale(value)];

    /// <summary>
    /// The halvings of a surface's texture (objects, buildings, cells, the sky) for a <c>Render.EnvironmentTextureDetail</c> value: the scale is value - 1 floored at 0 (<c>ImgTex::fClipmapTextureScale</c>,
    /// <c>fRGBATextureScale</c> and <c>fIndexedTextureScale</c>), and <c>ImgTex::CreateD3DTexture</c> (11.6096 0x0053FB10) shifts each side by it directly, never below <see cref="MinTextureSize"/>.
    /// </summary>
    public static int SurfaceTextureShift(uint value) => Scale(value);

    /// <summary>
    /// Whether retail draws a two-level SurfaceTexture's high-resolution level 0 for a <c>Render.EnvironmentTextureDetail</c> value, with <c>client_highres.dat</c> present: only at VeryHigh, 0.
    /// <c>Render::ShouldDropHighDetail</c> (11.6096 0x0054D310) is true while the value is not 0, and <c>ImgTex::GetSurfaceDID</c> (0x0053FE40) then takes level 1, the portal's (docs/textures.md
    /// section 4). Lifestone draws level 0 at every value, so it differs from High down.
    /// </summary>
    public static bool RetailDrawsHighResLevel(uint environmentDetail) => environmentDetail == 0;

    /// <summary>The smallest side a halved texture keeps (<c>ImgTex::min_tex_size</c> = 8, acclient.c:45327), unless the texture is smaller to begin with.</summary>
    public const int MinTextureSize = 8;

    /// <summary>
    /// The filter of a <c>Render.TextureFiltering</c> value as <c>RenderDeviceD3D::SetSamplerFilterMode</c> (11.6096 0x005A4460) applies it to every LINEAR sampler: Bilinear turns the mip filter to POINT,
    /// Anisotropic turns the min and mag filters to ANISOTROPIC (<c>SetDefaultD3DStates</c>, 0x005A4910, sets the device's highest anisotropy), and Sharp keeps trilinear at <see cref="SharpMipBias"/>.
    /// A value past Anisotropic draws as Trilinear.
    /// </summary>
    public static TextureFilterRule FilterOf(uint value) => value switch
    {
        0 => new(0, PointMip: true, MipBias: 0f, Anisotropic: false),
        2 => new(2, PointMip: false, MipBias: SharpMipBias, Anisotropic: false),
        3 => new(3, PointMip: false, MipBias: 0f, Anisotropic: true),
        _ => new(1, PointMip: false, MipBias: 0f, Anisotropic: false),
    };

    /// <summary>
    /// A sharp creature view's own bias (<c>CreatureMode::Render</c>, 11.6096 0x00452A10): it sets -1.4 only while the filter is Bilinear or Trilinear; under Sharp every view already draws at -1.4, and under
    /// Anisotropic a sharp view draws at the global bias, 0.
    /// </summary>
    public static float SharpViewMipBias(TextureFilterRule filter) => filter.Choice < 2 ? SharpMipBias : filter.MipBias;

    /// <summary>The landscape's draw radius for a <c>Render.LandscapeDrawDistance</c> value: the value is <c>mid_radius</c> itself (3, 5, 8, 11, 15 or 25), which <c>SmartBox::set_mid_radius</c> (0x004531C0) gives the landscape.</summary>
    public static int DrawRadius(uint value) => (int)value;

    /// <summary>
    /// The degrade settings the objects draw at (<c>GfxObjDegradeInfo::get_degrade</c>, 11.6096 0x0051EFC0): with automatic degrades the bias is <c>Render::deg_mul</c>, which Lifestone holds at its steady
    /// state (<see cref="DegradeSelector.SteadyStateBias"/>, the frame-rate controller's value above 25 frames a second); without, the player's bias (<c>Render.GraphicsPerformance</c>, -1 to 1,
    /// <c>Render::s_rUserSuppliedDegradeBias</c>). The degrade distance is subtracted from every distance either way. The objects' own-distance threshold follows <c>deg_mul</c> alone
    /// (<c>Render::SetDegradeLevelInternal</c>, 0x0054CFD0); with automatic degrades the settings equal <see cref="ObjectLodSettings.Retail"/> at the default distance.
    /// <para>Without automatic degrades the threshold is Lifestone's choice, the steady state's (50 m for objects): retail's <c>Render::CalcDegLevel</c> (11.4186 0x0054CAF0; not in the 11.6096 map) runs its controller only while
    /// <c>Render::auto_update_deg_mul</c> holds, so <c>deg_mul</c> and the threshold stay where they last were, and at a start with automatic degrades already off they stay at their zero start.</para>
    /// </summary>
    public static ObjectLodSettings DegradesOf(bool automatic, float userBias, float degradeDistance) =>
        new(automatic ? DegradeSelector.SteadyStateBias : Math.Clamp(userBias, -1f, 1f), Math.Max(0f, degradeDistance)) { ObjectBias = automatic ? null : DegradeSelector.SteadyStateBias };

    private static readonly int[] ImageShift = [0, 1, 2, 4, 8];

    private static int Scale(uint value) => value == 0 ? 0 : (int)Math.Min(value - 1, 4u);
}
