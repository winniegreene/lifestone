using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.Session.Contracts;
using N = Lifestone.Client.RetailUi.Panels.SocialButtonState;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>The fellowship and friends tabs' pure rules (retail-gap S08, docs/retail-ui.md sections 23.18.2 and 23.18.3), with both glitch modes.</summary>
public sealed class FellowshipRulesTests
{
    private const uint Me = 0x50000001;
    private const uint Bob = 0x50000002;
    private const uint Cy = 0x50000012;
    private const uint Stranger = 0x50000044;

    internal static FellowEntry Fellow(uint guid, string name, uint level = 10) => new(guid, name, level, 100, 100, 100, 50, 60, 70, 0x10);

    /// <summary>A fellowship whose system order is <paramref name="members"/> (the tab's order reverses each bucket).</summary>
    internal static FellowshipState Fellowship(uint leader, bool open = false, bool shareXp = true, bool even = false, params FellowEntry[] members) =>
        new("F", leader, shareXp, even, open, false, 16, members, [], 0);

    [Fact]
    public void Retail_member_order_walks_buckets_with_the_later_entry_first()
    {
        var order = FellowshipState.RetailOrder([Fellow(Me, "Me"), Fellow(Bob, "Bob"), Fellow(Cy, "Cy")], 16);
        Assert.Equal([Me, Cy, Bob], order.Select(static f => f.Guid));
        Assert.Equal([Me, Bob, Cy], FellowshipState.SystemOrderOf([Fellow(Me, "Me"), Fellow(Bob, "Bob"), Fellow(Cy, "Cy")], 16).Select(static f => f.Guid));
        Assert.Equal([Me, Bob, Cy], FellowshipState.RetailOrder([Fellow(Me, "Me"), Fellow(Bob, "Bob"), Fellow(Cy, "Cy")], 0).Select(static f => f.Guid));
    }

