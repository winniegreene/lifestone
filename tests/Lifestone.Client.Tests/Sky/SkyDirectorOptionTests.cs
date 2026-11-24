using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Sky;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Sky;

namespace Lifestone.Client.Tests.Sky;

/// <summary>
/// The sky's three character options (docs/retail-ui.md section 21.8): PersistentAtDay lights the landscape as at day fraction 0.5 and refreshes at once (<c>LScape::SetDay</c> 11.6096 0x00505D40,
/// <c>set_landscape_lighting</c> 0x00505F30), DisableDistanceFog turns the fog off at the next fog tick (<c>LScape::UseTime</c> 0x005062E0), and <see cref="WorldOptionEffects"/> maps the words.
/// </summary>
public sealed class SkyDirectorOptionTests(SkyDatsFixture fixture) : IClassFixture<SkyDatsFixture>
{
    private double At(double dayFraction) => Lifestone.Client.Navigation.GoldenViewpoints.GameTimeFor(new(dayFraction, 0), fixture.Sky);

    [RequiresDatsFact]
    public void Always_daylight_lights_midnight_as_noon_at_once_and_lets_go_at_the_next_refresh()
    {
        var director = new SkyDirector(fixture.Sky) { ForcedDayGroup = 0 };
        var midnight = At(0.02);
        var dark = director.Update(midnight, 10.0).Lighting;
        director.AlwaysDaylight = true;
        var lit = director.Update(midnight, 10.0); // the same paused clock: only the forced refresh relights
        Assert.True(lit.LightingChanged);
        Assert.Equal(SkyEvaluator.GetLighting(lit.DayGroup, SkyDirector.DaylightDayFraction), lit.Lighting);
        Assert.NotEqual(dark, lit.Lighting);
        Assert.Equal(fixture.Sky.Calendar.DayFractionAt(midnight), lit.TimeOfDay, 5); // the time of day keeps the real time

        director.AlwaysDaylight = false;
        Assert.Equal(dark, director.Update(midnight, 10.0).Lighting);
    }

    [RequiresDatsFact]
    public void The_fog_switch_turns_the_fog_off_at_the_next_fog_tick_keeping_its_range()
    {
        var director = new SkyDirector(fixture.Sky) { ForcedDayGroup = 0 };
        var night = At(0.08);
        var fogged = director.Update(night, 0.0).Fog;
        Assert.True(fogged.Enabled);
        director.FogUserDisabled = true;
        Assert.True(director.Update(night + 0.1, 0.1).Fog.Enabled); // within the tick: not yet
        var off = director.Update(night + 1.0, 1.0).Fog;
        Assert.False(off.Enabled);
        Assert.Equal(fogged.End, off.End);

        director.FogUserDisabled = false;
        Assert.True(director.Update(night + 2.0, 2.0).Fog.Enabled);
    }

    [RequiresDatsFact]
    public void The_words_set_the_three_and_the_command_line_weather_switch_still_wins()
    {
        var director = new SkyDirector(fixture.Sky);
        WorldOptionEffects.Apply(director, PlayerOptionTable.DefaultWord1, PlayerOptionTable.DefaultWord2, weatherFlag: true);
        Assert.Equal((false, false, true), (director.AlwaysDaylight, director.FogUserDisabled, director.Objects.WeatherEnabled)); // retail's defaults change nothing

        var one = PlayerOptionTable.DefaultWord1 | PlayerOptionTable.DisableMostWeatherEffects.Mask;
        var two = PlayerOptionTable.DefaultWord2 | PlayerOptionTable.PersistentAtDay.Mask | PlayerOptionTable.DisableDistanceFog.Mask;
        WorldOptionEffects.Apply(director, one, two, weatherFlag: true);
        Assert.Equal((true, true, false), (director.AlwaysDaylight, director.FogUserDisabled, director.Objects.WeatherEnabled));
        Assert.Equal("always daylight on, distance fog off, weather off", WorldOptionEffects.Describe(director));

        WorldOptionEffects.Apply(director, PlayerOptionTable.DefaultWord1, PlayerOptionTable.DefaultWord2, weatherFlag: false);
        Assert.False(director.Objects.WeatherEnabled); // --weather=off
    }
}
