using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Core;

/// <summary>What one call of <see cref="IUiItemUse"/> did.</summary>
public enum ItemUseVerdict
{
    /// <summary>Nothing happened (no object, an object in the open vendor, a combat-mode click on an attackable object).</summary>
    Ignored,

    /// <summary>Within 0.2 s of the last use (<c>ItemHolder::m_timeLastUsed</c>): dropped.</summary>
    TooSoon,

    /// <summary>The client refused it with a line (a tool on the wrong target, an object that cannot be used).</summary>
    Refused,

    /// <summary>A tool was used with no target yet: the use-target mode is on.</summary>
    TargetModeEntered,

    /// <summary>A confirmation dialog is open; its Yes sends.</summary>
    Confirming,

    /// <summary>A use or a use-with-target went to the server.</summary>
    Sent,

    /// <summary><c>CPlayerSystem::UsingItem</c> took it without a use (pick up, wield, wear, trade, salvage panel, game).</summary>
    UsingItem,
}

/// <summary>The result of an <see cref="IUiItemUse"/> call: the verdict, the Action API handle of what was sent, <c>DetermineUseResult</c>'s answer and the line shown.</summary>
public readonly record struct ItemUseResult(ItemUseVerdict Verdict, ActionHandle? Handle = null, int UseResult = -1, string? Message = null);

/// <summary>
/// Retail's <c>ItemHolder</c> as the UI calls it (docs/retail-ui.md, "Using one item on another"): <c>UseObject</c> (11.6096 0x005898B0), <c>TargetAcquired</c> (0x00589D20),
/// <c>IsTargetCompatibleWithTargetingObject</c> (0x00588EA0) and <c>gmToolbarUI::UseShortcut</c>'s first branch (0x004BDFE0). The game shell attaches its one implementation to
/// <see cref="UiElementManager.ItemUse"/> (<c>GameItemUse</c>); the target mode, the item lists, the toolbar, the hotbar, the paperdoll and the world click reach it there.
/// </summary>
public interface IUiItemUse
{
    /// <summary><c>ItemHolder::targetingObject</c>: the tool waiting for a target, or 0.</summary>
    uint TargetingObject { get; }

    /// <summary>
    /// <c>ItemHolder::UseObject(item, targetIsSelected, forceUse)</c>: with <paramref name="targetIsSelected"/> a targeted tool is used on <paramref name="selected"/> at once; <paramref name="forceUse"/>
    /// skips <c>DetermineUseResult</c> (<c>gmSpellcastingUI::Cast</c> passes it for an item on the spell bar). <paramref name="usingItem"/> is the call site's own <c>UsingItem</c> for results 2, 3, 4 and 8
    /// (wield from the pack, say); null keeps the default (a pick up for 2, a plain use otherwise).
    /// </summary>
    ItemUseResult UseObject(uint item, bool targetIsSelected = false, uint selected = 0, Func<int, ActionHandle?>? usingItem = null, bool forceUse = false);

    /// <summary><c>ItemHolder::TargetAcquired</c>: the tool waiting for a target is used on <paramref name="target"/>.</summary>
    ItemUseResult TargetAcquired(uint target);

    /// <summary><c>IsTargetCompatibleWithTargetingObject</c>: whether the waiting tool may be used on <paramref name="target"/> (quiet).</summary>
    bool IsTargetCompatible(uint target);

    /// <summary>
    /// <c>gmToolbarUI::UseShortcut</c> for an occupied shortcut slot whose object is <paramref name="item"/> (0 for a slot with no object): with a target mode on it runs the mode on the item (none for 0) and
    /// ends it; otherwise, with <paramref name="use"/>, the item goes through <see cref="UseObject"/>. True when taken, with the handle of what was sent; false leaves the slot to its own use (no object, or
    /// one the client has no description of).
    /// </summary>
    /// <param name="item">The slot's object, or 0.</param>
    /// <param name="use">The use variant (false: the select-only key, which the hotbar handles).</param>
    /// <param name="handle">What was sent, or null.</param>
    bool TakeShortcut(uint item, bool use, out ActionHandle? handle);

    /// <summary>Whether the player wields <paramref name="item"/> (<c>RecvNotice_SmartBoxObjectFound</c>'s double click uses the selection only when it does not).</summary>
    bool IsWieldedByPlayer(uint item);
}
