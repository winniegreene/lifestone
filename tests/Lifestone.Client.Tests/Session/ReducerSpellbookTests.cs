using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The spellbook read model (M3 1.2 lane s1; <see cref="Spellbook"/>): filled from the PlayerDescription (the known spells, the eight favourite bars in order, the filters, the desired components) and
/// grown by GameEvent 0x02C1 (<c>ClientMagicSystem::Handle_Magic__UpdateSpell</c>). ACE sends "You learn the X spell." as its own chat message, so the reducer composes no line for 0x02C1.
/// </summary>
public sealed class ReducerSpellbookTests
{
    private const uint Player = ReducerHarness.PlayerGuid;

    /// <summary>A harness that also records <see cref="SpellbookChanged"/> (the shared harness tracks a fixed list of events).</summary>
    private static ReducerHarness Rig()
    {
        var h = new ReducerHarness();
        return h;
    }

    private static ReducerHarness LiveDescription()
    {
        var h = Rig();
        h.EnterWorld();
        InboundDispatcher.Dispatch(h.Context, PlayerDescriptionCostTests.LiveShaped(Player), h.Reducer);
        return h;
    }

    [Fact]
    public void Nothing_is_known_until_the_description_arrives()
    {
        var book = new ReducerHarness().State.Self.Spellbook;

        Assert.False(book.IsKnown);
        Assert.Equal(0, book.Count);
        Assert.False(book.Knows(1));
        Assert.Empty(book.SpellBars);
        Assert.Empty(book.Bar(0));
        Assert.Empty(book.DesiredComponents);
    }

    [Fact]
    public void The_description_fills_the_spells_the_eight_bars_in_order_and_the_desired_components()
    {
        var h = LiveDescription();
        var book = h.State.Self.Spellbook;

        Assert.True(book.IsKnown);
        Assert.Equal(400, book.Count);
        Assert.True(book.Knows(1));
        Assert.True(book.Knows(400));
        Assert.False(book.Knows(401));
        Assert.True(book.TryGetValue(7, out _));
        Assert.Equal(8, book.SpellBars.Length);
        Assert.Equal(Enumerable.Range(1, 12).Select(i => (uint)i), book.Bar(0).ToArray());
        Assert.Equal(Enumerable.Range(1, 12).Select(i => (uint)(7 * 20 + i)), book.Bar(7).ToArray());
        Assert.Empty(book.Bar(8));
        Assert.Empty(book.Bar(-1));
        Assert.Equal(30, book.DesiredComponents.Length);
        Assert.Equal(new DesiredComponentDesc(1, 10), book.DesiredComponents[0]);
        Assert.Equal(new DesiredComponentDesc(30, 300), book.DesiredComponents[29]);
        Assert.Equal(256, book.DesiredComponentBuckets);
        var changed = Assert.Single(h.Of<SpellbookChanged>());
        Assert.Equal(new SpellbookChanged(SpellbookChange.Description, 0, 400, true), changed);
    }

    [Fact]
    public void The_description_carries_the_filters_and_the_bars_exactly_as_decoded()
    {
        var h = Rig();
        h.EnterWorld();
        ImmutableArray<ImmutableArray<uint>> bars = [[5u, 6u], [], [9u]];

        h.Reducer.OnPlayerDescription(
            h.Context,
            new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { SpellbookFilters = 0x1234, SpellBars = bars, Spells = ImmutableDictionary<uint, float>.Empty.Add(5, 1.5f) });

        var book = h.State.Self.Spellbook;
        Assert.Equal(0x1234u, book.Filters);
        Assert.Equal([5u, 6u], book.Bar(0).ToArray());
        Assert.Empty(book.Bar(1));
        Assert.Equal([9u], book.Bar(2).ToArray());
        Assert.True(book.TryGetValue(5, out var value));
        Assert.Equal(1.5f, value);
    }

    [Fact]
    public void A_learned_spell_joins_the_book_with_the_value_zero_and_announces_it()
    {
        var h = LiveDescription();
        var book = h.State.Self.Spellbook;
        h.ClearEvents();
        var chatBefore = h.State.Chat.Count;

        var result = InboundDispatcher.Dispatch(h.Context, AceM3Writers.MagicUpdateSpell(Player, 31, 0x0C8B), h.Reducer);

        Assert.Equal(DispatchOutcome.Decoded, result.Outcome);
        Assert.Equal(401, book.Count);
        Assert.True(book.Knows(0x0C8B));
        Assert.True(book.TryGetValue(0x0C8B, out var value));
        Assert.Equal(0f, value);
        Assert.Equal(new SpellbookChanged(SpellbookChange.Learned, 0x0C8B, 401, true), Assert.Single(h.Of<SpellbookChanged>()));
        Assert.Equal(chatBefore, h.State.Chat.Count); // ACE's own chat message says "You learn the X spell."
        Assert.Equal(0, h.Reducer.Counters.DecodedNotApplied);
    }

    [Fact]
    public void A_spell_the_book_already_holds_keeps_its_value_and_is_reported_as_not_new()
    {
        var h = Rig();
        h.EnterWorld();
        h.Reducer.OnPlayerDescription(
            h.Context,
            new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Spells = ImmutableDictionary<uint, float>.Empty.Add(0x0C8B, 1.25f) });
        h.ClearEvents();

        InboundDispatcher.Dispatch(h.Context, AceM3Writers.MagicUpdateSpell(Player, 31, 0x0C8B), h.Reducer);

