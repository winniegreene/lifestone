using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Core;

/// <summary>
/// The pointer's one owner, retail's <c>ClientUISystem::UpdateCursorState</c> (11.6096 0x005653D0; docs/retail-ui.md, "Using one item on another"): the busy count first, then the target mode, then the
/// combat mode, each with its variant over an object (<see cref="ItemUseRules.ChooseCursor"/>), looked up in the UICURSOR table (enum group 6) and shown with <c>UIElementManager::SetCursor</c> as the default
/// pointer only when it changed. Called when the busy count crosses 0/1, the target mode changes, the combat mode changes, and the object under the pointer changes.
/// </summary>
/// <remarks>
/// <para><b>The object under the pointer</b> (<c>SmartBox::get_found_object_id</c>): retail's <c>UIElement_SmartBoxWrapper::FindObject</c> (0x004E60C0), run every frame by <c>Global_Loop</c> (0x004E62B0):
/// when the element under the mouse is an item cell (<c>UIElement_UIItem</c>, class 0x10000032), its item (0 for an empty cell, no world search); otherwise the world's hover search at the mouse
/// (<c>SmartBox::find_object</c> 0x00451CA0, the same polygon pick as a click: it always passes the polygon flag to <c>Render::set_selection_cursor</c> 0x0054C360; <see cref="WorldHover"/>). An unknown or UiHidden object is no object (<c>RecvNotice_SmartBoxObjectFound</c> 0x004E6760). Our cells
/// draw children the hit test may return, so the element is walked up to its cell (an adaptation: retail's cell is one element).</para>
/// <para><b>Glitch fixed</b> (<c>--retail-target-use</c> restores it, <see cref="RetailThroughWindows"/>): retail searches the world at the mouse whatever window covers it, so over a window the pointer can say
/// "over an object" (and claim a target a click there cannot reach). By default, over a UI element that is not an item cell no object is found.</para>
/// <para>Allocation-free per frame. Game thread only.</para>
/// </remarks>
public sealed class UiCursorState
{
    private readonly UiElementManager _manager;
    private uint _lastDid;
    private (int X, int Y) _lastHot;
    private int _lastCombatMode = -1;
    private readonly HashSet<uint> _missingLogged = [];

    internal UiCursorState(UiElementManager manager) => _manager = manager;

    /// <summary>The UICURSOR table (the host sets it from the dats); null: the pointer does not change (logged once for a pointer other than the default).</summary>
    public Func<uint, UiCursor?>? Cursors { get; set; }

    /// <summary><c>ClientCombatSystem::combatMode</c> (the game shell sets it from the session); null reads non-combat.</summary>
    public Func<int>? CombatMode { get; set; }

    /// <summary><c>IsTargetCompatibleWithTargetingObject</c> on an object (the game shell's item use sets it); null reads incompatible.</summary>
    public Func<uint, bool>? TargetCompatible { get; set; }

    /// <summary>Whether an object may be the found object: known and not UiHidden (<c>RecvNotice_SmartBoxObjectFound</c>; the game shell sets it); null takes any non-zero id.</summary>
    public Func<uint, bool>? Findable { get; set; }

    /// <summary><c>SmartBox::find_object</c> at a UI point, the hover search (the host sets it from the world's picking); 0 for nothing. Null: the world finds nothing.</summary>
    public Func<int, int, uint>? WorldHover { get; set; }

    /// <summary>True while the game runs (between <c>OnBeginCharacterSession</c> and <c>OnEndCharacterSession</c>): only then is the object under the pointer searched for each frame.</summary>
    public bool Enabled { get; set; }

    /// <summary><c>--retail-target-use</c>: the world is searched behind every window too (retail's glitch).</summary>
    public bool RetailThroughWindows { get; set; }

    /// <summary>The object under the pointer (<c>SmartBox::get_found_object_id</c>), or 0.</summary>
    public uint FoundObject { get; private set; }

    /// <summary>The UICURSOR enum chosen last.</summary>
    public uint CursorEnum { get; private set; } = ItemUseRules.CursorDefault;

    /// <summary>How many times the pointer was chosen (<see cref="Update"/>).</summary>
    public int Updates { get; private set; }

    /// <summary>How many times the chosen pointer's image changed (a <c>SetCursor</c>).</summary>
    public int CursorChanges { get; private set; }

    /// <summary><c>UpdateCursorState</c>: chooses the pointer and shows it as the default pointer when its image or hot spot changed.</summary>
    public void Update()
    {
        Updates++;
        var mode = _manager.TargetMode.Mode;
        var over = FoundObject != 0;
        var compatible = over && mode == UiTargetModeKind.UseTarget && TargetCompatible is { } test && test(FoundObject);
        var combat = CombatMode?.Invoke() ?? ItemUseRules.CombatNonCombat;
        _lastCombatMode = combat;
        var (cursorEnum, hotX, hotY) = ItemUseRules.ChooseCursor(_manager.Busy.IsBusy, mode, combat, over, compatible);
        CursorEnum = cursorEnum;
        _manager.Busy.OverObject = over;
        if (Cursors?.Invoke(cursorEnum) is not { } cursor)
        {
            if (cursorEnum != ItemUseRules.CursorDefault && _missingLogged.Add(cursorEnum))
            {
                _manager.Services.Log.Warn(UiElementManager.Category, $"ClientUISystem::UpdateCursorState: UICURSOR {cursorEnum} has no image here (no cursor table attached, or the map lacks it); the pointer does not change");
            }

            return;
        }

        if (cursor.ImageId == _lastDid && _lastHot == (hotX, hotY))
        {
            return;
        }

        _lastDid = cursor.ImageId;
        _lastHot = (hotX, hotY);
        CursorChanges++;
        _manager.Cursor.SetDefaultCursor(cursor.ImageId, hotX, hotY); // UIElementManager::SetCursor with the default flag, as UpdateCursorState passes it
    }

    /// <summary>Once per frame (<c>Global_Loop</c>'s <c>FindObject</c>): the object under the pointer; the pointer is chosen again when it or the combat mode changed.</summary>
    internal void UseTime()
    {
        var found = Enabled ? Find() : 0;
        var combat = Enabled && CombatMode is { } mode ? mode() : _lastCombatMode;
        if (found != FoundObject || combat != _lastCombatMode)
        {
            FoundObject = found;
            Update();
        }
    }

    /// <summary><c>OnEndCharacterSession</c> (0x00565870): no object under the pointer, the last pointer forgotten, and the pointer chosen again.</summary>
    internal void Reset()
    {
        FoundObject = 0;
        _lastDid = 0;
        _lastHot = (0, 0);
        _lastCombatMode = -1;
        Update();
    }

    private uint Find()
    {
        var input = _manager.Input;
        for (var element = input.ElementLastOver; element is not null; element = element.Parent)
        {
            if (element is UiItem cell)
            {
                return Filter(cell.ItemId); // an item cell names its item (0 when empty), and the world is not searched
            }
        }

        if (WorldHover is not { } hover || !(RetailThroughWindows ? input.IsMouseInWindow : input.IsMouseOverWorld))
        {
            return 0;
        }

        var (x, y) = input.MousePosition;
        return Filter(hover(x, y));
    }

    /// <summary><c>RecvNotice_SmartBoxObjectFound</c>'s filter for a click: a non-zero id that is known and not UiHidden (no <see cref="Findable"/> set: any non-zero id).</summary>
    public bool IsFindable(uint guid) => Filter(guid) != 0;

    private uint Filter(uint guid) => guid != 0 && (Findable is null || Findable(guid)) ? guid : 0;
}
