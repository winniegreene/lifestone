using Lifestone.Client.Diagnostics;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Core;

/// <summary>Retail's <c>Target_Mode</c>: what the next click on an object does while the pointer asks for a target.</summary>
public enum UiTargetModeKind
{
    /// <summary>No target mode: a click selects.</summary>
    None = 0,

    /// <summary><c>TARGET_MODE_USE</c>: the next object clicked is used (the toolbar's Use with nothing selected).</summary>
    Use = 1,

    /// <summary><c>TARGET_MODE_EXAMINE</c>: the next object clicked is examined (the toolbar's Examine with nothing selected).</summary>
    Examine = 2,

    /// <summary><c>TARGET_MODE_USE_TARGET</c>: the next object clicked is the target of a tool being used (<c>ItemHolder::TargetAcquired</c>).</summary>
    UseTarget = 3,
}

/// <summary>
/// The UI's target mode (M5 item 7 S6, D136), as <c>ClientUISystem</c> keeps it in <c>targetMode</c>: <c>ClientUISystem::ExamineObject</c> (11.6096 0x005657B0) examines the object it is given, or with none (nothing selected)
/// enters the examine mode; <c>SetTargetMode</c> (0x005656E0) changes the mode and the pointer (<c>UpdateCursorState</c> 0x005653D0: the examine pointer is UICURSOR 10, retail's 11 over an object, at hot spot (0, 0); the use
/// pointer 12 or 13 at (14, 14)). While a mode is on, a left click on an item in a list (<c>UIElement_ItemList::HandleTargetedUseLeftClick</c> 0x004E3160) or on an object in the world
/// (<c>UIElement_SmartBoxWrapper::HandleTargetedUseLeftClick</c> 0x004E6010, from <c>MouseDown</c> 0x004E6390) runs it on that object instead of selecting it (<c>ExecuteTargetModeForItem</c> 0x005658D0). Any mouse press while a
/// mode is on marks it to end (<c>ClientUISystem::OnAction</c> 0x00565930, the left and right buttons of the target input map), after the press has been handled; the next frame ends it (<c>ClientUISystem::UseTime</c> 0x00565F90).
/// Escape ends it at once (<c>OnAction</c>'s escape action, after a focused element's own escape).
/// </summary>
/// <remarks>
/// <para>The use mode (1) runs <c>ItemHolder::UseObject</c> and the use-target mode (3) <c>ItemHolder::TargetAcquired</c> through the item use the game shell attaches (<see cref="ItemUse"/>,
/// <see cref="UiElementManager.ItemUse"/>; docs/retail-ui.md, "Using one item on another"). The pointer is <see cref="UiCursorState"/>'s (<c>UpdateCursorState</c>: the busy count first, the over-object variants
/// from the hover search). Game thread only.</para>
/// </remarks>
public sealed class UiTargetMode
{
    /// <summary>The examine pointer, over no object (UICURSOR enum 10).</summary>
    public const uint ExamineCursor = 10;

    /// <summary>The use pointer, over no object (UICURSOR enum 12).</summary>
    public const uint UseCursor = 12;

    private readonly UiElementManager _manager;
    private bool _leave;

    internal UiTargetMode(UiElementManager manager) => _manager = manager;

    /// <summary>The mode now (<c>targetMode</c>).</summary>
    public UiTargetModeKind Mode { get; private set; }

    /// <summary>True while a mode is on.</summary>
    public bool Active => Mode != UiTargetModeKind.None;

    /// <summary>Opens the examination of an object (the shell sets it to the examine panel's <c>Open</c>; <c>CM_Examine::SendNotice_ExamineObject</c>). Null: an examine is logged and nothing opens.</summary>
    public Action<uint>? Examiner { get; set; }

    /// <summary>The pointer's owner (the world click asks it whether a picked object may be clicked: <see cref="UiCursorState.IsFindable"/>).</summary>
    public UiCursorState CursorState => _manager.CursorState;

    /// <summary>The item use the game shell attached (<c>ItemHolder</c>), or null outside the game.</summary>
    public IUiItemUse? ItemUse => _manager.ItemUse;

    /// <summary>The UICURSOR table the pointer comes from (the host sets it; it is <see cref="UiCursorState.Cursors"/>); null: the pointer does not change (logged once).</summary>
    public Func<uint, UiCursor?>? Cursors
    {
        get => _manager.CursorState.Cursors;
        set => _manager.CursorState.Cursors = value;
    }

    /// <summary>How many times a mode ran on an object (<see cref="Execute"/>).</summary>
    public int Executions { get; private set; }

    /// <summary>The object the last <see cref="Execute"/> ran on, or 0.</summary>
    public uint LastTarget { get; private set; }

    /// <summary>
    /// <c>ClientUISystem::ExamineObject</c>: examines <paramref name="guid"/> through <see cref="Examiner"/>; with 0 (nothing selected) it enters the examine mode instead. True when something happened (an examine or the mode).
    /// </summary>
    public bool ExamineObject(uint guid)
    {
        if (guid == 0)
        {
            Set(UiTargetModeKind.Examine);
            return true;
        }

        if (Examiner is not { } examine)
        {
            _manager.LogOnce("target:examiner", LogSeverity.Warning, "ClientUISystem::ExamineObject: no examine panel is attached to the UI (the shell sets it); the object is not examined");
            return false;
        }

        examine(guid);
        return true;
    }

    /// <summary>Opens the examination of a spell (the shell sets it to the examine panel's <c>OpenSpell</c>; <c>CM_Examine::SendNotice_ExamineSpell</c> 11.6096 0x006B0560). Null: an examine is logged and nothing opens.</summary>
    public Action<uint>? SpellExaminer { get; set; }

