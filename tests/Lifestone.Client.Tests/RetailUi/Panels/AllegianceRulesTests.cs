using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.AllegianceFixtures;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail-gap S07: the allegiance tab's rules (<see cref="AllegianceRules"/>; <c>gmAllegianceUI</c> 11.6096 0x00490B90 to 0x004933F0; docs/retail-ui.md section 23.18.1): every branch of the player's
/// lines, the monarch and patron blocks, the vassal rows, the three buttons and the talk-focus enables, over made-up profiles.
/// </summary>
public sealed class AllegianceRulesTests
{
    private static string Title(int rank) => ExamineCreatureLines.AllegianceTitle(rank, 1, 2)!;

    [Fact]
    public void The_full_name_is_the_title_a_space_and_the_name_or_the_name_alone()
    {
        var titled = Profile(Full()).Get(MonarchId)!;
        Assert.Equal(Title(3) + " Monarch One", AllegianceRules.FullName(titled));
        Assert.Equal("Nobody", AllegianceRules.FullName(titled with { Name = "Nobody", Rank = 0 }));
    }

    [Fact]
    public void The_players_lines_read_the_name_the_followers_and_the_rank()
    {
        var profile = Profile(Full());
        var (name, followers, rank) = AllegianceRules.PlayerLines(profile, Player, 2, retail: false);
        Assert.Equal(AllegianceRules.CharacterName, name.Token);
        Assert.Equal([("NAME", "The Order")], name.Texts.ToArray());
        Assert.Equal([("FOLLOWERS", 2L)], followers.Numbers.ToArray()); // the profile's total vassals
        Assert.Equal(AllegianceRules.Rank, rank.Token);
        Assert.Equal([("TITLE", Title(2))], rank.Texts.ToArray());
        Assert.Equal([("RANK", 2L)], rank.Numbers.ToArray());
        Assert.Equal(UiStateIds.Normal, rank.State);
    }

    [Fact]
    public void A_buffed_rank_reads_the_buffed_line_in_the_green_state()
    {
        var (_, _, rank) = AllegianceRules.PlayerLines(Profile(Full()), Player, 5, retail: false);
        Assert.Equal(AllegianceRules.RankBuffed, rank.Token);
        Assert.Equal([("RANK", 5L), ("RANKBUFF", 3L)], rank.Numbers.ToArray());
        Assert.Equal(AllegianceRules.RankBuffedState, rank.State);
    }

    [Fact]
    public void An_absent_rank_property_is_not_a_buff_unless_retails_glitch_is_on()
    {
        var profile = Profile(Full());
        Assert.Equal(AllegianceRules.Rank, AllegianceRules.PlayerLines(profile, Player, null, retail: false).Rank.Token);
        var retail = AllegianceRules.PlayerLines(profile, Player, null, retail: true).Rank;
        Assert.Equal(AllegianceRules.RankBuffed, retail.Token);
        Assert.Equal([("RANK", 0L), ("RANKBUFF", -2L)], retail.Numbers.ToArray()); // G1: buffed starts at 0
    }

    [Fact]
    public void The_monarch_block_labels_monarch_or_patron_slash_monarch_with_the_pass_up()
    {
        var full = AllegianceRules.MonarchBlock(Profile(Full()), Player);
        Assert.True(full.Shown);
        Assert.Equal(AllegianceRules.MonarchLabel, full.LabelToken);
        Assert.Null(full.PassUp);
        Assert.Equal([("FOLLOWERS", 5L)], full.Followers!.Numbers.ToArray()); // total members 6 - 1
        Assert.Equal(UiStateIds.Normal, full.State);

        var under = AllegianceRules.MonarchBlock(Profile(UnderMonarch()), Player);
        Assert.Equal(AllegianceRules.PatronSlashMonarchLabel, under.LabelToken);
        Assert.Equal([("VALUE", 77L)], under.PassUp!.Numbers.ToArray()); // the player's own _cp_tithed

        Assert.False(AllegianceRules.MonarchBlock(Profile(AsMonarch()), Player).Shown); // the player is the monarch
        Assert.False(AllegianceRules.MonarchBlock(Profile(None()), Player).Shown);
        Assert.False(AllegianceRules.MonarchBlock(null, Player).Shown);

        var offline = Full() with { Hierarchy = Full().Hierarchy with { Nodes = Full().Hierarchy.Nodes.SetItem(0, new AllegianceNodeRecord(0, Record(MonarchId, "Monarch One", 3, online: false))) } };
        Assert.Equal(UiStateIds.Ghosted, AllegianceRules.MonarchBlock(Profile(offline), Player).State);
    }

