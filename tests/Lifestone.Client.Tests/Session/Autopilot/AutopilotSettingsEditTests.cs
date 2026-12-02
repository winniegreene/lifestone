using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Her settings file changed in play (docs/session.md section 220, "Changed in play"): one line through <see cref="AutopilotSettingsFile.Edit"/>, the catalog's new grounds at the start's save
/// (<see cref="AutopilotSettingsFile.WithCatalog"/>), and the holder that writes and puts the file in force at her safe point (<see cref="AutopilotSettingsLive"/>).
/// </summary>
public sealed class AutopilotSettingsEditTests
{
    private const string Text =
        "; her file\n" +
        "[Settings]\n" +
        "gates = check   ; kept\n" +
        "restock = trip\n" +
        "leave_after_retreats = 0\n" +
        "stop_at_level = none\n" +
        "stop_after_minutes = none\n" +
        "loot = off\n" +
        "buff_bot = on\n" +
        "pick = file\n" +
        "\n" +
        "[Grounds]\n" +
        "tusker-armory = 50-80   ; her ground\n" +
        "tusker-holding = command\n" +
        "\n" +
        "[Items]\n" +
        "Pink Taper = DROP\n" +
        "\n" +
        "[Display]\n" +
        "pc_window = 1920x1080\n" +
        "mac_window = fullscreen\n" +
        "pc_ui_scale = 1\n" +
        "mac_ui_scale = 2\n" +
        "graphics = high\n";