    /// <summary>
    /// <c>ClientUISystem::ExamineSpell</c> (11.6096 0x00565810): examines spell <paramref name="spellId"/> through <see cref="SpellExaminer"/>; with 0 it enters the examine mode instead, as <see cref="ExamineObject"/> does. True when
    /// something happened.
    /// </summary>
    public bool ExamineSpell(uint spellId)
    {
        if (spellId == 0)
        {
            Set(UiTargetModeKind.Examine);
            return true;
        }

        if (SpellExaminer is not { } examine)
        {
            _manager.LogOnce("target:spell-examiner", LogSeverity.Warning, "ClientUISystem::ExamineSpell: no examine panel is attached to the UI (the shell sets it); the spell is not examined");
            return false;
        }

        examine(spellId);
        return true;
    }

    /// <summary>
    /// <c>ClientUISystem::ExecuteTargetModeForSpell</c> (11.6096 0x00565910): a target-mode click on a spell (a list cell that holds a spell, <c>UIElement_ItemList::HandleTargetedUseLeftClick</c> 0x004E3160) examines it in the
    /// examine mode and does nothing in another. False with no mode or no spell. A spell is no object: <see cref="Executions"/> and <see cref="LastTarget"/> count object clicks only.
    /// </summary>
    public bool ExecuteForSpell(uint spellId)
    {
        if (Mode == UiTargetModeKind.None || spellId == 0)
        {
            return false;
        }

        _manager.Services.Log.Info("retailui", $"target mode click mode={Mode} spell={spellId}");
        if (Mode == UiTargetModeKind.Examine)
        {
            ExamineSpell(spellId);
        }

        return true;
    }

    /// <summary><c>ClientUISystem::SetTargetMode</c>: the mode changes and the pointer follows; leaving a mode clears a pending end.</summary>
    public void Set(UiTargetModeKind mode)
    {
        if (mode == Mode)
        {
            return;
        }

        Mode = mode;
        _leave = false;
        _manager.Services.Log.Info("retailui", $"target mode mode={mode}");
        UpdateCursor();
    }

    /// <summary>
    /// <c>ClientUISystem::ExecuteTargetModeForItem</c>: runs the mode on <paramref name="guid"/> (examine or use). False with no mode or no object, so the click does what it does without one. The mode stays on until the press
    /// that made the click ends it (<see cref="MousePressed"/>).
    /// </summary>
    public bool Execute(uint guid)
    {
        if (Mode == UiTargetModeKind.None || guid == 0)
        {
            return false;
        }

        Executions++;
        LastTarget = guid;
        _manager.Services.Log.Info("retailui", $"target mode click mode={Mode} guid=0x{guid:X8}");
        switch (Mode)
        {
            case UiTargetModeKind.Examine:
                ExamineObject(guid);
                break;
            case UiTargetModeKind.Use when ItemUse is { } use:
                use.UseObject(guid);
                break;
            case UiTargetModeKind.UseTarget when ItemUse is { } use:
                use.TargetAcquired(guid);
                break;
            default:
                _manager.LogOnce("target:item-use", LogSeverity.Warning, "ClientUISystem::ExecuteTargetModeForItem: no item use is attached (the game shell attaches it); the object is not used");
                break;
        }

        return true;
    }

    /// <summary>
    /// <c>CPlayerSystem::OnAction</c>'s select-self action 0x1000002A (11.6096 0x00562600; S04 binds the key): in the use-target mode the mode ends and the tool is used on the player; in the examine mode
    /// the player is selected, the mode ends and the player is examined; otherwise the player is selected. True (the action is taken).
    /// </summary>
    public bool SelectSelf(uint player, Action<uint> select)
    {
        ArgumentNullException.ThrowIfNull(select);
        switch (Mode)
        {
            case UiTargetModeKind.UseTarget:
                Set(UiTargetModeKind.None);
                if (ItemUse is { } use)
                {
                    use.TargetAcquired(player);
                }
                else
                {
                    _manager.LogOnce("target:item-use", LogSeverity.Warning, "ClientUISystem::ExecuteTargetModeForItem: no item use is attached (the game shell attaches it); the object is not used");
                }

                break;
            case UiTargetModeKind.Examine:
                select(player);
                Set(UiTargetModeKind.None);
                ExamineObject(player);
                break;
            default:
                select(player);
                break;
        }

        return true;
    }

    /// <summary>
    /// <c>gmToolbarUI::UseShortcut</c>'s first branch (0x004BDFE0), for an occupied slot: with a mode on, it runs on the slot's <paramref name="item"/> (nothing for 0, a slot with no object) and the mode
    /// ends. True when a mode was on.
    /// </summary>
    public bool RunOnShortcut(uint item)
    {
        if (!Active)
        {
            return false;
        }

        if (item != 0)
        {
            Execute(item);
        }

        Set(UiTargetModeKind.None);
        return true;
    }

    /// <summary>A mouse button went down (<c>ClientUISystem::OnAction</c>'s left and right buttons while a mode is on): the mode ends on the next frame, after the press was handled.</summary>
    public void MousePressed()
    {
        if (Active)
        {
            _leave = true;
        }
    }

    /// <summary>Escape (<c>OnAction</c>'s escape action): ends the mode at once. True when a mode was on (the key is taken).</summary>
    public bool Escape()
    {
        if (!Active)
        {
            return false;
        }

        Set(UiTargetModeKind.None);
        return true;
    }

    /// <summary><c>ClientUISystem::UseTime</c>: a mode marked to end by a press ends now.</summary>
    public void UseTime()
    {
        if (_leave)
        {
            _leave = false;
            Set(UiTargetModeKind.None);
        }
    }

    private void UpdateCursor() => _manager.CursorState.Update(); // ClientUISystem::UpdateCursorState
}
