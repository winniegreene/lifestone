using Godot;

namespace Lifestone.Game.Preferences;

/// <summary>
/// The screen brightness (<c>Render.ScreenBrightness</c>, the Config tab's slider; docs/retail-ui.md section 21.8.1). Retail sets the display's gamma ramp (<c>RenderDeviceD3D::SetGamma</c>, 11.6096 0x005A1C80):
/// with the slider's b clamped to -0.2..1, level i of each channel becomes 255 x i x (1 + 2b), clamped, a gain of 0.6 to 3 on every output value. Godot cannot set a ramp, so this full-window layer above
/// everything multiplies the drawn screen by the same gain and clamps it; it is hidden at a gain of exactly 1 (no cost at the default).
/// </summary>
public sealed partial class BrightnessOverlay : CanvasLayer
{
    private const string ShaderCode = """
        shader_type canvas_item;
        uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
        uniform float gain = 1.0;
        void fragment() {
            vec4 c = texture(screen_tex, SCREEN_UV);
            COLOR = vec4(min(c.rgb * gain, vec3(1.0)), 1.0);
        }
        """;

    private readonly ColorRect _rect;
    private readonly ShaderMaterial _material;

    /// <summary>The overlay, hidden.</summary>
    public BrightnessOverlay()
    {
        Name = "BrightnessOverlay";
        Layer = 128;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _rect = new ColorRect { Material = _material, MouseFilter = Control.MouseFilterEnum.Ignore };
        _rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_rect);
        Visible = false;
    }

    /// <summary>The gain now (1: hidden).</summary>
    public float Gain { get; private set; } = 1f;

    /// <summary>The gain of a slider value (<c>SetGamma</c>: 1 + 2 x clamp(b, -0.2, 1)).</summary>
    public static float GainOf(float brightness) => 1f + (2f * Math.Clamp(brightness, -0.2f, 1f));

    /// <summary>Shows the slider value <paramref name="brightness"/>.</summary>
    public void SetBrightness(float brightness)
    {
        Gain = GainOf(brightness);
        _material.SetShaderParameter("gain", Gain);
        Visible = Gain != 1f;
    }
}
