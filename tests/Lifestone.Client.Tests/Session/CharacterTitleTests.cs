using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

/// <summary>ACE's title events as ACE writes them (@95ef426d: <c>GameEventCharacterTitle.cs</c> 1, title, count, ids; <c>GameEventUpdateTitle.cs</c> title, u32 set-as-display), for the client's tests (retail-gap S15).</summary>
internal static class AceTitleEvents
{
    public static byte[] Table(uint player, uint sequence, uint display, params uint[] titles)
    {
        var payload = new byte[12 + (4 * titles.Length)];
        BitConverter.GetBytes(1u).CopyTo(payload, 0);
        BitConverter.GetBytes(display).CopyTo(payload, 4);
        BitConverter.GetBytes((uint)titles.Length).CopyTo(payload, 8);
        for (var i = 0; i < titles.Length; i++)
        {
            BitConverter.GetBytes(titles[i]).CopyTo(payload, 12 + (4 * i));
        }

        return AceWireWriters.GameEvent(player, sequence, GameEventTypes.CharacterTitle, payload);
    }

    public static byte[] AddOrSet(uint player, uint sequence, uint title, bool setAsDisplay) =>
        AceWireWriters.GameEvent(player, sequence, GameEventTypes.AddOrSetCharacterTitle, [.. BitConverter.GetBytes(title), .. BitConverter.GetBytes(Convert.ToUInt32(setAsDisplay))]);
}

/// <summary>
/// Retail-gap S15, the read model: the player's character titles (<see cref="GameState.Titles"/>) as retail's notices keep the titles tab's copy (<c>CM_Social::DispatchUI_CharacterTitleTable</c>,
/// 11.6096 0x006A6CB0; <c>ClientUISystem::Handle_Social__AddOrSetCharacterTitle</c>, 0x00565000), and the set-display action's gate, send and answer.
/// </summary>
public sealed class CharacterTitleTests
{
    private const uint Player = WorldActionRig.Player;

    private static WorldActionRig InWorld()
    {
        var r = new WorldActionRig();
        r.H.R.ClearEvents();
        return r;
    }

    [Fact]
    public void The_table_replaces_the_titles_in_the_message_s_order()
    {
        var r = InWorld();
        Assert.False(r.H.R.State.Titles.IsKnown);

        r.Raw(AceTitleEvents.Table(Player, 1, 14, 14, 1, 7));
        var titles = r.H.R.State.Titles;
        Assert.True(titles.IsKnown);
        Assert.Equal(14u, titles.DisplayTitle);
        Assert.Equal([14u, 1u, 7u], titles.Titles);
        Assert.Equal(1, titles.Revision);
        Assert.Equal(new CharacterTitlesChanged(CharacterTitleChange.Table, 14), Assert.Single(r.H.R.Of<CharacterTitlesChanged>()));

        r.Raw(AceTitleEvents.Table(Player, 2, 1, 1));
        Assert.Equal([1u], titles.Titles);
        Assert.Equal(2, titles.Revision);
        Assert.Equal(2, r.H.R.Reducer.LoginNoticeCount(GameEventTypes.CharacterTitle));
    }

    [Fact]
    public void An_add_goes_to_the_head_and_an_add_and_set_also_moves_the_display_title()
    {
        var r = InWorld();
        r.Raw(AceTitleEvents.Table(Player, 1, 1, 1, 14));

        r.Raw(AceTitleEvents.AddOrSet(Player, 2, 7, setAsDisplay: false));
        Assert.Equal([7u, 1u, 14u], r.H.R.State.Titles.Titles);
        Assert.Equal(1u, r.H.R.State.Titles.DisplayTitle);

        r.Raw(AceTitleEvents.AddOrSet(Player, 3, 9, setAsDisplay: true));
        Assert.Equal([9u, 7u, 1u, 14u], r.H.R.State.Titles.Titles);
        Assert.Equal(9u, r.H.R.State.Titles.DisplayTitle);

        r.Raw(AceTitleEvents.AddOrSet(Player, 4, 14, setAsDisplay: true)); // a held title: no add, the display moves
        Assert.Equal([9u, 7u, 1u, 14u], r.H.R.State.Titles.Titles);
        Assert.Equal(14u, r.H.R.State.Titles.DisplayTitle);
        Assert.Equal(4, r.H.R.State.Titles.Revision);
        Assert.Equal(
            [
                new CharacterTitlesChanged(CharacterTitleChange.Table, 1), new CharacterTitlesChanged(CharacterTitleChange.Added, 7), new CharacterTitlesChanged(CharacterTitleChange.Added, 9),
                new CharacterTitlesChanged(CharacterTitleChange.Display, 9), new CharacterTitlesChanged(CharacterTitleChange.Display, 14),
            ],
            r.H.R.Of<CharacterTitlesChanged>());
    }

