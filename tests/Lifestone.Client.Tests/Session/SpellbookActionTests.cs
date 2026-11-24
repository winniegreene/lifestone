using System.Collections.Immutable;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail gap S09: the spellbook's three actions through the Action API, and GameEvent 0x01A8 in the reducer. RemoveSpell (GameAction 0x01A8), SetSpellbookFilters (0x0286) and SetDesiredComponentLevel (0x0224) each send once
/// and complete Sent (ACE answers only a known removal, with its event); the filter word and the desired table change at the send as retail's player module stores them; the refusals are the player module's bounds; a
/// removal event takes a known spell out (IsNew true) and publishes an unknown one too (IsNew false), as <c>Handle_Magic__RemoveSpell</c> notifies either way.
/// </summary>
public sealed class SpellbookActionTests
{
    private const uint Player = WorldActionRig.Player;

    private static WorldActionRig InWorld(uint filters = 0x3FFF, params uint[] spells)
    {
        var r = new WorldActionRig();
        var book = ImmutableDictionary.CreateBuilder<uint, float>();
        foreach (var id in spells)
        {
            book[id] = 2f;
        }

        r.H.R.Reducer.OnPlayerDescription(
            r.H.R.Context,
            new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Spells = book.ToImmutable(), SpellbookFilters = filters, DesiredComponents = [new DesiredComponentDesc(691, 50), new DesiredComponentDesc(692, 20)] });
        r.H.R.ClearEvents();
        return r;
    }

    private static byte[] RemoveSpellEvent(uint sequence, ushort spell) =>
        AceWireWriters.GameEvent(Player, sequence, GameEventTypes.MagicRemoveSpell, [(byte)spell, (byte)(spell >> 8), 0, 0]);

    [Fact]
    public void RemoveSpell_sends_0x01A8_once_and_the_answer_takes_the_spell_out_of_the_book()
    {
        var r = InWorld(spells: [1, 2, 3]);
        var handle = r.Api.RemoveSpell(2, ActionSource.Ui);
        r.Tick();
        Assert.Equal(2u, Assert.Single(r.H.Net.Of(FakeSendKind.RemoveSpell)).Guid);
        Assert.Equal(ActionOutcomeKind.Sent, handle.Outcome!.Value.Kind);
        Assert.True(r.H.State.Self.Spellbook.Knows(2)); // the book changes on the answer, not the send

        r.Raw(RemoveSpellEvent(5, 2));
        Assert.False(r.H.State.Self.Spellbook.Knows(2));
        Assert.Equal(new SpellbookChanged(SpellbookChange.Removed, 2, 2, true), r.H.R.Of<SpellbookChanged>()[^1]);

        r.Raw(RemoveSpellEvent(6, 9)); // a spell the book never held: nothing changes, the notice still goes out
        Assert.Equal(2, r.H.State.Self.Spellbook.Count);
        Assert.Equal(new SpellbookChanged(SpellbookChange.Removed, 9, 2, false), r.H.R.Of<SpellbookChanged>()[^1]);
    }

    [Fact]
    public void RemoveSpell_is_refused_for_spell_0_and_outside_the_world_and_not_for_a_spell_the_book_lacks()
    {
        var r = InWorld(spells: [1]);
        var zero = r.Api.RemoveSpell(0, ActionSource.Ui);
        var unknown = r.Api.RemoveSpell(77, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, zero.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Sent, unknown.Outcome!.Value.Kind); // retail sends what its selection names; ACE logs and answers nothing
        Assert.Equal(77u, Assert.Single(r.H.Net.Of(FakeSendKind.RemoveSpell)).Guid);

        var away = new WorldActionRig(present: false);
        var outside = away.Api.RemoveSpell(1, ActionSource.Ui);
        away.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, outside.Outcome!.Value.Kind);
        Assert.Empty(away.H.Net.Of(FakeSendKind.RemoveSpell));
    }

    [Fact]
    public void SetSpellbookFilters_sends_0x0286_and_the_book_takes_the_word_at_the_send_and_the_next_options_block_packs_it()
    {
        var r = InWorld(filters: 0x3FFF);
        var handle = r.Api.SetSpellbookFilters(0x3FF7, ActionSource.Ui);
        r.Tick();
        Assert.Equal(0x3FF7u, Assert.Single(r.H.Net.Of(FakeSendKind.SpellbookFilter)).Guid);
        Assert.Equal(ActionOutcomeKind.Sent, handle.Outcome!.Value.Kind);
        Assert.Equal(0x3FF7u, r.H.State.Self.Spellbook.Filters);
        Assert.Equal(new SpellbookChanged(SpellbookChange.Filters, 0, 0, true), Assert.Single(r.H.R.Of<SpellbookChanged>()));

        // A SetCharacterOptions built afterwards carries the live word, as retail's player module does (ACE discards it there; 0x0286 is what saves it).
        Assert.Equal(0x3FF7u, SetCharacterOptionsTracker.Build(r.H.State.Self, 0, 0).SpellbookFilters);

        // The same word again changes nothing in the book and publishes nothing.
        r.Api.SetSpellbookFilters(0x3FF7, ActionSource.Ui);
        r.Tick();
        Assert.Equal(2, r.H.Net.Of(FakeSendKind.SpellbookFilter).Count);
        Assert.Single(r.H.R.Of<SpellbookChanged>());
    }

    [Fact]
    public void SetDesiredComponentLevel_sends_0x0224_and_the_table_replaces_adds_and_on_0_removes_the_row()
    {
        var r = InWorld();
        r.Api.SetDesiredComponentLevel(691, 75, ActionSource.Ui);
        r.Api.SetDesiredComponentLevel(700, 5, ActionSource.Ui);
        r.Api.SetDesiredComponentLevel(692, 0, ActionSource.Ui);
        r.Tick();
        Assert.Equal([(691u, 75), (700u, 5), (692u, 0)], r.H.Net.Of(FakeSendKind.SetDesiredComponentLevel).Select(s => (s.Guid, s.Index)));
        Assert.Equal([new DesiredComponentDesc(691, 75), new DesiredComponentDesc(700, 5)], r.H.State.Self.Spellbook.DesiredComponents.ToArray());
        Assert.All(r.H.R.Of<SpellbookChanged>(), e => Assert.Equal(SpellbookChange.DesiredComponents, e.Change));
        Assert.Equal([691u, 700u, 692u], r.H.R.Of<SpellbookChanged>().Select(e => e.SpellId)); // the event's id is the weenie class
    }

    [Theory]
    [InlineData(0u, 10)]
    [InlineData(691u, -1)]
    [InlineData(691u, Spellbook.MaxDesiredComponentLevel + 1)]
    public void SetDesiredComponentLevel_is_refused_for_no_component_and_an_amount_outside_the_player_modules_bounds(uint wcid, int amount)
    {
        var r = InWorld();
        var handle = r.Api.SetDesiredComponentLevel(wcid, amount, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, handle.Outcome!.Value.Kind);
        Assert.Empty(r.H.Net.Of(FakeSendKind.SetDesiredComponentLevel));
        Assert.Equal(50, r.H.State.Self.Spellbook.DesiredComponents[0].Amount);
    }

    [Fact]
    public void Retail_s_clear_sends_wcid_0_and_minus_1_and_empties_the_table_once()
    {
        // /fillcomps clear (ClientCommunicationSystem::DoFillComponents, 11.6096 0x00570B20): Event_SetDesiredComponentLevel(0, -1), then PlayerModule::ClearDesiredCompList (0x005D3A00).
        var r = InWorld();
        r.Api.SetDesiredComponentLevel(700, 5, ActionSource.Ui);
        r.Tick();
        Assert.Equal(3, r.H.State.Self.Spellbook.DesiredComponents.Length);
        var events = r.H.R.Of<SpellbookChanged>().Count();

        var handle = r.Api.SetDesiredComponentLevel(0, Spellbook.ClearDesiredComponentsAmount, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Sent, handle.Outcome!.Value.Kind);
        Assert.Equal((0u, -1), r.H.Net.Of(FakeSendKind.SetDesiredComponentLevel).Select(s => (s.Guid, s.Index)).Last());
        Assert.Empty(r.H.State.Self.Spellbook.DesiredComponents);
        Assert.Equal(events + 1, r.H.R.Of<SpellbookChanged>().Count());
        Assert.Equal(SpellbookChange.DesiredComponents, r.H.R.Of<SpellbookChanged>().Last().Change);

        r.Api.SetDesiredComponentLevel(0, Spellbook.ClearDesiredComponentsAmount, ActionSource.Ui); // an empty table: sent again, nothing to publish
        r.Tick();
        Assert.Equal(events + 1, r.H.R.Of<SpellbookChanged>().Count());
    }

    [Fact]
    public void A_description_replaces_the_filters_and_the_desired_table_the_client_set()
    {
        var r = InWorld(filters: 0x3FFF);
        r.Api.SetSpellbookFilters(0x1, ActionSource.Ui);
        r.Api.SetDesiredComponentLevel(691, 9, ActionSource.Ui);
        r.Tick();
        r.H.R.Reducer.OnPlayerDescription(r.H.R.Context, new GameEventHeader(Player, 2, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { SpellbookFilters = 0x3FFE });
        Assert.Equal(0x3FFEu, r.H.State.Self.Spellbook.Filters);
        Assert.Empty(r.H.State.Self.Spellbook.DesiredComponents);
    }
}
