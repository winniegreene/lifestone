using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The chat windows' pure rules (docs/retail-ui.md sections 21.2.1 and 21.8): the time stamp, the reply aliases, the history cursor, the opacity fade, the tagged speech lines, the settings file, the
/// Chat tab's filter table and the two sliders' link, and the option collections' reader.
/// </summary>
public sealed class ChatWindowRulesTests
{
    [Theory]
    [InlineData(9, 5, 3, "9:05:03 ")]
    [InlineData(23, 59, 59, "23:59:59 ")]
    [InlineData(0, 0, 0, "0:00:00 ")]
    public void The_time_stamp_is_the_hour_without_its_leading_zero_then_minutes_and_seconds(int h, int m, int s, string expected) =>
        Assert.Equal(expected, ChatEntryRules.TimeStampPrefix(new DateTime(2026, 11, 22, h, m, s)));

    [Theory]
    [InlineData("/r ", "@tell Bob, ")]
    [InlineData("@R ", "@tell Bob, ")]
    [InlineData("/rp ", "@tell Bob, ")]
    [InlineData("  /reply ", "@tell Bob, ")]
    [InlineData("@reply hi there", "@tell Bob, hi there")]
    [InlineData("/mr ", "@tell Mona, ")]
    [InlineData("/pr ", "@tell Pat, ")]
    public void A_reply_alias_becomes_a_tell_and_the_caret_goes_after_the_kept_space(string typed, string expected)
    {
        Assert.True(ChatEntryRules.TryReplaceReplyAlias(typed, "Bob", "Mona", "Pat", out var replaced, out var caret));
        Assert.Equal(expected, replaced);
        Assert.Equal(expected.IndexOf(',', StringComparison.Ordinal) + 2, caret);
    }

    [Theory]
    [InlineData("/rx ")]
    [InlineData("r ")]
    [InlineData("hello /r ")]
    public void A_line_that_is_not_an_alias_is_unchanged(string typed)
    {
        Assert.False(ChatEntryRules.TryReplaceReplyAlias(typed, "Bob", "Mona", "Pat", out var replaced, out _));
        Assert.Equal(typed, replaced);
    }

    [Fact]
    public void Without_targets_no_alias_is_replaced_and_a_tell_starts_with_its_comma_and_space()
    {
        Assert.False(ChatEntryRules.TryReplaceReplyAlias("/r ", null, null, null, out _, out _));
        Assert.False(ChatEntryRules.TryReplaceReplyAlias("/mr ", "Bob", null, null, out _, out _));
        Assert.Equal("@tell Bob, ", ChatEntryRules.StartTellText("Bob"));
    }

    [Fact]
    public void The_history_cursor_walks_back_and_forth_and_down_past_the_end_clears()
    {
        var cursor = new ChatHistoryCursor();
        Assert.Equal(ChatHistoryStep.None, cursor.Previous(0));
        Assert.Equal(ChatHistoryStep.None, cursor.Next(0, entryHasText: false));
        Assert.Equal(ChatHistoryStep.Clear, cursor.Next(3, entryHasText: true));

        Assert.Equal(ChatHistoryStep.Show, cursor.Previous(3));
        Assert.Equal(2, cursor.Position);
        Assert.Equal(ChatHistoryStep.Show, cursor.Previous(3));
        Assert.Equal(1, cursor.Position);
        Assert.Equal(ChatHistoryStep.Show, cursor.Previous(3));
        Assert.Equal(ChatHistoryStep.None, cursor.Previous(3)); // at the first line Up does nothing
        Assert.Equal(0, cursor.Position);

        Assert.Equal(ChatHistoryStep.Show, cursor.Next(3, true));
        Assert.Equal(ChatHistoryStep.Show, cursor.Next(3, true));
        Assert.Equal(ChatHistoryStep.Clear, cursor.Next(3, true));
        Assert.Equal(-1, cursor.Position);
        cursor.Previous(3);
        cursor.Reset();
        Assert.Equal(-1, cursor.Position);
    }

    [Fact]
    public void The_main_chat_starts_opaque_and_a_floaty_at_half()
    {
        var main = ChatWindowOpacity.Start(8);
        Assert.Equal((1f, 1f, 1f), (main.Default, main.Current, main.Active));
        var floaty = ChatWindowOpacity.Start(2);
        Assert.Equal((0.5f, 0.5f, 1f), (floaty.Default, floaty.Current, floaty.Active));
    }

    [Fact]
    public void The_fade_steps_a_twentieth_of_the_gap_per_frame_and_stops_at_its_end()
    {
        var o = ChatWindowOpacity.Start(2);
        Assert.True(o.Step(active: true));
        Assert.Equal(0.525f, o.Current, 4);
        for (var i = 0; i < 40; i++)
        {
            o.Step(active: true);
        }

        Assert.Equal(1f, o.Current); // clamped at the active opacity
        Assert.False(o.Step(active: true));
        for (var i = 0; i < 40; i++)
        {
            o.Step(active: false);
        }

        Assert.Equal(0.5f, o.Current); // clamped at the default when falling
    }

