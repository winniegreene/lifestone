using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Core;

/// <summary>The UI's target mode (M5 7 S6, D136): <c>ClientUISystem::ExamineObject</c>, <c>SetTargetMode</c>, <c>ExecuteTargetModeForItem</c>, <c>OnAction</c>'s press and escape, <c>UseTime</c>.</summary>
public sealed class UiTargetModeTests
{
    private static readonly UiCursor Pointer = new(1, "Default", 0x06001001, 0, 0);
    private static readonly UiCursor ExaminePointer = new(10, "Examine", 0x0600100A, 0, 0);

    private static (UiElementManager Manager, UiTargetMode Mode, List<uint> Examined) Rig()
    {
        var manager = new UiElementManager(new UiServices { Descs = new FakeDescSource([]) });
        manager.Cursor.SetCursor(Pointer.ImageId, 0, 0, isDefault: true);
        var examined = new List<uint>();
        var mode = manager.TargetMode;
        mode.Examiner = examined.Add;
        mode.Cursors = e => e switch { 1 => Pointer, 10 => ExaminePointer, _ => null };
        return (manager, mode, examined);
    }

    [Fact]
    public void Examining_an_object_opens_it_and_examining_nothing_enters_the_examine_mode_with_its_pointer()
    {
        var (manager, mode, examined) = Rig();
        Assert.True(mode.ExamineObject(0x80000A02));
        Assert.Equal([0x80000A02u], examined);
        Assert.False(mode.Active);

        Assert.True(mode.ExamineObject(0));
        Assert.Equal(UiTargetModeKind.Examine, mode.Mode);
        Assert.Equal(ExaminePointer.ImageId, manager.Cursor.DefaultCursorDid); // UpdateCursorState: UICURSOR 10 at (0, 0), set as the default pointer
        Assert.Equal(ExaminePointer.ImageId, manager.Cursor.CursorDid);
        Assert.Single(examined);
    }

    // ClientUISystem::ExamineSpell (0x00565810) and ExecuteTargetModeForSpell (0x00565910): a spell opens its window; spell 0 enters the examine mode; a mode click on a spell examines it only in the examine mode.
    [Fact]
    public void Examining_a_spell_opens_it_spell_0_enters_the_mode_and_only_the_examine_mode_runs_on_a_spell()
    {
        var (_, mode, examined) = Rig();
        var spells = new List<uint>();
        Assert.False(mode.ExamineSpell(27)); // no window attached: logged, nothing opens
        mode.SpellExaminer = spells.Add;
        Assert.True(mode.ExamineSpell(27));
        Assert.Equal([27u], spells);
        Assert.False(mode.Active);

        Assert.False(mode.ExecuteForSpell(27)); // no mode
        mode.Set(UiTargetModeKind.Use);
        Assert.True(mode.ExecuteForSpell(27)); // the click is taken, but the use mode does nothing with a spell
        Assert.Single(spells);
        mode.Set(UiTargetModeKind.Examine);
        Assert.True(mode.ExecuteForSpell(81));
        Assert.Equal([27u, 81u], spells);
        Assert.Empty(examined);

        mode.Set(UiTargetModeKind.None);
        Assert.True(mode.ExamineSpell(0));
        Assert.Equal(UiTargetModeKind.Examine, mode.Mode);
    }

    [Fact]
    public void A_mode_runs_on_the_object_clicked_and_ends_on_the_frame_after_the_press_with_the_pointer_back()
    {
        var (manager, mode, examined) = Rig();
        mode.Set(UiTargetModeKind.Examine);
        mode.MousePressed(); // OnAction: the press marks the mode to end; it is still on while the press is handled
        Assert.True(mode.Execute(0x80000A01));
        Assert.Equal([0x80000A01u], examined);
        Assert.Equal(UiTargetModeKind.Examine, mode.Mode);

        manager.Update(1.0); // UseTime
        Assert.False(mode.Active);
        Assert.Equal(Pointer.ImageId, manager.Cursor.DefaultCursorDid);
        Assert.Equal(1, mode.Executions);
        Assert.Equal(0x80000A01u, mode.LastTarget);
    }

    [Fact]
    public void With_no_mode_a_click_runs_nothing_and_a_press_marks_nothing()
    {
        var (manager, mode, examined) = Rig();
        Assert.False(mode.Execute(0x80000A01));
        mode.MousePressed();
        mode.Set(UiTargetModeKind.Examine);
        manager.Update(1.0); // the press came before the mode: it does not end it
        Assert.True(mode.Active);
        Assert.False(mode.Execute(0)); // a press over nothing runs nothing
        Assert.Empty(examined);
    }

    [Fact]
    public void Escape_ends_a_mode_and_is_taken_only_while_one_is_on()
    {
        var (manager, mode, _) = Rig();
        Assert.False(manager.Input.KeyDown(DikScanCodes.Escape) && mode.Active);
        manager.Input.KeyUp(DikScanCodes.Escape);
        mode.Set(UiTargetModeKind.Examine);
        Assert.True(manager.Input.KeyDown(DikScanCodes.Escape));
        manager.Input.KeyUp(DikScanCodes.Escape);
        Assert.False(mode.Active);
        Assert.Equal(Pointer.ImageId, manager.Cursor.DefaultCursorDid);
    }

