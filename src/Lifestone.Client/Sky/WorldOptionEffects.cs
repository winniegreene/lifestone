using Lifestone.Client.RetailUi.Options;

namespace Lifestone.Client.Sky;

/// <summary>
/// The three character options the sky follows (docs/retail-ui.md section 21.8), as <c>CPlayerModule::OnInitialize</c> (11.6096 0x0059B6A0) applies them at the description and
/// <c>CPlayerModule::OnChanged</c> (0x0059B8F0) on a change: PersistentAtDay (<see cref="SkyDirector.AlwaysDaylight"/>), DisableDistanceFog (<see cref="SkyDirector.FogUserDisabled"/>) and
/// DisableMostWeatherEffects (<c>SmartBox::EnableWeather</c> 0x00451E10: <see cref="SkyObjectTracker.WeatherEnabled"/>, which the command line's <c>--weather=off</c> also turns off).
/// </summary>
public static class WorldOptionEffects
{
    /// <summary>Sets the director from the two option words; <paramref name="weatherFlag"/> is the command line's weather switch.</summary>
    public static void Apply(SkyDirector director, uint options1, uint options2, bool weatherFlag)
    {
        ArgumentNullException.ThrowIfNull(director);
        director.AlwaysDaylight = On(PlayerOptionTable.PersistentAtDay, options1, options2);
        director.FogUserDisabled = On(PlayerOptionTable.DisableDistanceFog, options1, options2);
        director.Objects.WeatherEnabled = weatherFlag && !On(PlayerOptionTable.DisableMostWeatherEffects, options1, options2);
    }

    /// <summary>The three as the log reads them.</summary>
    public static string Describe(SkyDirector director)
    {
        ArgumentNullException.ThrowIfNull(director);
        return $"always daylight {(director.AlwaysDaylight ? "on" : "off")}, distance fog {(director.FogUserDisabled ? "off" : "on")}, weather {(director.Objects.WeatherEnabled ? "on" : "off")}";
    }

    private static bool On(PlayerOptionDef option, uint options1, uint options2) => ((option.Word == 1 ? options1 : options2) & option.Mask) != 0;
}