        var book = h.State.Self.Spellbook;
        Assert.Equal(1, book.Count);
        Assert.True(book.TryGetValue(0x0C8B, out var value));
        Assert.Equal(1.25f, value);
        Assert.False(Assert.Single(h.Of<SpellbookChanged>()).IsNew);
    }

    [Fact]
    public void A_new_description_replaces_the_book()
    {
        var h = LiveDescription();
        var book = h.State.Self.Spellbook;
        InboundDispatcher.Dispatch(h.Context, AceM3Writers.MagicUpdateSpell(Player, 31, 0x0C8B), h.Reducer);

        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(Player, 2, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg());

        Assert.True(book.IsKnown);
        Assert.Equal(0, book.Count);
        Assert.Empty(book.SpellBars);
        Assert.Empty(book.DesiredComponents);
    }

    [Fact]
    public void Leaving_the_world_clears_the_book_with_the_qualities()
    {
        var h = LiveDescription();
        var book = h.State.Self.Spellbook;
        Assert.Equal(400, book.Count);

        h.Reducer.OnCharacterLogOff(h.Context);

        Assert.False(book.IsKnown);
        Assert.Equal(0, book.Count);
        Assert.Empty(book.SpellBars);
        Assert.False(h.State.Self.Qualities.IsKnown);
    }

    [Fact]
    public void The_desired_components_walk_in_the_hash_tables_bucket_order_newest_first_in_a_bucket()
    {
        // PackableHashTable::UnPack (11.6096 0x005D5E40) takes the description's bucket count; PackableHashTable::add (11.4186 0x0052D370) puts a new key at its bucket's head; the iterator walks the
        // buckets from 0 (gmVendorUI::FillComponentList 0x004C5130). With 16 buckets: 33 and 17 share bucket 1 (17 newer), 2 is bucket 2, 20 is bucket 4.
        var h = Rig();
        h.EnterWorld();
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            DesiredComponents = [new DesiredComponentDesc(20, 1), new DesiredComponentDesc(33, 2), new DesiredComponentDesc(2, 3), new DesiredComponentDesc(17, 4)],
            DesiredComponentBuckets = 16,
        });
        var book = h.State.Self.Spellbook;
        Assert.Equal([20u, 33u, 2u, 17u], book.DesiredComponents.Select(static d => d.ComponentId)); // the description's order stays the book's
        Assert.Equal([17u, 33u, 2u, 20u], book.DesiredComponentsInWalkOrder().Select(static d => d.Wcid));

        // A component set to 0 keeps its key: raised again, it walks at its old place. A new one in bucket 1 goes first in it.
        h.Reducer.ApplyDesiredComponentLevel(33, 0);
        h.Reducer.ApplyDesiredComponentLevel(33, 5);
        h.Reducer.ApplyDesiredComponentLevel(49, 6);
        Assert.Equal([49u, 17u, 33u, 2u, 20u], book.DesiredComponentsInWalkOrder().Select(static d => d.Wcid));

        // The clear deletes the table; the client's next set makes one of 256 buckets (PlayerModule::SetDesiredCompLevel 0x005D5A90).
        h.Reducer.ApplyDesiredComponentLevel(0, Spellbook.ClearDesiredComponentsAmount);
        Assert.Equal(0, book.DesiredComponentBuckets);
        h.Reducer.ApplyDesiredComponentLevel(300, 1);
        h.Reducer.ApplyDesiredComponentLevel(10, 1);
        Assert.Equal(Spellbook.ClientDesiredComponentBuckets, book.DesiredComponentBuckets);
        Assert.Equal([10u, 300u], book.DesiredComponentsInWalkOrder().Select(static d => d.Wcid)); // bucket 10 before 300 % 256 = 44
    }

    [Fact]
    public void A_0_is_a_key_the_walk_passes_with_its_0_and_the_clear_deletes_it_with_the_table()
    {
        // PlayerModule::SetDesiredCompLevel (11.6096 0x005D5A90) adds any amount from 0 to 5000 as a key or stores it in place; PlayerModule::ClearDesiredCompList (0x005D3A00) deletes the table
        // whatever it holds. With 16 buckets, 20 and 276 share bucket 4; with 256, bucket 20.
        var h = Rig();
        h.EnterWorld();
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            DesiredComponents = [new DesiredComponentDesc(20, 1)],
            DesiredComponentBuckets = 16,
        });
        var book = h.State.Self.Spellbook;

        h.Reducer.ApplyDesiredComponentLevel(276, 0); // never held: a key holding 0, no row
        Assert.Equal([20u], book.DesiredComponents.Select(static d => d.ComponentId));
        Assert.Equal([(276u, 0), (20u, 1)], book.DesiredComponentsInWalkOrder());

        h.Reducer.ApplyDesiredComponentLevel(20, 0); // held: the row goes, the key stays with 0
        Assert.Empty(book.DesiredComponents);
        Assert.Equal([(276u, 0), (20u, 0)], book.DesiredComponentsInWalkOrder());

        // The clear deletes the table with no row held; the next sets make a new one, so the keys are new: 20, set last, walks first in its bucket.
        h.Reducer.ApplyDesiredComponentLevel(0, Spellbook.ClearDesiredComponentsAmount);
        Assert.Equal(0, book.DesiredComponentBuckets);
        Assert.Empty(book.DesiredComponentsInWalkOrder());
        h.Reducer.ApplyDesiredComponentLevel(276, 3);
        h.Reducer.ApplyDesiredComponentLevel(20, 2);
        Assert.Equal(Spellbook.ClientDesiredComponentBuckets, book.DesiredComponentBuckets);
        Assert.Equal([(20u, 2), (276u, 3)], book.DesiredComponentsInWalkOrder());
    }
}