    [Fact]
    public void A_registrant_of_the_gameplay_map_decides_Escape_and_the_router_s_own_end_of_the_mode_is_only_a_fallback()
    {
        var (manager, mode, _) = Rig();
        manager.Input.Bindings = new RetailKeyBindings([new RetailBinding(0x10000009, 0x27, RetailKeyBindings.Keyboard(DikScanCodes.Escape), 0, 3)], []);
        var gameplay = new RecordingActionSink();
        manager.Input.RegisterInputMap(0x10000009, gameplay, 1000);
        mode.Set(UiTargetModeKind.Examine);

        Assert.True(manager.Input.KeyDown(DikScanCodes.Escape));
        manager.Input.KeyUp(DikScanCodes.Escape);

        Assert.Equal(["10000009:27:start"], gameplay.Lines);
        Assert.True(mode.Active); // ClientUISystem::OnAction's chain (GameWorldKeys) ends it, not the router
    }

    [Fact]
    public void A_left_or_right_press_through_the_router_ends_the_mode_on_the_next_frame()
    {
        var (manager, mode, _) = Rig();
        mode.Set(UiTargetModeKind.Examine);
        manager.Input.MouseMove(10, 10);
        manager.Input.MouseButton(UiMouseButton.Right, down: true);
        manager.Input.MouseButton(UiMouseButton.Right, down: false);
        Assert.True(mode.Active);
        manager.Update(1.0);
        Assert.False(mode.Active);
    }

    [Fact]
    public void The_use_and_use_target_modes_run_through_the_attached_item_use_and_none_attached_logs_once()
    {
        var log = new RecordingLogSink();
        var manager = new UiElementManager(new UiServices { Descs = new FakeDescSource([]), Log = log });
        var mode = manager.TargetMode;
        mode.Set(UiTargetModeKind.UseTarget);
        Assert.True(mode.Execute(0x80000A01));
        Assert.Contains(log.Lines, static l => l.Contains("no item use is attached", StringComparison.Ordinal));
        Assert.Contains(log.Lines, static l => l.Contains("UICURSOR 39 has no image", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, static l => l.Contains("TODO(m5-target-mode-use-target)", StringComparison.Ordinal));

        var use = new RecordingItemUse();
        manager.ItemUse = use;
        Assert.True(mode.Execute(0x80000A02));
        mode.Set(UiTargetModeKind.Use);
        Assert.True(mode.Execute(0x80000A03));
        Assert.Equal(["target 0x80000A02", "use 0x80000A03"], use.Calls);
    }

    [Fact]
    public void Select_self_runs_the_tool_on_the_player_or_examines_or_selects()
    {
        var (manager, mode, examined) = Rig();
        var use = new RecordingItemUse();
        manager.ItemUse = use;
        var selected = new List<uint>();
        mode.Set(UiTargetModeKind.UseTarget);
        Assert.True(mode.SelectSelf(0x50000001, selected.Add));
        Assert.False(mode.Active);
        Assert.Equal(["target 0x50000001"], use.Calls);
        Assert.Empty(selected);

        mode.Set(UiTargetModeKind.Examine);
        mode.SelectSelf(0x50000001, selected.Add);
        Assert.Equal([0x50000001u], selected);
        Assert.Equal([0x50000001u], examined);
        Assert.False(mode.Active);

        mode.SelectSelf(0x50000001, selected.Add);
        Assert.Equal(2, selected.Count);
    }

    [Fact]
    public void A_shortcut_with_a_mode_on_runs_it_and_ends_the_mode()
    {
        var (manager, mode, _) = Rig();
        var use = new RecordingItemUse();
        manager.ItemUse = use;
        Assert.False(mode.RunOnShortcut(0x80000A05));
        mode.Set(UiTargetModeKind.UseTarget);
        Assert.True(mode.RunOnShortcut(0x80000A05));
        Assert.False(mode.Active);
        Assert.Equal(["target 0x80000A05"], use.Calls);

        // An occupied slot with no object (a spell): the mode ends and nothing runs (gmToolbarUI::UseShortcut 0x004BDFE0 ends the mode whatever the slot's item id).
        mode.Set(UiTargetModeKind.UseTarget);
        Assert.True(mode.RunOnShortcut(0));
        Assert.False(mode.Active);
        Assert.Single(use.Calls);
    }

    private sealed class RecordingItemUse : IUiItemUse
    {
        public List<string> Calls { get; } = [];

        public uint TargetingObject => 0;

        public ItemUseResult UseObject(uint item, bool targetIsSelected = false, uint selected = 0, Func<int, Lifestone.Client.Session.Contracts.ActionHandle?>? usingItem = null, bool forceUse = false)
        {
            Calls.Add($"use 0x{item:X8}");
            return new ItemUseResult(ItemUseVerdict.Sent);
        }

        public ItemUseResult TargetAcquired(uint target)
        {
            Calls.Add($"target 0x{target:X8}");
            return new ItemUseResult(ItemUseVerdict.Sent);
        }

        public bool IsTargetCompatible(uint target) => true;

        public bool TakeShortcut(uint item, bool use, out Lifestone.Client.Session.Contracts.ActionHandle? handle)
        {
            handle = null;
            return false;
        }

        public bool IsWieldedByPlayer(uint item) => false;
    }
}
