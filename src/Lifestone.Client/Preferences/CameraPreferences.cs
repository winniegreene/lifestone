using Lifestone.Client.Camera;

namespace Lifestone.Client.Preferences;

/// <summary>
/// The camera and mouse-look preferences of the Config tab on the chase camera (docs/retail-ui.md section 21.8.1): <c>Camera.Stiffness</c> through <c>CameraSet::SetStiffness</c> (11.6096 0x00457910, from
/// <c>CameraManager::OnStiffnessChanged</c> 0x004565B0), <c>Camera.AdjustmentSpeed</c> (<c>m_rCameraAdjustmentSpeed</c>), <c>Camera.AlignToSlope</c>, and the input manager's mouse look
/// (<c>CInputManager::RegisterPreferences</c>, 0x004319B0): sensitivity, smoothing, inversion and mouse turning.
/// </summary>
public static class CameraPreferences
{
    /// <summary>The preferences' names.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        "Camera.Stiffness", "Camera.AdjustmentSpeed", "Camera.AlignToSlope", "Input.MouseLookSensitivity", "Input.MouseLookSmoothingAmount", "Input.InvertMouseLookYAxis", "Input.UseMouseTurning",
    ];

    /// <summary>Sets every one of them on <paramref name="model"/>.</summary>
    public static void Apply(UserPreferences prefs, ChaseCameraModel model)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        ArgumentNullException.ThrowIfNull(model);
        foreach (var name in Names)
        {
            ApplyOne(prefs, model, name);
        }
    }

    /// <summary>Keeps <paramref name="model"/> following the preferences; dispose to stop.</summary>
    public static IDisposable Follow(UserPreferences prefs, ChaseCameraModel model)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        ArgumentNullException.ThrowIfNull(model);
        return new Follower(prefs, model);
    }

    private static void ApplyOne(UserPreferences prefs, ChaseCameraModel model, string name)
    {
        switch (name)
        {
            case "Camera.Stiffness":
                model.SetStiffness(prefs.GetFloat(name));
                break;
            case "Camera.AdjustmentSpeed":
                model.CameraAdjustmentSpeed = prefs.GetFloat(name);
                break;
            case "Camera.AlignToSlope":
                model.AlignToSlope = prefs.GetBool(name);
                break;
            case "Input.MouseLookSensitivity":
                model.MouseLookSensitivity = prefs.GetFloat(name);
                break;
            case "Input.MouseLookSmoothingAmount":
                model.MouseLookSmoothing = prefs.GetFloat(name);
                break;
            case "Input.InvertMouseLookYAxis":
                model.InvertMouseLookY = prefs.GetBool(name);
                break;
            case "Input.UseMouseTurning":
                model.MouseTurning = prefs.GetBool(name);
                break;
        }
    }

    private sealed class Follower : IDisposable
    {
        private readonly UserPreferences _prefs;
        private readonly ChaseCameraModel _model;

        public Follower(UserPreferences prefs, ChaseCameraModel model)
        {
            _prefs = prefs;
            _model = model;
            prefs.Changed += OnChanged;
        }

        public void Dispose() => _prefs.Changed -= OnChanged;

        private void OnChanged(PreferenceChanged change) => ApplyOne(_prefs, _model, change.Name);
    }
}
