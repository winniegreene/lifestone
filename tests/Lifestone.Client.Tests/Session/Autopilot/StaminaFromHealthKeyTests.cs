using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The settings file's <c>stamina_from_health</c>: a role that casts nothing in the field turns health into stamina until its file says off (<see cref="SecondWind.On"/>).</summary>
public sealed class StaminaFromHealthKeyTests
{
    private const string Without = "[Settings]\nplays_as = fighter\n";

    [Theory]
    [InlineData("fighter", null, true)]
    [InlineData("fighter", "On", true)]
    [InlineData("fighter", "OFF", false)]
    [InlineData("climber", null, false)]
    [InlineData("climber", "on", false)] // her spells have the mana, and she has no kit to repay the health with
    [InlineData("other", "on", false)]
    public void The_swordsman_does_it_until_his_file_says_off(string playsAs, string? word, bool does)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {playsAs}\n{(word is null ? string.Empty : $"stamina_from_health = {word}\n")}");

        Assert.Empty(read.Problems);
        Assert.Equal(does, SecondWind.On(CharacterPolicy.Of(read.Settings)));
    }

    [Fact]
    public void The_line_is_written_where_it_says_something_and_kept_where_a_file_has_it()
    {
        static string Rewritten(string text) => AutopilotSettingsFile.Write(text, AutopilotSettingsFile.Parse(text).Settings);

        var bad = AutopilotSettingsFile.Parse(Without + "stamina_from_health = maybe\n");
        Assert.Equal((3, AutopilotSettingsProblemKind.NotAWord), (Assert.Single(bad.Problems).Line, bad.Problems[0].Kind));
        Assert.True(bad.Settings.StaminaFromHealth);

        Assert.DoesNotContain("\nstamina_from_health", Rewritten(Without), StringComparison.Ordinal);
        Assert.Contains("\n; stamina_from_health: on | off.", AutopilotSettingsFile.Write(null, new AutopilotSettings()), StringComparison.Ordinal);
        Assert.Contains("\nstamina_from_health = off\r\n", AutopilotSettingsFile.Write(null, new AutopilotSettings { StaminaFromHealth = false }), StringComparison.Ordinal);
        Assert.Contains("\nstamina_from_health = on\n", Rewritten(Without + "stamina_from_health = on\n"), StringComparison.Ordinal);
    }
}
