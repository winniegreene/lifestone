using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Core;

/// <summary><c>ClientUISystem::UpdateCursorState</c> (11.6096 0x005653D0) as <see cref="UiCursorState"/> runs it: the busy count first, the target modes, the combat modes, the object under the pointer.</summary>
public sealed class UiCursorStateTests
{
    private const uint Drudge = 0x80000B01, Hidden = 0x80000B02;

    private static (UiElementManager Manager, UiCursorState State) Rig(int combat = 1)
    {
        var manager = new UiElementManager(new UiServices { Descs = new FakeDescSource([]) });
        var state = manager.CursorState;
        state.Cursors = static e => new UiCursor(e, null, 0x06001000 + e, 0, 0); // a synthetic table: image = 0x06001000 + enum
        state.CombatMode = () => combat;
        state.Findable = static g => g != Hidden;
        state.WorldHover = static (x, _) => x < 100 ? Drudge : x < 200 ? Hidden : 0u;
        state.TargetCompatible = static g => g == Drudge;
        state.Enabled = true;
        return (manager, state);
    }

    [Fact]
    public void The_busy_count_wins_and_the_pointer_follows_its_crossings()
    {
        var (manager, state) = Rig();
        state.Update();
        Assert.Equal(ItemUseRules.CursorDefault, state.CursorEnum);
        Assert.Equal(0x06001001u, manager.Cursor.DefaultCursorDid);

        manager.TargetMode.Set(UiTargetModeKind.UseTarget);
        Assert.Equal(39u, state.CursorEnum);
        Assert.Equal((14, 14), manager.Cursor.DefaultHotspot);

        manager.Busy.Increment(); // 0 -> 1: UpdateCursorState
        Assert.Equal(ItemUseRules.CursorBusy, state.CursorEnum);
        Assert.Equal(0x0600100Eu, manager.Cursor.CursorDid);
        Assert.Equal((0, 0), manager.Cursor.DefaultHotspot);
        manager.Busy.Decrement();
        Assert.Equal(39u, state.CursorEnum);
    }

    [Fact]
    public void Over_the_world_the_hover_search_names_the_object_and_the_variant_follows()
    {
        var (manager, state) = Rig();
        manager.TargetMode.Set(UiTargetModeKind.UseTarget);
        manager.Input.MouseMove(50, 50);
        Assert.True(manager.Input.IsMouseOverWorld);
        manager.Update(1);
        Assert.Equal(Drudge, state.FoundObject);
        Assert.Equal(40u, state.CursorEnum); // compatible
        Assert.True(manager.Busy.OverObject);

        manager.Input.MouseMove(150, 50); // a UiHidden object: no object
        manager.Update(2);
        Assert.Equal(0u, state.FoundObject);
        Assert.Equal(39u, state.CursorEnum);

        manager.Input.MouseMove(50, 50);
        manager.Update(3);
        state.TargetCompatible = static _ => false;
        state.Update();
        Assert.Equal(41u, state.CursorEnum);

        manager.Input.MouseLeave();
        manager.Update(4);
        Assert.Equal(0u, state.FoundObject);
    }

    [Fact]
    public void Combat_modes_choose_their_pointers_and_a_change_is_seen_on_the_next_frame()
    {
        var combat = 1;
        var (manager, state) = Rig();
        state.CombatMode = () => combat;
        manager.Input.MouseMove(300, 50);
        manager.Update(1);
        Assert.Equal(1u, state.CursorEnum);
        combat = 8;
        manager.Update(2);
        Assert.Equal(5u, state.CursorEnum);
        manager.Input.MouseMove(50, 50);
        manager.Update(3);
        Assert.Equal(6u, state.CursorEnum);
        combat = 2;
        manager.Update(4);
        Assert.Equal(4u, state.CursorEnum);
    }

    [Fact]
    public void Disabled_it_searches_nothing_and_reset_clears_the_object()
    {
        var (manager, state) = Rig();
        manager.Input.MouseMove(50, 50);
        manager.Update(1);
        Assert.Equal(Drudge, state.FoundObject);
        state.Enabled = false;
        manager.Update(2);
        Assert.Equal(0u, state.FoundObject);
        state.Enabled = true;
        manager.Update(3);
        state.Reset();
        Assert.Equal(0u, state.FoundObject);
        Assert.Equal(1u, state.CursorEnum);
    }

    [Fact]
    public void A_missing_pointer_is_logged_once_per_enum()
    {
        var log = new RecordingLogSink();
        var manager = new UiElementManager(new UiServices { Descs = new FakeDescSource([]), Log = log });
        manager.Busy.Increment();
        manager.Busy.Decrement();
        manager.Busy.Increment();
        Assert.Single(log.Lines, static l => l.Contains("UICURSOR 14 has no image", StringComparison.Ordinal));
    }
}
