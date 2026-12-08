using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A character's autopilot settings file: reading, every problem a line can have, writing over the owner's text, the first file, and an old <c>[Ladder]</c> section turned into ground ranges (docs/session.md section 220).
/// </summary>
public sealed class AutopilotSettingsFileTests
{
    private const string OwnerExample =
        "[Settings]\n" +
        "gates = check            ; check | ignore\n" +
        "restock = trip           ; trip | grant | stop\n" +
        "leave_after_retreats = 0 ; 0 = never give up\n" +
        "stop_at_level = none\n" +
        "stop_after_minutes = none\n" +
        "loot = off\n" +
        "buff_bot = on\n" +
        "pick = file\n" +
        "\n" +
        "[Grounds]                ; never | command | auto | from-to\n" +
        "tusker-armory = 50-80\n" +
        "tusker-holding = 50-80   ; the Armory's alternate\n" +
        "\n" +
        "[Items]                  ; KEEP | DROP by exact item name; no entry = KEEP\n" +
        "Some Junk Item = DROP\n" +
        "\n" +
        "[Display]\n" +
        "pc_window = 1920x1080\n" +
        "mac_window = fullscreen\n" +
        "pc_ui_scale = 1\n" +
        "mac_ui_scale = 2\n" +
        "graphics = high\n";

    /// <summary>The <c>[Settings]</c> lines past the first three, at their defaults, for a text that is complete.</summary>
    private const string Rest = "stop_at_level = none\nstop_after_minutes = none\nloot = off\nbuff_bot = on\npick = file\n";

    /// <summary>The <c>[Display]</c> section at its defaults, as it is added at a file's end.</summary>
    private const string DisplayRest = "\n[Display]\npc_window = 1920x1080\nmac_window = fullscreen\npc_ui_scale = 1\nmac_ui_scale = 2\ngraphics = high\n";

