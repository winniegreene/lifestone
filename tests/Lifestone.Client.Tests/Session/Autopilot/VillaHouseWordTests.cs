using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Housing;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The settings key <c>villa_house</c>: the one villa a character buys, or any (docs/session.md section 220). What it does to the purchase is proved in <c>VillaHouseTests</c> and <c>VillaClimbTests</c>.</summary>
public sealed class VillaHouseWordTests
{
    private const string Without = "[Settings]\nplays_as = climber\n";

    private static AutopilotSettingsRead Read(string word) => AutopilotSettingsFile.Parse(Without + $"villa_house = {word}\n");

    private static string Rewritten(string text) => AutopilotSettingsFile.Write(text, AutopilotSettingsFile.Parse(text).Settings);

    [Fact]
    public void The_key_reads_any_or_a_villa_the_facts_hold_and_refuses_another_by_name()
    {
        Assert.Null(new AutopilotSettings().VillaHouse);
        Assert.Null(AutopilotSettingsFile.Parse(Without).Settings.VillaHouse);
        Assert.Equal((0, null), (Read("Any").Problems.Count, Read("Any").Settings.VillaHouse));
        Assert.All(VillaFacts.Houses, h => Assert.Equal((0, h.HouseId), (Read($"{h.HouseId}").Problems.Count, Read($"{h.HouseId}").Settings.VillaHouse)));

        foreach (var word in new[] { "1424", "none", "0x58E", "01422" }) // 1424 is the third at Mire Hill: the facts do not hold it
        {
            var problem = Assert.Single(Read(word).Problems);
            Assert.Equal((3, AutopilotSettingsProblemKind.NotAWord), (problem.Line, problem.Kind));
            Assert.Contains("villa_house is one of any | 1422 | 1423 | 1425 | 1426", problem.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_line_is_written_where_it_says_something_and_kept_where_a_file_has_it()
    {
        Assert.DoesNotContain("\nvilla_house", Rewritten(Without), StringComparison.Ordinal); // her file gains no line
        Assert.DoesNotContain("\nvilla_house", AutopilotSettingsFile.Write(null, new AutopilotSettings()), StringComparison.Ordinal);
        Assert.Contains("\r\nvilla_house = 1422\r\n", AutopilotSettingsFile.Write(null, new AutopilotSettings { VillaHouse = 1422 }), StringComparison.Ordinal);
        Assert.Contains("\nvilla_house = any\n", Rewritten(Without + "villa_house = any\n"), StringComparison.Ordinal);

        var note = AutopilotSettingsFile.Template.Split("\r\n").Single(l => l.StartsWith("; villa_house: ", StringComparison.Ordinal)); // a new file has the note
        Assert.StartsWith("; villa_house: any | 1422 | 1423 | 1425 | 1426. ", note, StringComparison.Ordinal);

        var edited = AutopilotSettingsFile.Edit(Without, "Settings", "villa_house", "1422", null);
        Assert.Null(edited.Refusal);
        Assert.Contains("villa_house = 1422", edited.Text, StringComparison.Ordinal);
        Assert.NotNull(AutopilotSettingsFile.Edit(Without, "Settings", "villa_house", "1424", null).Refusal);
    }

    /// <summary>The first file of every character: the swordsman's alone names a villa, the one beside Qwinnie's.</summary>
    [Fact]
    public void Only_the_swordsmans_first_file_names_a_villa()
    {
        Assert.All(new[] { AutopilotSettingsFile.First(), AutopilotSettingsFile.FirstClimber(), AutopilotSettingsFile.FirstTestClimber() }, s => Assert.Null(s.VillaHouse));
        Assert.Equal(1422u, AutopilotSettingsFile.FirstSwordsman().VillaHouse);
        Assert.Equal("1422", AutopilotSettingsFile.SettingText(AutopilotSettingsFile.FirstSwordsman(), "villa_house"));
    }

    /// <summary>The key is read in play: a line written while the autopilot runs counts from the next look at the villa.</summary>
    [Fact]
    public void The_key_is_read_in_play_and_not_only_at_the_start() => Assert.False(AutopilotSettingsFile.OptionalRows.Single(r => r.Key == "villa_house").AtStart);
}
