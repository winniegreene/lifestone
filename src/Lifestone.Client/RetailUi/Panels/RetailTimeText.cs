using System.Globalization;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The retail client's wall-clock dates: <c>localtime</c> then <c>strftime("%c")</c>, as the character information's birth date (<c>gmCharacterInfoUI::UpdatePlayerBirthAgeDeaths</c>) and the house tab's times
/// (<c>HouseSystem::ConvertTime</c>, 11.6096 0x005BC3F0) write them. The client sets the "English" locale at start (<c>gmClient::Init</c>, 11.6096 0x004049A0, pushes the string at 0x00794BB8 to <c>setlocale</c>
/// with category 0), and that locale's <c>%c</c> is its short date, a space and its time: <see cref="Format"/> (Windows' English (United States) defaults; a regional-settings override on the machine, which the
/// C runtime might follow, is not). docs/retail-ui.md section 23.15.1.
/// </summary>
public static class RetailTimeText
{
    /// <summary>The English locale's <c>%c</c>: its short date and its time.</summary>
    public const string Format = "M/d/yyyy h:mm:ss tt";

    /// <summary>The local time of <paramref name="time"/> (Unix seconds, as the client's 32-bit integer) in <paramref name="zone"/>, in <see cref="Format"/>; empty for a negative time (<c>localtime</c> has none).</summary>
    public static string Local(int time, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (time < 0)
        {
            return string.Empty;
        }

        return TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(time), zone).ToString(Format, CultureInfo.InvariantCulture);
    }
}
