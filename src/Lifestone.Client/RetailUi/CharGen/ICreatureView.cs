using System.Numerics;
using Lifestone.Client.Avatars;
using Lifestone.Client.Effects;

namespace Lifestone.Client.RetailUi.CharacterCreation;

/// <summary>
/// A creature in a viewport element's hole, engine-agnostic: what the Godot layer's binder (<c>CharGenViewportBinder</c>) draws through the portal track's creature-mode view. Character creation's
/// <see cref="Cg3DViewModel"/> and the paperdoll's <c>PaperDollFigure</c> (M3 2.2 b4) are the two; both are a <see cref="CreaturePreview"/> with a camera and a version that changes whenever anything
/// drawn changed.
/// </summary>
public interface ICreatureView
{
    /// <summary>Changes whenever anything the host draws changed: the creature, its pose, the camera, the heading.</summary>
    int Version { get; }

    /// <summary>The posed creature, or null while there is none.</summary>
    CreaturePreview? Preview { get; }

    /// <summary>The camera's position, in AC space (<c>m_vectPosition</c>).</summary>
    Vector3 CameraPosition { get; }

    /// <summary>The camera's direction as retail's <c>CreatureMode::SetCameraDirection_Degrees</c> takes it.</summary>
    Vector3 CameraDirection { get; }

    /// <summary>The backdrop's parts, posed at the origin; empty when there is none.</summary>
    ReadOnlySpan<PartDraw> BackdropDraws { get; }

    /// <summary>The backdrop's Setup, or 0.</summary>
    uint BackdropSetupId { get; }

    /// <summary>The view's vertical field of view in radians: creature mode's own π/4 (<see cref="CreatureModeRules.FieldOfViewRadians"/>) unless a view says otherwise (only portal space uses the SmartBox's).</summary>
    float FieldOfViewRadians => CreatureModeRules.FieldOfViewRadians;

    /// <summary>True for a sharp view (<c>CreatureMode::UseSharpMode</c>): its surfaces draw at mip LOD bias <see cref="CreatureModeRules.SharpMipBias"/>.</summary>
    bool SharpMode => false;

    /// <summary>
    /// The translucency every part of <see cref="Preview"/> draws with (<c>CPartArray::SetTranslucencyInternal</c>; <see cref="PartTranslucencyRules"/>): 0 opaque, 1 not drawn, anything between a part
    /// material of alpha 1 − t. 0 unless a view copies one.
    /// </summary>
    float Translucency => 0f;

    /// <summary>
    /// The selection lighting of part <paramref name="part"/> of <see cref="Preview"/> (<c>CPhysicsPart::SetLighting</c>, 11.6096 0x0050EED0: the part's material with its emissive and diffuse replaced), or false when the
    /// part draws with its own material.
    /// </summary>
    bool TryGetPartLighting(int part, out float luminosity, out float diffuse)
    {
        luminosity = 0f;
        diffuse = 1f;
        return false;
    }
}
