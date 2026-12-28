using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The settings file's <c>own_buffs</c>: every role casts its own buffs until its file says off, and the policy then names the file as the why (<see cref="CharacterPolicy.NoOwnBuffs"/>).</summary>
public sealed class OwnBuffsKeyTests
{
    private const string Without = "[Settings]\nplays_as = fighter\n";

    [Theory]
    [InlineData("climber", null, true)]
    [InlineData("fighter", null, true)]
    [InlineData("other", null, true)]
    [InlineData("fighter", "On", true)]
    [InlineData("fighter", "OFF", false)]
    [InlineData("climber", "off", false)]
    public void A_character_casts_its_own_buffs_until_its_file_says_off(string playsAs, string? word, bool on)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {playsAs}\n{(word is null ? string.Empty : $"own_buffs = {word}\n")}");

        Assert.Empty(read.Problems);
        Assert.Equal(on, read.Settings.OwnBuffs);
        Assert.Equal(on ? null : "no buff pass of its own: the settings file says own_buffs = off", CharacterPolicy.Of(read.Settings).NoOwnBuffs);
    }

    [Fact]
    public void With_no_file_he_casts_them_and_another_word_is_a_problem_by_name()
    {
        Assert.Null(CharacterPolicy.Other.NoOwnBuffs);
        Assert.Null(CharacterPolicy.Of(new AutopilotSettings()).NoOwnBuffs);

        var bad = AutopilotSettingsFile.Parse(Without + "own_buffs = maybe\n");
        Assert.Equal((3, AutopilotSettingsProblemKind.NotAWord), (Assert.Single(bad.Problems).Line, bad.Problems[0].Kind));
        Assert.True(bad.Settings.OwnBuffs);
    }

    [Fact]
    public void The_line_is_written_where_it_says_something_and_kept_where_a_file_has_it()
    {
        static string Rewritten(string text) => AutopilotSettingsFile.Write(text, AutopilotSettingsFile.Parse(text).Settings);

        Assert.DoesNotContain("\nown_buffs", Rewritten(Without), StringComparison.Ordinal);
        var made = AutopilotSettingsFile.Write(null, new AutopilotSettings());
        Assert.DoesNotContain("\nown_buffs", made, StringComparison.Ordinal);
        Assert.Contains("\n; own_buffs: on | off.", made, StringComparison.Ordinal); // a new file has the note
        Assert.Contains("\nown_buffs = off\r\n", AutopilotSettingsFile.Write(null, new AutopilotSettings { OwnBuffs = false }), StringComparison.Ordinal);
        Assert.Contains("\nown_buffs = on\n", Rewritten(Without + "own_buffs = on\n"), StringComparison.Ordinal);

        var edited = AutopilotSettingsFile.Edit(Without, "Settings", "own_buffs", "off", null);
        Assert.Null(edited.Refusal);
        Assert.Contains("own_buffs = off", edited.Text, StringComparison.Ordinal);
    }
}