    [Fact]
    public void A_held_title_added_again_changes_nothing_and_an_add_before_the_table_makes_it_known()
    {
        var r = InWorld();
        r.Raw(AceTitleEvents.AddOrSet(Player, 1, 5, setAsDisplay: false)); // retail's notices work on the default table
        Assert.True(r.H.R.State.Titles.IsKnown);
        Assert.Equal([5u], r.H.R.State.Titles.Titles);
        Assert.Equal(0u, r.H.R.State.Titles.DisplayTitle);

        var revision = r.H.R.State.Titles.Revision;
        r.H.R.ClearEvents();
        r.Raw(AceTitleEvents.AddOrSet(Player, 2, 5, setAsDisplay: false)); // gmCharacterTitleUI::RecvNotice_AddCharacterTitle finds it and does nothing
        Assert.Equal(revision, r.H.R.State.Titles.Revision);
        Assert.Empty(r.H.R.Of<CharacterTitlesChanged>());
    }

    [Fact]
    public void A_malformed_add_or_set_is_reported_and_leaves_the_table_and_the_world_exit_empties_it()
    {
        var r = InWorld();
        r.Raw(AceTitleEvents.Table(Player, 1, 1, 1));
        var shortOne = AceWireWriters.GameEvent(Player, 2, GameEventTypes.AddOrSetCharacterTitle, BitConverter.GetBytes(7u));
        Assert.Equal(Lifestone.Net.Dispatch.DispatchOutcome.Malformed, Lifestone.Net.Dispatch.InboundDispatcher.Dispatch(r.H.R.Context, shortOne, r.H.R.Reducer).Outcome);
        Assert.Equal([1u], r.H.R.State.Titles.Titles);

        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        Assert.False(r.H.R.State.Titles.IsKnown);
        Assert.Empty(r.H.R.State.Titles.Titles);
        Assert.Equal(new CharacterTitlesChanged(CharacterTitleChange.Cleared, 0), r.H.R.Of<CharacterTitlesChanged>()[^1]);
    }

    [Fact]
    public void Set_display_sends_0x002C_and_is_confirmed_when_the_answer_arrives()
    {
        var r = InWorld();
        r.Raw(AceTitleEvents.Table(Player, 1, 1, 1, 14));

        var set = r.Api.SetDisplayTitle(14, ActionSource.Ui);
        r.Tick();
        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.SetDisplayTitle));
        Assert.Equal(14u, sent.Guid);
        Assert.Equal(ActionKind.SetDisplayTitle, set.Kind);
        Assert.False(set.IsCompleted);

        r.Raw(AceTitleEvents.AddOrSet(Player, 2, 7, setAsDisplay: false)); // another title's add does not answer it
        r.Tick();
        Assert.False(set.IsCompleted);

        r.Raw(AceTitleEvents.AddOrSet(Player, 3, 14, setAsDisplay: true));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, set.Outcome!.Value.Kind);
    }

    [Fact]
    public void Set_display_is_refused_for_no_title_an_unknown_table_an_unheld_title_the_display_title_and_outside_the_world_and_times_out_unanswered()
    {
        var r = InWorld();
        var early = r.Api.SetDisplayTitle(1, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, early.Outcome!.Value.Kind);
        Assert.Contains("0x0029", early.Outcome.Value.Detail, StringComparison.Ordinal);

        r.Raw(AceTitleEvents.Table(Player, 1, 1, 1, 14));
        var zero = r.Api.SetDisplayTitle(0, ActionSource.Ui);
        var notHeld = r.Api.SetDisplayTitle(200, ActionSource.Ui);
        var display = r.Api.SetDisplayTitle(1, ActionSource.Ui);
        r.Tick();
        Assert.Contains("title 0", zero.Outcome!.Value.Detail, StringComparison.Ordinal);
        Assert.Contains("holds no title 200", notHeld.Outcome!.Value.Detail, StringComparison.Ordinal); // ACE would grant it: never sent
        Assert.Contains("display title already", display.Outcome!.Value.Detail, StringComparison.Ordinal);
        Assert.Empty(r.H.Net.Of(FakeSendKind.SetDisplayTitle));

        var silent = r.Api.SetDisplayTitle(14, ActionSource.Ui);
        r.Tick();
        r.Tick(ActionPolicyTitles.SetDisplaySeconds + 1);
        Assert.Equal(ActionOutcomeKind.TimedOut, silent.Outcome!.Value.Kind);

        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        var outside = r.Api.SetDisplayTitle(14, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, outside.Outcome!.Value.Kind);
    }
}