    private static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal) { "tusker-armory", "tusker-holding", "tusker-quarters" };

    /// <summary>Each section's one line: the new value in place with its spacing and comment, every other line as it was; a line taken out; a range given, changed or made a word where its ground stands.</summary>
    [Theory]
    [InlineData("Settings", "restock", "stop", "restock = stop\n", "restock = trip\n")]
    [InlineData("settings", "GATES", "Ignore", "gates = ignore   ; kept\n", "gates = check   ; kept\n")]
    [InlineData("Settings", "leave_after_retreats", "3", "leave_after_retreats = 3\n", "leave_after_retreats = 0\n")]
    [InlineData("Grounds", "tusker-holding", "never", "tusker-holding = never\n", "tusker-holding = command\n")]
    [InlineData("Grounds", "tusker-quarters", "81-126", "tusker-holding = command\ntusker-quarters = 81-126\n", null)]
    [InlineData("Grounds", "tusker-holding", "", null, "tusker-holding = command\n")]
    [InlineData("Grounds", "tusker-holding", "40-49", "tusker-armory = 50-80   ; her ground\ntusker-holding = 40-49\n", "tusker-holding = command\n")]
    [InlineData("Grounds", "tusker-armory", "auto", "tusker-armory = auto   ; her ground\n", "50-80")]
    [InlineData("Grounds", "tusker-armory", "60 - 90", "tusker-armory = 60-90   ; her ground\n", "50-80")]
    [InlineData("Items", "Pink Taper", "KEEP", "Pink Taper = KEEP\n", "Pink Taper = DROP\n")]
    [InlineData("Items", "Some Junk Item", "drop", "Pink Taper = DROP\nSome Junk Item = DROP\n", null)]
    public void One_line_changes_and_every_other_line_stays(string section, string key, string value, string? holds, string? gone)
    {
        var edit = AutopilotSettingsFile.Edit(Text, section, key, value, Known);

        Assert.Null(edit.Refusal);
        var text = edit.Text!;
        if (holds is not null)
        {
            Assert.Contains(holds, text, StringComparison.Ordinal);
        }

        if (gone is not null)
        {
            Assert.DoesNotContain(gone, text, StringComparison.Ordinal);
        }

        Assert.StartsWith("; her file\n[Settings]\n", text, StringComparison.Ordinal);
        Assert.Empty(AutopilotSettingsFile.Parse(text, Known).Problems);
    }

    [Fact]
    public void A_value_the_file_says_already_gives_the_text_back_unchanged()
    {
        var edit = AutopilotSettingsFile.Edit(Text, "Grounds", "tusker-armory", " 50 - 80", Known);
        Assert.Equal(Text, edit.Text);
        Assert.Equal("the file already says so; nothing changed", edit.Detail);
    }

    /// <summary>A value <see cref="AutopilotSettingsFile.Parse"/> would keep out is refused by its kind and nothing is made.</summary>
    [Theory]
    [InlineData("Weather", "rain", "yes", "settings:unknown-section")]
    [InlineData("Settings", "speed", "fast", "settings:unknown-setting")]
    [InlineData("Settings", "gates", "maybe", "settings:not-a-word")]
    [InlineData("Settings", "gates", "", "settings:not-a-word")]
    [InlineData("Settings", "leave_after_retreats", "-1", "settings:not-a-count")]
    [InlineData("Grounds", "Tusker Armory", "auto", "settings:bad-ground-name")]
    [InlineData("Grounds", "no-such-ground", "auto", "settings:unknown-ground")]
    [InlineData("Grounds", "tusker-armory", "80-50", "settings:bad-band")]
    [InlineData("Grounds", "tusker-armory", "0-50", "settings:bad-band")]
    [InlineData("Grounds", "tusker-armory", "50-80, 90", "settings:not-a-word")]
    [InlineData("Ladder", "50-80", "tusker-armory", "settings:unknown-section")] // the section is gone: a ground's range says it
    [InlineData("Items", "Pink Taper", "SELL", "settings:not-a-word")]
    [InlineData("Items", "Pink Taper", "DROP ; and more", "settings:bad-text")]
    [InlineData("Items", "Two\nLines", "DROP", "settings:bad-text")]
    public void A_bad_line_is_refused_by_name_and_nothing_is_made(string section, string key, string value, string name)
    {
        var edit = AutopilotSettingsFile.Edit(Text, section, key, value, Known);

        Assert.Null(edit.Text);
        Assert.Equal(name, edit.Name);
        Assert.NotEmpty(edit.Detail);
    }

    [Fact]
    public void The_catalogs_new_grounds_are_written_as_command_and_a_file_naming_them_all_is_not_written()
    {
        var read = AutopilotSettingsFile.Parse(Text, Known);
        string[] catalog = ["tusker-armory", "tusker-holding", "tusker-quarters", "auto-ground-cave"];
        var text = AutopilotSettingsFile.WithCatalog(Text, read.Settings, catalog);

        Assert.NotNull(text);
        Assert.Contains("tusker-holding = command\ntusker-quarters = command\nauto-ground-cave = command\n", text, StringComparison.Ordinal);
        Assert.Contains("tusker-armory = 50-80   ; her ground\n", text, StringComparison.Ordinal);
        Assert.Equal(AutopilotGroundUse.Command, AutopilotSettingsFile.Parse(text, null).Settings.GroundUse("auto-ground-cave"));
        Assert.Null(AutopilotSettingsFile.WithCatalog(text, AutopilotSettingsFile.Parse(text, null).Settings, catalog));
    }

    /// <summary>
    /// The holder: a change is written at once and the rules in force stay the start's until her safe point reads the file again, once; a dry run and a refusal write nothing; the options read the holder's rules.
    /// </summary>
    [Fact]
    public void A_change_is_written_at_once_and_in_force_only_from_her_next_safe_point()
    {
        var store = new MemoryFile(AutopilotSettingsFile.SprintText());
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        const string file = "Autopilot-Test.ini";
        AutopilotGroundRules Build(AutopilotSettings s) => AutopilotGroundRules.Of(file, s);
        var live = new AutopilotSettingsLive(file, () => store.Text, t => store.Text = t, catalog, Build, Build(AutopilotSettingsFile.Parse(store.Text, catalog).Settings));
        var options = new AutopilotOptions { SettingsLive = live };
        var start = options.GroundRules;
        Assert.Same(live.Rules, start);
        Assert.Equal(AutopilotGroundUse.Auto, start!.Use("tusker-armory"));
        var log = new RecordingLogSink();
        Assert.Null(live.TakeChange(log, "autopilot")); // nothing written yet

        var dry = live.Set("Grounds", "tusker-armory", "never", dryRun: true);
        Assert.Equal((false, 0L), (dry.Written, dry.Revision));
        var refused = live.Set("Grounds", "tusker-armory", "sometimes", dryRun: false);
        Assert.Equal(("settings:not-a-word", false), (refused.Edit.Name, refused.Written));
        Assert.Equal(AutopilotSettingsFile.SprintText(), store.Text);

        var set = live.Set("Grounds", "tusker-armory", "never", dryRun: false);
        Assert.Equal((true, 1L, 0L), (set.Written, live.Revision, live.ReadRevision));
        Assert.Contains("tusker-armory = never", store.Text, StringComparison.Ordinal);
        Assert.Same(start, options.GroundRules); // not before her safe point
        Assert.False(live.Set("Grounds", "tusker-armory", "never", dryRun: false).Written); // already so: nothing written

        var taken = live.TakeChange(log, "autopilot");
        Assert.NotNull(taken);
        Assert.Same(taken, options.GroundRules);
        Assert.Equal(AutopilotGroundUse.Never, options.GroundRules!.Use("tusker-armory"));
        Assert.Contains("tusker-armory", taken.LadderHeld);
        Assert.Equal(1L, live.ReadRevision);
        Assert.Null(live.TakeChange(log, "autopilot")); // read once
        Assert.Contains(log.Entries, e => e.Message.Contains("read again at her safe point, revision 1", StringComparison.Ordinal));
    }

    private sealed class MemoryFile(string text)
    {
        public string Text { get; set; } = text;
    }
}