    private static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal) { "tusker-armory", "tusker-holding", "tusker-quarters" };

    [Fact]
    public void The_owner_s_example_reads_with_no_problem()
    {
        var read = AutopilotSettingsFile.Parse(OwnerExample, Known);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip, 0), (s.Gates, s.Restock, s.LeaveAfterRetreats));
        Assert.Equal(AutopilotGroundUse.Auto, s.GroundUse("tusker-armory"));
        Assert.Equal((AutopilotGroundUse.Auto, AutopilotGroundUse.Command, AutopilotGroundUse.Command), (s.GroundUseAt("tusker-armory", 50), s.GroundUseAt("tusker-armory", 49), s.GroundUseAt("tusker-armory", 81)));
        Assert.Equal(new AutopilotLevelRange(50, 80), s.RangeOf("tusker-holding"));
        Assert.Equal(AutopilotGroundUse.Command, s.GroundUse("tusker-quarters")); // not in the file: command
        var band = Assert.Single(s.Ladder);
        Assert.Equal((50, 80), (band.From, band.To));
        Assert.Equal(["tusker-armory", "tusker-holding"], band.Grounds); // the first listed is her ground, the rest its alternates
        Assert.Equal((50, 80), (s.BandFor(65)!.From, s.BandFor(65)!.To));
        Assert.Null(s.BandFor(81));
        Assert.Equal(AutopilotItemKeep.Drop, s.ItemKeep("Some Junk Item"));
        Assert.Equal(AutopilotItemKeep.Keep, s.ItemKeep("some junk item")); // item names are exact
    }

    [Fact]
    public void Case_whitespace_and_both_comment_marks_are_tolerated()
    {
        var read = AutopilotSettingsFile.Parse(
            "# a comment\r\n  [ settings ]  # after a section\r\n  GATES=Ignore\r\n\tRestock =  GRANT ;x\r\nLeave_After_Retreats= 3#x\r\n[GROUNDS]\r\nTusker-Armory = NEVER\r\nTusker-Holding = 1 - 9 \r\n[ladder]\r\n 1 - 9 = Tusker-Quarters ,tusker-holding \r\n[items]\r\nPack #2 = keep\r\n",
            Known);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Ignore, AutopilotRestock.Grant, 3), (s.Gates, s.Restock, s.LeaveAfterRetreats));
        Assert.Equal(AutopilotGroundUse.Never, s.GroundUse("tusker-armory"));
        Assert.Equal(new AutopilotLevelRange(1, 9), s.RangeOf("tusker-holding"));
        Assert.Equal(["tusker-quarters", "tusker-holding"], Assert.Single(s.OldLadder).Grounds); // an old section is still read, to be turned into ranges
        Assert.Equal(AutopilotItemKeep.Keep, s.Items["Pack #2"]); // '#' inside a name is the name's
    }

    [Theory]
    [InlineData("[Settings]\njunk line", 2, AutopilotSettingsProblemKind.NotALine)]
    [InlineData("[Settings", 1, AutopilotSettingsProblemKind.NotALine)]
    [InlineData("= check", 1, AutopilotSettingsProblemKind.NotALine)]
    [InlineData("gates = check", 1, AutopilotSettingsProblemKind.OutsideSection)]
    [InlineData("[Spells]", 1, AutopilotSettingsProblemKind.UnknownSection)]
    [InlineData("[Settings]\nspeed = fast", 2, AutopilotSettingsProblemKind.UnknownSetting)]
    [InlineData("[Settings]\ngates = maybe", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Settings]\nrestock = buy", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Settings]\ngates =", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Grounds]\ntusker-armory = sometimes", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Grounds]\ntusker-armory = 80-50", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Grounds]\ntusker-armory = 0-50", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Items]\nSome Junk Item = sell", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Settings]\nleave_after_retreats = -1", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Settings]\nleave_after_retreats = two", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Settings]\ngates = check\nGates = ignore", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Grounds]\ntusker-armory = auto\nTusker-Armory = never", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Items]\nA Thing = DROP\nA Thing = KEEP", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Ladder]\n10-20 = tusker-armory, tusker-armory", 2, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Grounds]\ntusker_armory = auto", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Grounds]\ntusker armory = auto", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Ladder]\n10-20 = tusker-armory, tusker/holding", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Grounds]\nmoon-base = auto", 2, AutopilotSettingsProblemKind.UnknownGround)]
    [InlineData("[Ladder]\n10-20 = moon-base", 2, AutopilotSettingsProblemKind.UnknownGround)]
    [InlineData("[Ladder]\n10 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\n20-10 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\n0-10 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\nten-20 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\n10-20 = tusker-armory\n20-30 = tusker-holding", 3, AutopilotSettingsProblemKind.OverlappingBands)]
    [InlineData("[Ladder]\n10-20 = tusker-armory\n10-20 = tusker-holding", 3, AutopilotSettingsProblemKind.OverlappingBands)]
    [InlineData("[Ladder]\n10-20 =", 2, AutopilotSettingsProblemKind.NoGround)]
    [InlineData("[Ladder]\n10-20 = tusker-armory,", 2, AutopilotSettingsProblemKind.NoGround)]
    public void A_bad_line_is_kept_out_and_named_with_its_number(string text, int line, AutopilotSettingsProblemKind kind)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        var problem = Assert.Single(read.Problems);
        Assert.Equal((line, kind), (problem.Line, problem.Kind));
        Assert.StartsWith($"line {line}: ", problem.ToString(), StringComparison.Ordinal);

        // Kept out: the values are those the good lines give, and a default where none did.
        var good = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip, 0), (good.Gates, good.Restock, good.LeaveAfterRetreats));
        Assert.DoesNotContain("moon-base", good.Grounds.Keys);
        Assert.Empty(good.Ladder);
        Assert.True(good.OldLadder.Count <= 1);
    }

    [Fact]
    public void A_key_under_an_unknown_section_is_named_as_well_as_the_section()
    {
        var problems = AutopilotSettingsFile.Parse("[Settings]\n[Spells]\ngates = ignore").Problems;
        Assert.Equal([(2, AutopilotSettingsProblemKind.UnknownSection), (3, AutopilotSettingsProblemKind.UnknownSection)], problems.Select(p => (p.Line, p.Kind)));
    }

    [Fact]
    public void Without_the_catalog_any_well_formed_ground_name_is_read()
    {
        Assert.Empty(AutopilotSettingsFile.Parse("[Grounds]\nmoon-base = 1-2\n[Ladder]\n1-2 = moon-base").Problems);
    }

    [Theory]
    [InlineData(OwnerExample, true)]
    [InlineData(AutopilotSettingsFile.Template, false)]
    [InlineData("", false)]
    [InlineData("[Display]\r\npc_window = 800x600\r\nmac_window = 2560x1440\r\npc_ui_scale = 3\r\nmac_ui_scale = 1\r\ngraphics = default\r\n[Settings]\r\ngates = ignore\r\nrestock = stop\r\nleave_after_retreats = 4\r\nstop_at_level = 80\r\nstop_after_minutes = 90\r\nloot = on\r\nbuff_bot = off\r\npick = rating", true)] // no line ending at the end
    [InlineData("; the owner's notes\n[Settings]\ngates=check\nleave_after_retreats = 0\nrestock = trip\n" + Rest + "[Spells]\nwhatever\n[Grounds]\ntusker-armory = maybe\n" + DisplayRest, true)] // bad lines stay as written
    public void Writing_the_values_read_gives_back_the_text_but_for_missing_keys(string text, bool settingsComplete)
    {
        var read = AutopilotSettingsFile.Parse(text);
        var written = AutopilotSettingsFile.Write(text, read.Settings);
        if (settingsComplete)
        {
            Assert.Equal(text, written);
        }

        // Written once, the text is a fixed point, and it reads back the same values.
        Assert.Equal(written, AutopilotSettingsFile.Write(written, AutopilotSettingsFile.Parse(written).Settings));
        AssertSame(read.Settings, AutopilotSettingsFile.Parse(written).Settings);
    }

    [Fact]
    public void A_changed_value_keeps_the_key_s_spelling_the_spacing_and_the_comment()
    {
        var read = AutopilotSettingsFile.Parse(OwnerExample);
        read.Settings.Gates = AutopilotGates.Ignore;
        read.Settings.SetWord("tusker-armory", AutopilotGroundUse.Never);
        read.Settings.SetRange("tusker-holding", 60, 80);
        var written = AutopilotSettingsFile.Write(OwnerExample, read.Settings);
        Assert.Equal(
            OwnerExample
                .Replace("gates = check            ;", "gates = ignore            ;", StringComparison.Ordinal)
                .Replace("tusker-armory = 50-80", "tusker-armory = never", StringComparison.Ordinal)
                .Replace("tusker-holding = 50-80", "tusker-holding = 60-80", StringComparison.Ordinal),
            written);
    }

    [Fact]
    public void New_keys_go_at_their_section_s_end_and_a_removed_key_s_line_goes()
    {
        var read = AutopilotSettingsFile.Parse(OwnerExample);
        read.Settings.SetRange("tusker-quarters", 81, 126);
        read.Settings.Grounds.Remove("tusker-holding");
        read.Settings.Items.Remove("Some Junk Item");
        read.Settings.Items["Other Item"] = AutopilotItemKeep.Drop;
        var written = AutopilotSettingsFile.Write(OwnerExample, read.Settings);
        Assert.Equal(
            OwnerExample
                .Replace("tusker-holding = 50-80   ; the Armory's alternate\n", "tusker-quarters = 81-126\n", StringComparison.Ordinal)
                .Replace("Some Junk Item = DROP\n", "Other Item = DROP\n", StringComparison.Ordinal),
            written);
    }

    [Fact]
    public void A_missing_section_and_its_keys_are_added_at_the_end_and_a_header_s_comments_stay_above_new_keys()
    {
        var settings = new AutopilotSettings();
        settings.Items["Junk"] = AutopilotItemKeep.Drop;
        settings.Grounds["tusker-armory"] = AutopilotGroundUse.Auto;
        var written = AutopilotSettingsFile.Write("[Settings]\ngates = check\nrestock = trip\nleave_after_retreats = 0\n" + Rest + "\n[Grounds]\n; my note\n\n; the end\n", settings);
        Assert.Equal("[Settings]\ngates = check\nrestock = trip\nleave_after_retreats = 0\n" + Rest + "\n[Grounds]\n; my note\ntusker-armory = auto\n\n; the end\n\n[Items]\nJunk = DROP\n" + DisplayRest, written);
    }

    [Fact]
    public void A_new_file_is_the_template_with_the_keys_under_each_section_s_notes()
    {
        var settings = new AutopilotSettings();
        settings.Grounds["tusker-armory"] = AutopilotGroundUse.Auto;
        var written = AutopilotSettingsFile.Write(null, settings);
        Assert.StartsWith("; Lifestone autopilot settings", written, StringComparison.Ordinal);
        Assert.Contains("are read when the game starts.\r\ngates = check\r\nrestock = trip\r\nleave_after_retreats = 0\r\nstop_at_level = none\r\nstop_after_minutes = none\r\nloot = off\r\nbuff_bot = on\r\npick = file\r\n\r\n[Grounds]", written, StringComparison.Ordinal);
        Assert.EndsWith("VeryHigh draw distance).\r\npc_window = 1920x1080\r\nmac_window = fullscreen\r\npc_ui_scale = 1\r\nmac_ui_scale = 2\r\ngraphics = high\r\n", written, StringComparison.Ordinal);
        Assert.Contains("written here at the next save.\r\ntusker-armory = auto\r\n\r\n[Items]", written, StringComparison.Ordinal);
        Assert.DoesNotContain("[Ladder]", written, StringComparison.Ordinal);
        Assert.Empty(AutopilotSettingsFile.Parse(written).Problems);
    }

    [Theory]
    [InlineData("ground")]
    [InlineData("item=")]
    [InlineData("item[")]
    [InlineData("range")]
    [InlineData("range0")]
    [InlineData("count")]
    public void Writing_a_value_the_file_cannot_hold_fails_by_name(string what)
    {
        var s = new AutopilotSettings();
        switch (what)
        {
            case "ground": s.Grounds["Tusker Armory"] = AutopilotGroundUse.Auto; break;
            case "item=": s.Items["a=b"] = AutopilotItemKeep.Drop; break;
            case "item[": s.Items["[x]"] = AutopilotItemKeep.Drop; break;
            case "range": s.SetRange("tusker-armory", 5, 4); break;
            case "range0": s.SetRange("tusker-armory", 0, 4); break;
            default: s.LeaveAfterRetreats = -1; break;
        }

        Assert.Throws<ArgumentException>(() => AutopilotSettingsFile.Write(null, s));
    }

    [Fact]
    public void The_file_is_named_for_the_character_beside_the_preferences()
    {
        Assert.Equal("Autopilot-Dora.ini", AutopilotSettingsFile.FileName("Dora"));
        Assert.Equal("Autopilot-Lifestone Smoke.ini", AutopilotSettingsFile.FileName("Lifestone Smoke"));
        Assert.Equal("Autopilot-a_b.ini", AutopilotSettingsFile.FileName("a:b"));
    }

    [Fact]
    public void The_first_file_is_today_s_ladder_every_ground_and_the_component_drops()
    {
        var ladder = LadderLoader.WarMage;
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var text = AutopilotSettingsFile.Write(null, AutopilotSettingsFile.First());
        var read = AutopilotSettingsFile.Parse(text, catalog);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip, 0), (s.Gates, s.Restock, s.LeaveAfterRetreats));

        // The ranges make one band per ground rung, its ground then its alternates that have a profile, in the ladder's order.
        var rungs = ladder.Rungs.Where(r => r.Kind == LadderRungKind.Ground && r.GroundKey is not null && !r.Pending).ToList();
        Assert.Equal(
            rungs.Select(r => (r.Band.From, r.Band.To, string.Join(",", new[] { r.GroundKey! }.Concat(r.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey))))),
            s.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))));
        Assert.All(ladder.Rungs.Except(rungs), r => Assert.True(r.Kind == LadderRungKind.Quest || r.Pending, r.Key)); // only quest or pending rungs are left out

        // [Grounds]: every ground of the catalog; the ladder's have the levels of the rungs that name them and come first, every other one command.
        Assert.Equal(catalog.Order(StringComparer.Ordinal), s.Grounds.Keys.Order(StringComparer.Ordinal));
        var onLadder = s.Ladder.SelectMany(b => b.Grounds).ToHashSet(StringComparer.Ordinal);
        Assert.All(s.Grounds, g => Assert.Equal(onLadder.Contains(g.Key) ? AutopilotGroundUse.Auto : AutopilotGroundUse.Command, g.Value));
        Assert.Equal(onLadder.Order(StringComparer.Ordinal), s.Grounds.Keys.Take(onLadder.Count).Order(StringComparer.Ordinal));
        Assert.Equal((new AutopilotLevelRange(40, 126), new AutopilotLevelRange(50, 126), new AutopilotLevelRange(5, 9)), (s.RangeOf("tusker-quarters"), s.RangeOf("tusker-armory"), s.RangeOf("holtburg-outskirts")));
        Assert.Contains(AutopilotGroundUse.Command, s.Grounds.Values);

        // [Items]: the component list, every one DROP.
        Assert.Equal<IEnumerable<string>>(AutopilotComponentDrops.Names, s.Items.Keys);
        Assert.All(s.Items.Values, v => Assert.Equal(AutopilotItemKeep.Drop, v));
    }

    [Fact]
    public void The_component_drops_are_every_component_but_scarabs_scarab_peas_and_prismatic_tapers()
    {
        var names = AutopilotComponentDrops.Names;
        Assert.Equal(145, names.Count); // the SELECT in component-drops.json's sources.names: 152 rows, less Chorizite and the six scarab peas, which the owner kept
        Assert.DoesNotContain("Chorizite", names);
        Assert.DoesNotContain(names, n => n is "Copper Pea" or "Gold Pea" or "Iron Pea" or "Lead Pea" or "Pyreal Pea" or "Silver Pea"); // recipes 1720 to 1725: 20 scarabs each
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(names, n => n.Contains("Scarab", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Prismatic Taper", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Pink Taper", names);
        Assert.Contains("Hawthorn", names);
    }

    /// <summary>
    /// An old file with a <c>[Ladder]</c> section (Qwinnie's before the ranges: every ladder ground <c>auto</c>, the bands to 80) is read once: the bands become ground ranges that make the same bands, the section goes, and
    /// the result reads with no problem and converts no more.
    /// </summary>
    [Fact]
    public void An_old_ladder_section_is_turned_into_ground_ranges_and_taken_out()
    {
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var sprint = AutopilotSettingsFile.Sprint();
        var old = AutopilotSettingsFile.SprintText().Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var (key, range) in sprint.Ranges)
        {
            old = old.Replace($"\n{key} = {range}\n", $"\n{key} = auto\n", StringComparison.Ordinal);
        }

        old = old.Replace("\n[Items]", "\n[Ladder]\n" + string.Concat(sprint.Ladder.Select(b => $"{b.From}-{b.To} = {string.Join(", ", b.Grounds)}\n")) + "\n[Items]", StringComparison.Ordinal);
        Assert.Empty(AutopilotSettingsFile.Parse(old, catalog).Settings.Ranges);

        var converted = AutopilotSettingsFile.ConvertLadder(old, catalog, "Autopilot-Qwinnie.ini");

        Assert.NotNull(converted);
        Assert.DoesNotContain("[Ladder]", converted.Text, StringComparison.Ordinal);
        Assert.StartsWith("[Ladder] in Autopilot-Qwinnie.ini is read once and turned into ground ranges in [Grounds] (holtburg-redoubt = 5-9, holtburg-outskirts = 5-9,", Assert.Single(converted.Notes), StringComparison.Ordinal);
        var read = AutopilotSettingsFile.Parse(converted.Text, catalog);
        Assert.Empty(read.Problems);
        AssertSame(sprint, read.Settings);
        Assert.Null(AutopilotSettingsFile.ConvertLadder(converted.Text, catalog, "Autopilot-Qwinnie.ini"));
        Assert.Null(AutopilotSettingsFile.ConvertLadder(AutopilotSettingsFile.SprintText(), catalog, "Autopilot-Qwinnie.ini"));
    }

    /// <summary>A ground the old bands name that is not <c>auto</c> in <c>[Grounds]</c> keeps its word and gets no range, and the note says the bands the ranges make instead.</summary>
    [Fact]
    public void An_old_band_ground_that_is_not_auto_keeps_its_word()
    {
        var old = "[Grounds]\ntusker-armory = auto\ntusker-quarters = never\n\n[Ladder]\n50-80 = tusker-armory, tusker-holding, tusker-quarters\n\n[Items]\nSome Junk Item = DROP\n";

        var converted = AutopilotSettingsFile.ConvertLadder(old, Known, "Autopilot-Test.ini")!;

        Assert.Equal("[Grounds]\ntusker-quarters = never\ntusker-armory = 50-80\n\n[Items]\nSome Junk Item = DROP\n\n[Settings]\ngates = check\nrestock = trip\nleave_after_retreats = 0\n" + Rest + DisplayRest, converted.Text); // a missing section is added at the end
        Assert.Contains(converted.Notes, n => n.StartsWith("tusker-holding is command in [Grounds]: kept command", StringComparison.Ordinal));
        Assert.Contains(converted.Notes, n => n.StartsWith("tusker-quarters is never in [Grounds]: kept never", StringComparison.Ordinal));
        Assert.Equal(["tusker-armory"], Assert.Single(AutopilotSettingsFile.Parse(converted.Text, Known).Settings.Ladder).Grounds);
    }

    private static void AssertSame(AutopilotSettings expected, AutopilotSettings actual)
    {
        Assert.Equal((expected.Gates, expected.Restock, expected.LeaveAfterRetreats), (actual.Gates, actual.Restock, actual.LeaveAfterRetreats));
        Assert.Equal(AutopilotSettingsFile.SettingKeys.Concat(AutopilotSettingsFile.DisplayKeys).Select(k => AutopilotSettingsFile.SettingText(expected, k)), AutopilotSettingsFile.SettingKeys.Concat(AutopilotSettingsFile.DisplayKeys).Select(k => AutopilotSettingsFile.SettingText(actual, k)));
        Assert.Equal(expected.Grounds.Keys.Order(StringComparer.Ordinal), actual.Grounds.Keys.Order(StringComparer.Ordinal));
        Assert.All(expected.Grounds, g => Assert.Equal((g.Value, expected.RangeOf(g.Key)), (actual.GroundUse(g.Key), actual.RangeOf(g.Key))));
        Assert.Equal(expected.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))), actual.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))));
        Assert.Equal(expected.Items, actual.Items);
    }
}