    [Fact]
    public void Next_and_previous_fellow_walk_the_system_order_not_the_rows_in_the_six_retail_cases()
    {
        // The keys' one rule (KeyboardSelectionRules, ClientFellowshipSystem::SelectNextFellow 0x0056A290 / SelectPreviousFellow 0x0056A360) over the members GamePanels.S08.cs gives the keys: the system order.
        var f = Fellowship(Me, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob"), Fellow(Cy, "Cy")]); // wire order Me, Bob, Cy
        Assert.Equal([Me, Cy, Bob], f.Members.Select(static m => m.Guid)); // the rows
        uint[] members = [.. f.SystemOrder.Select(static m => m.Guid)];
        Assert.Equal([Me, Bob, Cy], members);
        Assert.Equal(Bob, KeyboardSelectionRules.NextFellow(members, Me)); // a fellow: the one after it in the system order (the rows would give Cy)
        Assert.Equal(Me, KeyboardSelectionRules.NextFellow(members, Cy)); // the last: the first
        Assert.Equal(Me, KeyboardSelectionRules.NextFellow(members, Stranger)); // not a fellow: the first
        Assert.Equal(Bob, KeyboardSelectionRules.PreviousFellow(members, Cy)); // a fellow not first: the one before
        Assert.Equal(Cy, KeyboardSelectionRules.PreviousFellow(members, Me)); // the first: the last
        Assert.Equal(Cy, KeyboardSelectionRules.PreviousFellow(members, 0)); // not a fellow: the last
    }

    [Theory]
    [InlineData(true, false, 40u, new uint[] { 40, 41, 30 }, false)] // lowest 30 + 5 below the leader's 40
    [InlineData(true, false, 40u, new uint[] { 40, 41 }, true)]
    [InlineData(true, false, 40u, new uint[] { 40, 46 }, false)] // highest above 45
    [InlineData(true, false, 40u, new uint[] { 40, 45, 35 }, true)] // both edges inside
    [InlineData(true, false, 40u, new uint[] { 50, 120 }, true)] // the lowest is 50 or more: always even
    [InlineData(true, true, 0u, new uint[] { 10, 12 }, false)] // no leader listed: level 0xFFFFFFFF, plus 5 wraps to 4
    [InlineData(true, false, 0u, new uint[] { }, true)] // an empty table: the lowest stays 100000
    [InlineData(false, true, 40u, new uint[] { 40, 10 }, true)] // no shared experience: kept
    [InlineData(false, false, 40u, new uint[] { 40, 41 }, false)]
    public void The_even_split_recalculation_matches_retail(bool shareXp, bool even, uint leaderLevel, uint[] levels, bool expected)
    {
        var members = levels.Select((level, i) => Fellow(i == 0 && leaderLevel != 0 ? Me : (uint)(0x50000100 + i), "F" + i, level)).ToList();
        Assert.Equal(expected, FellowshipState.RecalculatedEvenSplit(shareXp, even, Me, members));
    }

    [Fact]
    public void The_even_split_table_truncates_the_float_only_in_retail_mode()
    {
        int[] fixedPercents = [100, 75, 60, 55, 50, 45, 40, 35, 31, 28];
        int[] retailPercents = [100, 75, 60, 55, 50, 44, 40, 34, 31, 28];
        for (var n = 1; n <= 10; n++)
        {
            Assert.Equal(fixedPercents[n - 1], FellowshipRules.EvenSplitPercent(n, retail: false));
            Assert.Equal(retailPercents[n - 1], FellowshipRules.EvenSplitPercent(n, retail: true));
        }

        Assert.Equal(0, FellowshipRules.EvenSplitPercent(0, false));
        Assert.Equal(0, FellowshipRules.EvenSplitPercent(11, true));
    }

    [Fact]
    public void The_proportional_share_reads_the_level_steps_and_wraps_at_32_bits_only_in_retail_mode()
    {
        // A synthetic level table: level 1 -> 2 costs 100, 2 -> 3 costs 300; level 3 -> 4 costs 2^32 + 100 (the wrap: 100 as 32 bits).
        ulong[] xp = [0, 0, 100, 400, 400 + (1UL << 32) + 100];
        var f = Fellowship(Me, members: [Fellow(Me, "Me", 1), Fellow(Bob, "Bob", 2)]);
        Assert.Equal(25, FellowshipRules.XpPercent(f, f.Members[0], xp, false));
        Assert.Equal(75, FellowshipRules.XpPercent(f, f.Members[1], xp, false));

        var big = Fellowship(Me, members: [Fellow(Me, "Me", 1), Fellow(Bob, "Bob", 3)]);
        Assert.Equal(0, FellowshipRules.XpPercent(big, big.Members[0], xp, false)); // 100 of 2^32+200: 0.0000023
        Assert.Equal(50, FellowshipRules.XpPercent(big, big.Members[0], xp, true)); // 100 of 200 after the wrap
        Assert.Equal(0, FellowshipRules.XpPercent(Fellowship(Me, shareXp: false, members: [Fellow(Me, "Me")]), Fellow(Me, "Me"), xp, false));
        Assert.Equal(75, FellowshipRules.XpPercent(Fellowship(Me, even: true, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob")]), Fellow(Me, "Me"), null, false));
        Assert.Equal(0, FellowshipRules.XpPercent(f, f.Members[0], null, false));

        // An exact 7/20: the default takes floor(700 / 20) = 35; retail holds 0.35 in a float (0.349999994) and truncates to 34 (glitch 6.1e).
        ulong[] steps = [0, 0, 700, 2000];
        var exact = Fellowship(Me, members: [Fellow(Me, "Me", 1), Fellow(Bob, "Bob", 2)]);
        Assert.Equal(35, FellowshipRules.XpPercent(exact, exact.Find(Me)!, steps, false));
        Assert.Equal(34, FellowshipRules.XpPercent(exact, exact.Find(Me)!, steps, true));
    }

    [Fact]
    public void The_leader_buttons_follow_the_selection_and_the_remembered_fellow()
    {
        var f = Fellowship(Me, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob")]);
        Assert.Equal(new FellowshipButtons(N.Ghosted, N.Normal, N.Normal, N.Ghosted, N.Ghosted, N.Normal), FellowshipRules.Buttons(f, Me, 0, false, 0, false));
        Assert.Equal(new FellowshipButtons(N.Ghosted, N.Normal, N.Normal, N.Normal, N.Ghosted, N.Normal), FellowshipRules.Buttons(f, Me, Stranger, true, Me, false));
        Assert.Equal(new FellowshipButtons(N.Normal, N.Normal, N.Normal, N.Ghosted, N.Normal, N.Normal), FellowshipRules.Buttons(f, Me, Bob, true, Bob, false));
        Assert.Equal(N.Ghosted, FellowshipRules.Buttons(f, Me, Stranger, false, 0, false).Recruit); // not a player object

        var full = Fellowship(Me, members: [.. Enumerable.Range(0, 9).Select(i => Fellow(Me + (uint)i, "M" + i))]);
        Assert.True(full.IsFull);
        Assert.Equal(N.Ghosted, FellowshipRules.Buttons(full, Me, Stranger, true, 0, false).Recruit);
    }

    [Fact]
    public void A_non_leader_gets_quit_and_recruit_only_in_an_open_fellowship_and_retail_leaves_recruit_alone()
    {
        var closed = Fellowship(Bob, open: false, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob")]);
        var open = Fellowship(Bob, open: true, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob")]);
        Assert.Equal(new FellowshipButtons(N.Ghosted, N.Normal, N.Ghosted, N.Ghosted, N.Ghosted, N.Ghosted), FellowshipRules.Buttons(closed, Me, Stranger, true, 0, false));
        Assert.Equal(N.Normal, FellowshipRules.Buttons(open, Me, Stranger, true, 0, false).Recruit);
        Assert.Equal(N.Ghosted, FellowshipRules.Buttons(open, Me, Bob, true, 0, false).Recruit);
        Assert.Equal(N.Ghosted, FellowshipRules.Buttons(open, Me, 0, false, 0, retail: false).Recruit); // 6.1b fixed
        Assert.Equal(N.Unchanged, FellowshipRules.Buttons(open, Me, 0, false, 0, retail: true).Recruit); // 6.1b retail
    }

    [Fact]
    public void The_click_errors_are_retails()
    {
        var f = Fellowship(Me, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob")]);
        Assert.Equal(new FellowshipClick(false, Stranger, ErrorLiteral: FellowshipRules.NotInFellowshipLine), FellowshipRules.Leader(f, Me, Stranger));
        Assert.Equal("ID_Fellowship_Error_SelfAlreadyLeader", FellowshipRules.Leader(f, Me, Me).ErrorToken);
        Assert.Equal(new FellowshipClick(true, Bob), FellowshipRules.Leader(f, Me, Bob));
        Assert.Equal("ID_Fellowship_Error_CantRecruitSelf", FellowshipRules.Recruit(f, Me, Me, true).ErrorToken);
        Assert.Equal("ID_Fellowship_Error_PlayerAlreadyInFellowship", FellowshipRules.Recruit(f, Me, Bob, true).ErrorToken);
        Assert.Equal(FellowshipClick.Nothing, FellowshipRules.Recruit(f, Me, Stranger, false));
        Assert.Equal(new FellowshipClick(true, Stranger), FellowshipRules.Recruit(f, Me, Stranger, true));
        Assert.Equal("ID_Fellowship_Error_DismisseeNotInFellowship", FellowshipRules.Dismiss(f, Me, 0).ErrorToken);
        Assert.Equal("ID_Fellowship_Error_CantDismissSelf", FellowshipRules.Dismiss(f, Me, Me).ErrorToken);
        Assert.Equal(new FellowshipClick(true, Bob), FellowshipRules.Dismiss(f, Me, Bob));
    }

    [Fact]
    public void The_chat_lines_are_retails_literals()
    {
        var mine = Fellowship(Me, members: [Fellow(Me, "Me")]);
        var theirs = Fellowship(Bob, open: true, members: [Fellow(Me, "Me"), Fellow(Bob, "Bob")]);
        Assert.Equal("You have created the Fellowship of F.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.FullUpdate, 0, NewFellowship: true), mine, Me));
        Assert.Equal("You have been recruited into the F fellowship, an open fellowship led by Bob.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.FullUpdate, 0, NewFellowship: true), theirs, Me));
        Assert.Null(FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.FullUpdate, 0), mine, Me));
        Assert.Equal("You have disbanded your Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Disbanded, 0, PlayerLed: true), null, Me));
        Assert.Equal("Bob has disbanded your Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Disbanded, 0, LeaderName: "Bob"), null, Me));
        Assert.Equal("Bob has dismissed you from the Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Dismissed, Me, LeaderName: "Bob"), null, Me));
        Assert.Equal("You dismiss Cy from your Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Dismissed, Cy, MemberName: "Cy", PlayerLed: true), mine, Me));
        Assert.Equal("Cy has been dismissed from the Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Dismissed, Cy, MemberName: "Cy"), theirs, Me));
        Assert.Equal("You are no longer a member of the F Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Quit, Me, FellowshipName: "F"), null, Me));
        Assert.Equal("Cy has left your Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Quit, Cy, MemberName: "Cy"), mine, Me));
        Assert.Equal("Cy is now a member of your Fellowship.", FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.FellowAdded, Cy, MemberName: "Cy"), mine, Me));
        Assert.Null(FellowshipRules.ChatLine(new FellowshipChanged(FellowshipChange.Dropped, 0), null, Me));
    }

    [Fact]
    public void The_option_exclusion_sends_the_nested_change_first()
    {
        var on = new HashSet<uint> { FellowshipRules.FellowshipAutoAcceptRequests };
        Assert.Equal([(0x12u, false), (0x02u, true)], FellowshipRules.OptionSends(0x02, true, on.Contains));
        on = [FellowshipRules.IgnoreFellowshipRequests];
        Assert.Equal([(0x02u, false), (0x12u, true)], FellowshipRules.OptionSends(0x12, true, on.Contains));
        Assert.Equal([(0x12u, true)], FellowshipRules.OptionSends(0x12, true, static _ => false));
        Assert.Equal([(0x02u, false)], FellowshipRules.OptionSends(0x02, false, static _ => true));
        Assert.Equal([(0x0Fu, true)], FellowshipRules.OptionSends(0x0F, true, static _ => true));
    }

    [Fact]
    public void Friends_sort_online_first_in_ordinal_order_with_ties_after()
    {
        (string, bool)[] rows = [("Bea", true), ("ann", true), ("Cal", false)];
        Assert.Equal(0, FriendsRules.InsertIndex(rows, "Abe", true));
        Assert.Equal(1, FriendsRules.InsertIndex(rows, "Bea", true)); // after the equal name
        Assert.Equal(2, FriendsRules.InsertIndex(rows, "zed", true)); // before the offline group
        Assert.Equal(2, FriendsRules.InsertIndex(rows, "Abe", false));
        Assert.Equal(3, FriendsRules.InsertIndex(rows, "Dan", false));
    }

    [Fact]
    public void Friends_buttons_follow_the_selection_the_limit_and_in_the_default_the_entry()
    {
        Assert.Equal(new FriendsButtons(N.Ghosted, N.Ghosted, N.Ghosted), FriendsRules.Buttons(false, false, 3, entryEmpty: true, retail: false));
        Assert.Equal(new FriendsButtons(N.Normal, N.Ghosted, N.Ghosted), FriendsRules.Buttons(false, false, 3, entryEmpty: true, retail: true)); // 6.2b
        Assert.Equal(new FriendsButtons(N.Normal, N.Normal, N.Ghosted), FriendsRules.Buttons(true, false, 3, entryEmpty: false, retail: false));
        Assert.Equal(new FriendsButtons(N.Normal, N.Normal, N.Normal), FriendsRules.Buttons(true, true, 3, false, false));
        Assert.Equal(N.Ghosted, FriendsRules.Buttons(true, true, 50, false, true).Add);
        Assert.Equal(N.Unchanged, FriendsRules.AddAfterTyping(50, false));
        Assert.Equal(N.Ghosted, FriendsRules.AddAfterTyping(3, true));
        Assert.Equal(N.Normal, FriendsRules.AddAfterTyping(3, false));
    }

    [Fact]
    public void The_friends_command_lines_and_the_remove_match()
    {
        Assert.Equal(["Your friends list is empty!"], FriendsRules.DisplayLines(0, [], false));
        Assert.Equal(["Your friends:", "  Ann (Online)", "  Cal"], FriendsRules.DisplayLines(2, [("Ann", true), ("Cal", false)], false));
        Assert.Equal(["Your friends:", "  Ann (Online)"], FriendsRules.DisplayLines(2, [("Ann", true), ("Cal", false)], true));
        Assert.Equal(["Your friends:", "  You have no friends that are online."], FriendsRules.DisplayLines(1, [("Cal", false)], true));
        Assert.Equal(["Your friends:", "  Cal"], FriendsRules.DisplayLines(1, [("Cal", false)], false));

        FriendRecord[] list = [new(1, false, 0, "+Admin"), new(2, true, 0, "Ann"), new(3, true, 0, "ann")];
        Assert.Equal(1u, FriendsRules.FindForRemove(list, "admin")!.Id);
        Assert.Equal(2u, FriendsRules.FindForRemove(list, "ANN")!.Id); // the first in list order
        Assert.Null(FriendsRules.FindForRemove(list, "Bob"));
        Assert.Equal((2, 0x1000u), (FriendsRules.AppearOffline.Word, FriendsRules.AppearOffline.Mask));
    }
}
