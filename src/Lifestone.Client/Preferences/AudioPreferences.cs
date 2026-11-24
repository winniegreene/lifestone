using Lifestone.Client.Audio;

namespace Lifestone.Client.Preferences;

/// <summary>
/// The sound preferences of the Config tab as <see cref="AudioLevels"/> (docs/retail-ui.md section 21.8.1; <c>SoundManager::InitPrefs</c>, 11.6096 0x00551000, registers the variables these name).
/// </summary>
public static class AudioPreferences
{
    /// <summary>The preferences' names.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        "Sound.SoundFeatures", "Sound.SoundDisabled", "Sound.SoundVolume", "Sound.AmbientSoundDisabled", "Sound.AmbientSoundVolume", "Sound.InterfaceSoundDisabled", "Sound.InterfaceSoundVolume",
        "Sound.PlaySoundOnlyWhenActive",
    ];

    /// <summary>
    /// The levels the preferences give. The three <c>...Disabled</c> preferences are "enabled" flags despite their names (each sets its category's <c>..._enabled</c>). <paramref name="retailInterfaceVolume"/>
    /// and <paramref name="retailAmbientVolume"/> restore glitches G1 and G2; <paramref name="playOnlyWhenActive"/> overrides the preference (an automated run keeps it off).
    /// </summary>
    public static AudioLevels LevelsOf(UserPreferences prefs, bool retailInterfaceVolume = false, bool retailAmbientVolume = false, bool? playOnlyWhenActive = null)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        return new AudioLevels(
            prefs.GetFloat("Sound.SoundVolume"),
            EffectsEnabled: prefs.GetBool("Sound.SoundDisabled"),
            InterfaceEnabled: prefs.GetBool("Sound.InterfaceSoundDisabled"),
            Mono: prefs.GetChoice("Sound.SoundFeatures") == 1,
            PlayOnlyWhenActive: playOnlyWhenActive ?? prefs.GetBool("Sound.PlaySoundOnlyWhenActive"))
        {
            AmbientEnabled = prefs.GetBool("Sound.AmbientSoundDisabled"),
            AmbientVolume = prefs.GetFloat("Sound.AmbientSoundVolume"),
            InterfaceVolume = prefs.GetFloat("Sound.InterfaceSoundVolume"),
            InterfaceFollowsEffects = retailInterfaceVolume,
            AmbientVolumeTwice = retailAmbientVolume,
        };
    }

    /// <summary>True when <paramref name="name"/> is one of the sound preferences.</summary>
    public static bool IsSound(string name) => name.StartsWith("Sound.", StringComparison.OrdinalIgnoreCase);
}