    [Fact]
    public void A_new_default_shows_at_once_on_an_idle_window_and_the_pair_stays_ordered()
    {
        var o = ChatWindowOpacity.Start(2);
        Assert.True(o.SetDefault(0.3f, active: false));
        Assert.Equal(0.3f, o.Current);
        Assert.False(o.SetActive(0.8f, active: false)); // an idle window does not show its active opacity
        Assert.Equal(0.3f, o.Current);
        o.SetDefault(0.9f, active: false);
        Assert.Equal(0.9f, o.Active); // a default above the active raises it
        o.SetActive(0.2f, active: true);
        Assert.Equal((0.2f, 0.2f), (o.Default, o.Current)); // an active below the default lowers it; an active window shows it now

        var equal = ChatWindowOpacity.Start(8);
        Assert.False(equal.Step(active: false)); // default = active: a zero step stops at once
    }

    [Fact]
    public void A_players_speech_and_tell_are_tagged_in_their_head_only()
    {
        Assert.True(ChatLineText.TryFormatDisplay(new ChatLine(0, ChatKind.Speech, 2, "Bob", 0x50000001, "hi <Tell:IIDString:1:x>x<\\Tell>"), 0x50000002, out var speech));
        Assert.Equal("<Tell:IIDString:1342177281:Bob>Bob<\\Tell> says, \"hi <Tell:IIDString:1:x>x<\\Tell>\"", speech.Text);
        Assert.Equal("<Tell:IIDString:1342177281:Bob>Bob<\\Tell> says, \"".Length, speech.TaggedLength);

        ChatLineText.TryFormatDisplay(new ChatLine(0, ChatKind.Speech, 2, "Drudge", 0x80000A03, "grr"), 0x50000002, out var creature);
        Assert.Equal("Drudge says, \"grr\"", creature.Text);

        ChatLineText.TryFormatDisplay(new ChatLine(0, ChatKind.Tell, 3, "Ann&", 0x50000003, "psst"), 0x50000002, out var tell);
        Assert.Equal("<Tell:IIDString:1342177283:Ann>Ann<\\Tell> tells you, \"psst\"", tell.Text);

        ChatLineText.TryFormatDisplay(new ChatLine(0, ChatKind.Tell, 3, "Me", 0x50000002, "note"), 0x50000002, out var self);
        Assert.Equal("You think, \"note\"", self.Text);

        ChatLineText.TryFormatDisplay(new ChatLine(0, ChatKind.System, 5, null, 0, "<3"), 1, out var system);
        Assert.Equal(0, system.TaggedLength);
        Assert.Equal("<Tell:IIDString:0:Al>Al<\\Tell>", ChatTextTags.TellNameAnonymous("Al"));
        Assert.True(ChatTextTags.IsPlayerId(0x50000001) && ChatTextTags.IsPlayerId(0x6FFFFFFF) && !ChatTextTags.IsPlayerId(0x50000000) && !ChatTextTags.IsPlayerId(0x70000000));
    }

    [Fact]
    public void The_settings_file_round_trips_and_counts_bad_lines()
    {
        Assert.Equal("LS-CHAT-Lifestone-Bob_s.txt", ChatWindowSettingsFile.Name("Lifestone", "Bob?s"));
        var settings = new ChatWindowSettings { Opacities = (0.25f, 0.75f) };
        settings.Shown["<FCH1>"] = true;
        settings.Shown["<FCH4>"] = false;
        settings.Titles["<FCH2>"] = "Trade talk";
        var text = ChatWindowSettingsFile.Format(settings);
        Assert.Equal("OPACITY 0.25 0.75\nSHOWN <FCH1> 1\nSHOWN <FCH4> 0\nTITLE <FCH2> Trade talk\n", text);

        var back = ChatWindowSettingsFile.Parse(text + "SHOWN FCH1 1\nnonsense\n\n", out var bad);
        Assert.Equal(2, bad);
        Assert.Equal((0.25f, 0.75f), back.Opacities);
        Assert.True(back.Shown["<FCH1>"]);
        Assert.False(back.Shown["<FCH4>"]);
        Assert.Equal("Trade talk", back.Titles["<FCH2>"]);
    }

    [Theory]
    [InlineData("OPACITY 0.7 0.4", 0.7f, 0.7f)] // the active opacity is never below the idle one (ChatOptionLink.DefaultMoved)
    [InlineData("OPACITY -1 2", 0f, 1f)] // clamped to 0..1
    [InlineData("OPACITY 0.2 0.9", 0.2f, 0.9f)]
    public void A_settings_files_opacities_are_clamped_and_ordered(string line, float idle, float active)
    {
        var back = ChatWindowSettingsFile.Parse(line, out var bad);
        Assert.Equal(0, bad);
        Assert.Equal((idle, active), back.Opacities);
    }

