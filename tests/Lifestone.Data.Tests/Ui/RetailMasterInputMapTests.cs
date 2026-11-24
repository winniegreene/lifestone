using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// The live key map (docs/retail-ui.md section 21.8.2): retail's add and merge rules (<c>CInputMap::AddMapping</c> 11.6096 0x0068FEE0, <c>CMasterInputMap::Merge</c>
/// 0x00690640), the unbind calls, and the defaults the dats give.
/// </summary>
public sealed class RetailMasterInputMapTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint MapA = 0x10;
    private const uint MapB = 0x20;
    private const uint MapC = 0x30;

    private static RetailQualifiedControl Key(int dik, uint meta = 0, uint activation = RetailQualifiedControl.Click) => new(new RetailControl((uint)dik << 16), meta, activation);

    // A and B conflict; C conflicts with nothing but itself.
    private static IReadOnlyList<uint> Conflicts(uint map) => map switch
    {
        MapA => [MapA, MapB],
        MapB => [MapB, MapA],
        _ => [map],
    };

    [Fact]
    public void An_exact_duplicate_keeps_its_action_moves_to_the_end_and_counts_as_added()
    {
        var map = new RetailMasterInputMap(Conflicts);
        Assert.True(map.AddMapping(MapA, 100, Key(0x10)));
        Assert.True(map.AddMapping(MapA, 101, Key(0x11)));
        Assert.True(map.AddMapping(MapA, 999, Key(0x10)));
        Assert.Equal([(Key(0x11), 101u), (Key(0x10), 100u)], map.BindingsOf(MapA));
    }

    [Fact]
    public void The_equality_rule_follows_the_event_flag_on_each_side()
    {
        const uint Flag = 0x80000000;
        Assert.True(Key(0x10, activation: 3).Matches(Key(0x10, activation: 1))); // neither flagged: same meta, a shared bit
        Assert.False(Key(0x10, activation: 3).Matches(Key(0x10, activation: 4)));
        Assert.False(Key(0x10, meta: 0x40000000).Matches(Key(0x10)));
        Assert.True(Key(0x10, meta: 0xC0000000, activation: Flag | 1).Matches(Key(0x10, meta: 0x40000000, activation: 1))); // the flagged side holds the other's meta keys
        Assert.False(Key(0x10, meta: 0x40000000, activation: Flag | 1).Matches(Key(0x10, meta: 0xC0000000, activation: 1)));
        Assert.True(Key(0x10, meta: 0x40000000, activation: 1).Matches(Key(0x10, meta: 0xC0000000, activation: Flag | 1)));
        Assert.True(Key(0x10, activation: Flag | 1).Matches(Key(0x10, activation: Flag | 1))); // both flagged: exact
        Assert.False(Key(0x10, activation: Flag | 1).Matches(Key(0x10, activation: Flag | 3)));
        Assert.False(Key(0x11).Matches(Key(0x10)));
    }

    [Fact]
    public void A_same_key_binding_with_a_shared_activation_bit_is_kept_and_a_conflict_is_refused_before_it_is_looked_for()
    {
        // The review's case: a file binds X Down to an action in a map, then the defaults' merge brings X Click to another: only X Down stays, on its own action.
        var map = new RetailMasterInputMap(Conflicts);
        Assert.True(map.AddMapping(MapC, 300, Key(0x2D, activation: 1)));
        Assert.True(map.AddMapping(MapC, 301, Key(0x2D)));
        Assert.Equal([(Key(0x2D, activation: 1), 300u)], map.BindingsOf(MapC));

        // AddMapping checks the other conflicting maps first: a key A holds is refused in B even when B holds it too.
        map.AddMapping(MapA, 100, Key(0x10));
        map.AddMapping(MapB, 200, Key(0x10), checkAgainst: RetailMasterInputMap.NoCheck);
        Assert.False(map.AddMapping(MapB, 201, Key(0x10)));
        Assert.Equal([(Key(0x10), 200u)], map.BindingsOf(MapB));
    }

    [Fact]
    public void A_conflict_in_another_conflicting_map_is_refused_and_one_in_its_own_map_is_not()
    {
        var map = new RetailMasterInputMap(Conflicts);
        Assert.True(map.AddMapping(MapA, 100, Key(0x10)));
        Assert.False(map.AddMapping(MapB, 200, Key(0x10))); // A conflicts with B
        Assert.False(map.AddMapping(MapB, 200, Key(0x10, activation: 1))); // a Down shares a bit with the Click
        Assert.True(map.AddMapping(MapB, 200, Key(0x10, meta: 0x40000000))); // another meta mode does not conflict
        Assert.True(map.AddMapping(MapA, 101, Key(0x10, activation: 1))); // the check skips the binding's own map
        Assert.True(map.AddMapping(MapC, 300, Key(0x10))); // C conflicts with nothing else
        Assert.True(map.AddMapping(MapB, 200, Key(0x10), checkAgainst: RetailMasterInputMap.NoCheck));
    }

    [Fact]
    public void A_forced_merge_skips_a_refusal_and_an_unforced_one_stops_there()
    {
        var live = new RetailMasterInputMap(Conflicts);
        live.AddMapping(MapA, 100, Key(0x10));
        var source = new RetailMasterInputMap(Conflicts);
        source.AddMapping(MapB, 200, Key(0x10)); // refused in live
        source.AddMapping(MapB, 201, Key(0x11));
        source.AddMapping(MapC, 300, Key(0x12));

        var forced = live.Clone();
        Assert.True(forced.Merge(source, force: true));
        Assert.Equal([(Key(0x11), 201u)], forced.BindingsOf(MapB));
        Assert.Single(forced.BindingsOf(MapC));

        var unforced = live.Clone();
        Assert.False(unforced.Merge(source, force: false));
        Assert.Empty(unforced.BindingsOf(MapB)); // stopped at the first refusal: nothing after it is merged, not even another input map
        Assert.Empty(unforced.BindingsOf(MapC));
    }

    [Fact]
    public void Devices_merge_by_guid_and_a_controls_device_index_follows()
    {
        var keyboard = new RetailDevice(RetailDeviceType.Keyboard, Guid.NewGuid());
        var mouse = new RetailDevice(RetailDeviceType.Mouse, Guid.NewGuid());
        var live = new RetailMasterInputMap(Conflicts);
        live.AddDevice(keyboard);
        live.AddDevice(mouse);
        var source = new RetailMasterInputMap(Conflicts);
        source.AddDevice(mouse); // the mouse is device 0 in the source
        source.AddMapping(MapC, 300, new RetailQualifiedControl(new RetailControl(0x000C0000), 0, 3));

        Assert.True(live.Merge(source, force: false));
        Assert.Equal(2, live.Devices.Count);
        Assert.Equal(1, Assert.Single(live.BindingsOf(MapC)).Control.Control.DeviceIndex);
    }

    [Fact]
    public void Unbind_by_key_finds_by_the_equality_rule_and_unbind_all_by_action_takes_every_key_of_the_action()
    {
        var map = new RetailMasterInputMap(Conflicts);
        map.AddMapping(MapC, 300, Key(0x10));
        map.AddMapping(MapC, 300, Key(0x11));
        map.AddMapping(MapC, 301, Key(0x12));
        Assert.False(map.UnbindByKey(Key(0x10, activation: 4), MapC)); // a Tap shares no bit with the Click
        Assert.False(map.UnbindByKey(Key(0x10, meta: 0x40000000), MapC)); // another meta mode
        Assert.True(map.UnbindByKey(Key(0x10, activation: 1), MapC)); // a Down shares bit 1 with the Click: QualifiedControl::operator== finds it
        Assert.Equal([Key(0x11)], map.FindKeysForAction(300, MapC));
        map.UnbindAllByAction(301, MapC);
        Assert.Empty(map.FindKeysForAction(301, MapC));
    }

    [Fact]
    public void The_placeholder_action_one_keeps_a_removed_default_from_coming_back()
    {
        var defaults = new RetailMasterInputMap(Conflicts);
        defaults.AddMapping(MapA, 100, Key(0x10));

        var live = defaults.Clone();
        live.UnbindByKey(Key(0x10), MapA);
        live.AddMapping(MapA, 1, Key(0x10)); // EraseBinding's placeholder
        live.Merge(defaults, force: true); // the next start's merge of the defaults
        Assert.Equal([(Key(0x10), 1u)], live.BindingsOf(MapA));
    }

    [RequiresLocalDatsFact]
    public void The_dat_defaults_refuse_exactly_the_game_maps_own_conflicts_and_engine_and_game_never_conflict()
    {
        var game = RetailKeyMap.Load(fixture.Dats);
        var engine = RetailKeyMap.Load(fixture.Dats, 1);
        var actions = RetailActionMap.Load(fixture.Dats);
        IReadOnlyList<uint> Conflict(uint m) => actions.ConflictingInputMaps.TryGetValue(m, out var list) ? list : [];

        var live = RetailMasterInputMap.Defaults(game, engine, Conflict);
        var kept = live.ToBindings().ToHashSet();
        var refused = game.Bindings.Concat(engine.Bindings).Where(b => !kept.Contains(b)).ToList();

        // Derive the expected refusals: a game binding that conflicts with an earlier game binding of another conflicting map.
        var expected = new List<RetailBinding>();
        for (var i = 0; i < game.Bindings.Count; i++)
        {
            var b = game.Bindings[i];
            var qc = new RetailQualifiedControl(b.Control, b.MetaMode, b.Activation);
            for (var j = 0; j < i; j++)
            {
                var e = game.Bindings[j];
                if (e.InputMapId != b.InputMapId && Conflict(b.InputMapId).Contains(e.InputMapId) && !expected.Contains(e)
                    && new RetailQualifiedControl(e.Control, e.MetaMode, e.Activation).IsConflicting(qc))
                {
                    expected.Add(b);
                    break;
                }
            }
        }

        Assert.Equal(expected, refused);
        Assert.Equal(game.Bindings.Count + engine.Bindings.Count - expected.Count, live.Count);
        Assert.NotEmpty(expected);
    }

    [RequiresLocalDatsFact]
    public void Alt_with_one_to_four_stays_on_the_floating_chat_windows()
    {
        var game = RetailKeyMap.Load(fixture.Dats);
        var engine = RetailKeyMap.Load(fixture.Dats, 1);
        var actions = RetailActionMap.Load(fixture.Dats);
        var live = RetailMasterInputMap.Defaults(game, engine, m => actions.ConflictingInputMaps.TryGetValue(m, out var list) ? list : []);
        var altOne = game.Bindings.Where(b => b.Control.Semantic == 0x02 && b.MetaMode == 0x20000000).ToList();
        Assert.True(altOne.Count >= 1);

        var first = altOne[0];
        var qc = new RetailQualifiedControl(first.Control, first.MetaMode, first.Activation);
        Assert.Equal(first.ActionId, live.ActionOf(qc, first.InputMapId));
        foreach (var later in altOne.Skip(1).Where(b => actions.ConflictingInputMaps.TryGetValue(first.InputMapId, out var list) && list.Contains(b.InputMapId)))
        {
            Assert.Null(live.ActionOf(new RetailQualifiedControl(later.Control, later.MetaMode, later.Activation), later.InputMapId));
        }
    }

    [RequiresLocalDatsFact]
    public void A_clone_equals_its_source_and_an_edit_tells_them_apart()
    {
        var live = RetailMasterInputMap.Defaults(RetailKeyMap.Load(fixture.Dats), RetailKeyMap.Load(fixture.Dats, 1), null);
        var copy = live.Clone();
        Assert.True(copy.ContentEquals(live));
        var (control, action) = live.BindingsOf(4)[0];
        copy.UnbindByKey(control, 4);
        Assert.False(copy.ContentEquals(live));
        copy.AddMapping(4, action, control);
        Assert.False(copy.ContentEquals(live)); // order matters: the binding is now last
    }
}
