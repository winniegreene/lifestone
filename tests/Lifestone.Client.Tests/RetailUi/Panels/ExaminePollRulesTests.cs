using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The examine window's re-ask and selection rules (<see cref="ExaminePollRules"/>): <c>gmExaminationUI::UseTime</c> (11.6096 0x004AB8B0) re-asks while the window shows, the clock has reached the next time and the player is out of
/// peace, for a creature with a current id only; <c>RecvNotice_SelectionChanged</c> (0x004AB750) follows a changed selection while the window shows.
/// </summary>
public sealed class ExaminePollRulesTests
{
    [Fact]
    public void The_re_ask_period_is_the_clients_three_quarters_of_a_second() => Assert.Equal(0.75, ExaminePollRules.PollSeconds);

    [Theory]
    [InlineData(true, 1.0, 1.0, 2, true)] // melee, the time reached
    [InlineData(true, 1.5, 1.0, 4, true)] // missile
    [InlineData(true, 1.5, 1.0, 8, true)] // magic
    [InlineData(true, 0.9, 1.0, 2, false)] // not yet
    [InlineData(false, 1.5, 1.0, 2, false)] // the window hidden
    [InlineData(true, 1.5, 1.0, 1, false)] // peace (non-combat)
    [InlineData(true, 1.5, 1.0, 0, false)] // no 0x02CD yet: retail's client mode starts at 1, so 0 is peace too
    public void The_re_ask_is_due_only_while_shown_on_time_and_out_of_peace(bool visible, double now, double next, int mode, bool due) =>
        Assert.Equal(due, ExaminePollRules.PollDue(visible, now, next, mode));

    [Theory]
    [InlineData(ExamineKind.Creature, 0x7A9B4027u, true)]
    [InlineData(ExamineKind.Creature, 0u, false)] // no answer yet: nothing current
    [InlineData(ExamineKind.Item, 0x80000A01u, false)] // items never re-ask
    [InlineData(ExamineKind.None, 0x7A9B4027u, false)]
    public void Only_a_creature_with_a_current_id_is_asked_again(ExamineKind kind, uint current, bool asks) =>
        Assert.Equal(asks, ExaminePollRules.PollAsks(kind, current));

    [Theory]
    [InlineData(true, 5u, 5u, 1u, 0u, ExamineFollow.None)] // unchanged
    [InlineData(false, 5u, 4u, 1u, 0u, ExamineFollow.None)] // the window hidden
    [InlineData(true, 0u, 4u, 1u, 0u, ExamineFollow.Hide)] // the selection cleared
    [InlineData(true, 5u, 4u, 1u, 0u, ExamineFollow.Examine)] // a new object
    [InlineData(true, 1u, 4u, 1u, 0u, ExamineFollow.None)] // the object shown: no second Identify
    [InlineData(true, 6u, 4u, 1u, 6u, ExamineFollow.None)] // the object awaited
    public void The_window_follows_a_changed_selection_while_it_shows(bool visible, uint selected, uint lastSeen, uint shown, uint awaiting, ExamineFollow follow) =>
        Assert.Equal(follow, ExaminePollRules.Follow(visible, selected, lastSeen, shown, awaiting));

    [Fact]
    public void A_selection_changed_while_hidden_is_not_a_change_at_the_first_visible_frame()
    {
        // The caller tracks the selection every frame, shown or not (retail's notice fires on the change itself). Hidden: the selection goes 4 -> 5 and is seen; the window then opens on another object (7);
        // the first visible frame compares 5 with 5 and does nothing, so the window keeps the object the player asked for.
        var lastSeen = 4u;
        Assert.Equal(ExamineFollow.None, ExaminePollRules.Follow(false, 5, lastSeen, 0, 0));
        lastSeen = 5;
        Assert.Equal(ExamineFollow.None, ExaminePollRules.Follow(true, 5, lastSeen, 0, 7));
    }
}