    [Fact]
    public void The_patron_block_shows_a_patron_that_is_not_the_monarch()
    {
        var full = AllegianceRules.PatronBlock(Profile(Full()), Player);
        Assert.True(full.Shown);
        Assert.Equal([("NAME", Title(2) + " Patron Two")], full.Name!.Texts.ToArray());
        Assert.Equal([("VALUE", 1234L)], full.PassUp!.Numbers.ToArray());
        Assert.Equal(UiStateIds.Ghosted, full.State); // offline
        Assert.Equal(UiStateIds.Normal, AllegianceRules.PatronBlock(Profile(Full(patronOnline: true)), Player).State);

        Assert.False(AllegianceRules.PatronBlock(Profile(UnderMonarch()), Player).Shown); // the patron is the monarch
        Assert.False(AllegianceRules.PatronBlock(Profile(AsMonarch()), Player).Shown);
        Assert.False(AllegianceRules.PatronBlock(null, Player).Shown);
    }

    [Fact]
    public void The_vassal_rows_are_in_retails_order_with_the_pass_up_and_the_offline_mark()
    {
        var rows = AllegianceRules.VassalRows(Profile(Full()), Player);
        Assert.Equal([VassalB, VassalA], rows.Select(static r => r.Guid));
        Assert.True(rows[0].OfflineShown);
        Assert.False(rows[1].OfflineShown);
        Assert.Equal([("VALUE", 66L)], rows[0].PassUp.Numbers.ToArray());
        Assert.Equal(Title(1) + " Vassal B", rows[0].Name);
        Assert.Empty(AllegianceRules.VassalRows(null, Player));
    }

    [Fact]
    public void Swear_needs_no_patron_and_another_player_outside_the_profile()
    {
        var none = Profile(None());
        Assert.True(AllegianceRules.SwearEnabled(none, Player, Stranger, selectedIsPlayer: true));
        Assert.True(AllegianceRules.SwearEnabled(null, Player, Stranger, selectedIsPlayer: true));
        Assert.True(AllegianceRules.SwearEnabled(Profile(AsMonarch()), Player, Stranger, selectedIsPlayer: true)); // a monarch may swear
        Assert.False(AllegianceRules.SwearEnabled(none, Player, 0, true));
        Assert.False(AllegianceRules.SwearEnabled(none, Player, Player, true));
        Assert.False(AllegianceRules.SwearEnabled(none, Player, Stranger, false));
        Assert.False(AllegianceRules.SwearEnabled(Profile(AsMonarch()), Player, VassalA, true)); // in the profile
        Assert.False(AllegianceRules.SwearEnabled(Profile(Full()), Player, Stranger, true)); // has a patron
    }

    [Fact]
    public void Break_needs_a_patron_and_kick_a_selected_vassal()
    {
        Assert.True(AllegianceRules.BreakEnabled(Profile(Full()), Player));
        Assert.True(AllegianceRules.BreakEnabled(Profile(UnderMonarch()), Player));
        Assert.False(AllegianceRules.BreakEnabled(Profile(AsMonarch()), Player));
        Assert.False(AllegianceRules.BreakEnabled(null, Player));
        Assert.True(AllegianceRules.KickEnabled(VassalA));
        Assert.False(AllegianceRules.KickEnabled(0));
    }

    [Fact]
    public void The_talk_focus_enables_follow_the_online_marks()
    {
        Assert.Equal((false, true, true), AllegianceRules.TalkFocus(Profile(Full()), Player)); // the patron offline, the monarch and vassal A online
        Assert.Equal((true, true, false), AllegianceRules.TalkFocus(Profile(UnderMonarch()), Player)); // the patron is the monarch
        Assert.Equal((false, false, true), AllegianceRules.TalkFocus(Profile(AsMonarch()), Player));
        Assert.Equal((false, false, false), AllegianceRules.TalkFocus(null, Player));
    }
}
