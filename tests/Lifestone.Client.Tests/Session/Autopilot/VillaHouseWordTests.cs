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

    /// <summary>
    /// A swordsman's file wants his one villa whatever becomes of its own line: left out, as in a file older than the key, or refused, and wherever the role's line stands. Only a good line of his asks for another. The same lines in
    /// the war mage's file, or in one with no role, read as they always did.
    /// </summary>
    [Fact]
    public void A_swordsmans_file_with_no_good_line_wants_his_own_villa_and_no_other()
    {
        static AutopilotSettingsRead Lines(params string[] lines) => AutopilotSettingsFile.Parse("[Settings]\n" + string.Join('\n', lines) + "\n");

        Assert.Equal((0, 1422u), (Lines("plays_as = fighter").Problems.Count, Lines("plays_as = fighter").Settings.VillaHouse));
        Assert.Equal(1422u, Lines("villa = on", "plays_as = fighter").Settings.VillaHouse);
        foreach (var refused in new[] { "1424", "none", "1 422", "1422.", "" })
        {
            foreach (var read in new[] { Lines("plays_as = fighter", $"villa_house = {refused}"), Lines($"villa_house = {refused}", "plays_as = fighter") })
            {
                Assert.Equal((1, 1422u), (read.Problems.Count, read.Settings.VillaHouse)); // the line is named as kept out, and nothing it might have meant is guessed
            }
        }

        Assert.Null(Lines("plays_as = fighter", "villa_house = any").Settings.VillaHouse);
        Assert.Null(Lines("villa_house = any", "plays_as = fighter").Settings.VillaHouse);
        Assert.Equal(1423u, Lines("plays_as = fighter", "villa_house = 1423").Settings.VillaHouse);
        Assert.All(new[] { "plays_as = climber", "plays_as = other", "; plays_as = fighter", "villa = on" }, role =>
        {
            Assert.Null(Lines(role).Settings.VillaHouse);
            Assert.Null(Lines(role, "villa_house = 1424").Settings.VillaHouse);
        });
    }

    /// <summary>What the steer desk writes into a swordsman's file that has no line for his villa: another key's edit puts his villa in it by its number, and his asking for any stands in it.</summary>
    [Fact]
    public void An_edit_of_a_swordsmans_file_names_his_villa_or_the_any_he_asks_for()
    {
        const string kept = "[Settings]\nplays_as = fighter\nvilla = off\n";
        static AutopilotSettingsEdit Set(string text, string key, string value) => AutopilotSettingsFile.Edit(text, "Settings", key, value, null);

        var on = Set(kept, "villa", "on").Text!;
        Assert.Contains("\nvilla_house = 1422\n", on, StringComparison.Ordinal);
        Assert.Equal((true, 1422u), (AutopilotSettingsFile.Parse(on).Settings.Villa, AutopilotSettingsFile.Parse(on).Settings.VillaHouse));

        foreach (var text in new[] { kept, on })
        {
            var any = Set(text, "villa_house", "any").Text!;
            Assert.Contains("\nvilla_house = any\n", any, StringComparison.Ordinal);
            Assert.Null(AutopilotSettingsFile.Parse(any).Settings.VillaHouse);
            Assert.Null(AutopilotSettingsFile.Parse(Set(any, "villa", "on").Text).Settings.VillaHouse); // and the next edit keeps it
        }
    }

    /// <summary>The key is read in play: a line written while the autopilot runs counts from the next look at the villa.</summary>
    [Fact]
    public void The_key_is_read_in_play_and_not_only_at_the_start() => Assert.False(AutopilotSettingsFile.OptionalRows.Single(r => r.Key == "villa_house").AtStart);
}