    [Theory]
    [InlineData("OPACITY NaN 1")]
    [InlineData("OPACITY 0.5 Infinity")]
    public void A_settings_opacity_that_is_not_a_finite_number_is_a_bad_line(string line)
    {
        var back = ChatWindowSettingsFile.Parse(line, out var bad);
        Assert.Equal(1, bad);
        Assert.Null(back.Opacities);
    }

    [Fact]
    public void The_filters_are_retails_and_their_defaults_are_the_windows_masks()
    {
        Assert.Equal(12, ChatFilterTable.ForWindow(8).Count);
        Assert.Equal(13, ChatFilterTable.ForWindow(2).Count);
        Assert.Equal("Gameplay", ChatFilterTable.ForWindow(5)[0].Name);
        Assert.Equal("Combat", ChatFilterTable.ForWindow(8)[0].Name);
        Assert.Equal(
            ["Combat", "Magic", "AreaSpeech", "Tells", "Allegience", "Fellowship", "General", "Trade", "LFG", "Roleplay", "Society", "Error"],
            ChatFilterTable.Common.Select(static c => c.Name));
        Assert.Equal("ID_ChatOption_TextFilter_Tells_Desc", ChatFilterTable.Common[3].TooltipToken);

        // Floating chat 1's default (0x101C) is Area Speech and Tells exactly; the main chat's has every filter but Error checked.
        Assert.Equal(ChatTextTypes.DefaultMask(2), ChatFilterTable.Common[2].Mask | ChatFilterTable.Common[3].Mask);
        Assert.All(ChatFilterTable.Common.Where(static c => c.Name is not ("Error" or "Society")), c => Assert.True(ChatFilterTable.StateOf(ChatTextTypes.DefaultMask(8), c.Mask).Checked)); // the main chat's 32-bit default lacks Society's bit 32 and Error's 26
        Assert.False(ChatFilterTable.StateOf(ChatTextTypes.DefaultMask(8), 0x4000000).Checked);
        Assert.Equal((true, false), ChatFilterTable.StateOf(0x1000, 0x1004)); // partly set

        var mask = ChatTextTypes.DefaultMask(2);
        var off = ChatFilterTable.Toggle(mask, 0x1004, check: false);
        Assert.Equal(0x18UL, off);
        Assert.Equal(mask, ChatFilterTable.Toggle(off, 0x1004, check: true));
    }

    [Fact]
    public void The_sliders_keep_the_active_opacity_at_or_above_the_default()
    {
        Assert.Equal((0.8f, 0.8f), ChatOptionLink.DefaultMoved(0.8f, 0.6f));
        Assert.Equal((0.4f, 0.6f), ChatOptionLink.DefaultMoved(0.4f, 0.6f));
        Assert.Equal((0.3f, 0.3f), ChatOptionLink.ActiveMoved(0.5f, 0.3f));
        Assert.Equal((0.5f, 0.9f), ChatOptionLink.ActiveMoved(0.5f, 0.9f));
    }

    [Fact]
    public void The_option_collections_reader_takes_the_names_tooltips_and_defaults()
    {
        // Shaped as the dats' collections (enum group 2, values 21 and 22): one option struct naming 0x10000080, and its default 0.5.
        var names = Convert.FromHexString(
            "00000078" + "0001" + "D2000000" + "D2000000" + "01000000" + "D3000000" + "0003"
            + "D4000000" + "D4000000" + "00" + "E949B20B" + "0D000023" + "000100"
            + "D5000000" + "D5000000" + "00" + "0388680E" + "0D000023" + "000100"
            + "D6000000" + "D6000000" + "80000010");
        var defaults = Convert.FromHexString("01000078" + "0001" + "80000010" + "80000010" + "0000003F");
        UiPropertyType? TypeOf(uint id) => id switch
        {
            0xD2 => UiPropertyType.Array,
            0xD3 => UiPropertyType.Struct,
            0xD4 or 0xD5 => UiPropertyType.StringInfo,
            0xD6 => UiPropertyType.Enum,
            0x10000080 => UiPropertyType.Float,
            _ => null,
        };

        var info = GameplayOptionInfo.Parse(names, defaults, TypeOf);
        Assert.True(info.TryGetNameAndTooltip(0x10000080, out var name, out var tooltip));
        Assert.Equal(new UiStringRef(0x0BB249E9, 0x2300000D), name);
        Assert.Equal(new UiStringRef(0x0E688803, 0x2300000D), tooltip);
        Assert.True(info.TryGetDefault(0x10000080, out var value));
        Assert.Equal(0.5f, Assert.IsType<UiFloatProperty>(value).Value);
        Assert.False(info.TryGetNameAndTooltip(0x10000081, out _, out _));
        Assert.Throws<InvalidDataException>(() => GameplayOptionInfo.Parse(names[..20], null, TypeOf));
    }
}
