namespace Lifestone.Client.RetailUi.CharacterCreation;

/// <summary>
/// The view constants of retail's creature mode (the 3D views of character creation, the paperdoll and the barber), engine-agnostic (retail-gap slice S16, docs/retail-ui.md section 23.5).
/// </summary>
/// <remarks>
/// <para>
/// <b>Field of view.</b> <c>CreatureMode::CreatureMode</c> (11.6096 0x00454430) sets <c>m_fFOVRadians</c> to π/4 (the float 0x3F490FDB) and <c>m_bUseSmartboxFOV</c> off; only portal space calls <c>UseSmartboxFOV</c>,
/// so every other creature view draws at π/4 whatever the player's own field of view is. <c>CreatureMode::Render</c> (0x00452A10) hands it to <c>Render::SetFOVRad</c> (0x0054BEE0), whose D3D renderer
/// (<c>PrimD3DRender::SetFOVInternal</c>, 0x0059BB50) builds the projection with <c>D3DXMatrixPerspectiveFovLH</c>: the angle is the vertical one.
/// </para>
/// <para>
/// <b>Sharp mode.</b> <c>CreatureMode::UseSharpMode</c> (0x004523D0) marks a view sharp; <c>CreatureMode::Render</c> then draws it with every sampler's mip LOD bias at -1.4
/// (<c>RenderDeviceD3D::SetMipmapLODBiasForAllSamplers</c>, 0x005A0D60; with TextureFiltering 2 <c>RenderDeviceD3D::BeginScene</c>, 0x005A0D90, already sets -1.4 for every sampler). The sharp views are the
/// paperdoll's (<c>gmPaperDollUI::PostInit</c> 0x004A56D0), character creation's (<c>gmCG3DView::Initialize</c> 0x004EF3F0) and the barber's (<c>gmBarberUI::InitializePage</c> 0x004E0CD0); the examination
/// window's creature view, if one is drawn, is not.
/// </para>
/// </remarks>
public static class CreatureModeRules
{
    /// <summary>Creature mode's own vertical field of view, π/4 as retail's float (<c>CreatureMode::CreatureMode</c> 0x00454430).</summary>
    public const float FieldOfViewRadians = 0.7853982f;

    /// <summary>The same angle in degrees (45).</summary>
    public const float FieldOfViewDegrees = FieldOfViewRadians * 180f / MathF.PI;

    /// <summary>The mip LOD bias a sharp creature view draws at (<c>CreatureMode::Render</c> 0x00452A10, <c>RenderDeviceD3D::SetMipmapLODBiasForAllSamplers</c> 0x005A0D60).</summary>
    public const float SharpMipBias = -1.4f;
}
