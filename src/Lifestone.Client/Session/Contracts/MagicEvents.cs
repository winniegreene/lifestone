using System.Collections.Immutable;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Contracts;

/// <summary>What an <see cref="EnchantmentChanged"/> did to the registry.</summary>
public enum EnchantmentChange
{
    /// <summary>New enchantments joined the registry (GameEvent 0x02C2 or 0x02C4).</summary>
    Added,

    /// <summary>Enchantments overwrote existing ones: a recast or a refresh (0x02C2 or 0x02C4).</summary>
    Replaced,

    /// <summary>Enchantments ended or were removed, with the chat line and sound of an expiry (0x02C3, 0x02C5).</summary>
    Removed,

    /// <summary>Enchantments were removed silently (0x02C7, 0x02C8).</summary>
    Dispelled,

    /// <summary>Every enchantment but the item spells, the cooldowns and the vitae was removed (0x02C6, death).</summary>
    Purged,

    /// <summary>Every harmful enchantment was removed (0x0312, death with an augmentation).</summary>
    PurgedBad,
}

/// <summary>
/// The player's enchantment registry changed (<see cref="PlayerQualities.Enchantments"/>, <see cref="PlayerQualities.ActiveEnchantments"/>): GameEvent 0x02C2 and 0x02C4 (added, replaced), 0x02C3 and
/// 0x02C5 (removed), 0x02C7 and 0x02C8 (dispelled), 0x02C6 (purged) and 0x0312 (purged bad), applied as retail's <c>ClientMagicSystem::Handle_Magic__*</c> do (11.4186 0x00567930 to 0x00568B20). The
/// vitals' maximums change with it: a panel that shows them re-reads <see cref="PlayerQualities.TryGetVitalLevels"/>. A 0x02C4 that adds some enchantments and replaces others publishes two events.
/// </summary>
/// <param name="Change">What happened.</param>
/// <param name="Spells">The spell ids and layers the change touched, in message order (for a purge, the enchantments that went).</param>
/// <param name="Count">How many enchantments the registry holds now.</param>
/// <param name="Notify">True when retail prints "&lt;spell&gt; has expired." for each spell (<c>ClientMagicSystem::NotifyOfEnchantmentRemoval</c>, 0x005686C0 / 0x00569460: 0x02C3 and 0x02C5 only, spells below 0x8000, " penalty" added for the vitae).</param>
/// <param name="VitaeChanged">True when the vitae was among the entries (retail sends its vitae notice then).</param>
public readonly record struct EnchantmentChanged(EnchantmentChange Change, ImmutableArray<LayeredSpellDesc> Spells, int Count, bool Notify, bool VitaeChanged) : IGameEvent;

/// <summary>What a <see cref="SpellbookChanged"/> did.</summary>
public enum SpellbookChange
{
    /// <summary>A whole PlayerDescription replaced the spellbook, the bars, the filters and the desired components.</summary>
    Description,

    /// <summary>A spell was learned (GameEvent 0x02C1).</summary>
    Learned,

    /// <summary>The client put a spell on a bar or took one off (it sent AddSpellFavorite or RemoveSpellFavorite; M3 4.2 p1). The next description replaces the bars.</summary>
    Favorites,

    /// <summary>A spell was removed (GameEvent 0x01A8 MagicRemoveSpell; retail gap S09, appended). <see cref="SpellbookChanged.IsNew"/> is true when the book held it; retail notifies either way.</summary>
    Removed,

    /// <summary>The client sent a new filter word (GameAction 0x0286; retail gap S09, appended). <see cref="SpellbookChanged.SpellId"/> is 0.</summary>
    Filters,

    /// <summary>The client sent a desired component amount (GameAction 0x0224; retail gap S09, appended). <see cref="SpellbookChanged.SpellId"/> carries the component's weenie class, not a spell.</summary>
    DesiredComponents,
}

/// <summary>
/// The player's spellbook changed (<see cref="SelfState.Spellbook"/>): the description set it, or GameEvent 0x02C1 MagicUpdateSpell added a spell (<c>ClientMagicSystem::Handle_Magic__UpdateSpell</c>).
/// ACE sends "You learn the X spell." as its own chat message, so nothing composes it here.
/// </summary>
/// <param name="Change">What happened.</param>
/// <param name="SpellId">The spell learned; 0 for <see cref="SpellbookChange.Description"/>.</param>
/// <param name="Count">How many spells the book holds now.</param>
/// <param name="IsNew">For <see cref="SpellbookChange.Learned"/>: false when the book already held the spell (nothing changed); always true for a description.</param>
public readonly record struct SpellbookChanged(SpellbookChange Change, uint SpellId, int Count, bool IsNew) : IGameEvent;

/// <summary>
/// M6 item 15 (the player's rules on the automation): an automation cast went out, and this is the spell bar it is cast from. The spellcasting panel (<c>gmSpellcastingUI</c>) opens the bar's tab and selects the spell, the state a
/// person's own cast leaves (a double click selects the cell and casts: <c>SpellCastSubMenu::SetSelected</c>, 11.6096 0x004C66F0, then <c>gmSpellcastingUI::Cast</c>, 0x004C6C40). Published by the Action API as the cast is sent, only
/// while the rule is on (<c>--autopilot-player-rules</c>); a person's own cast publishes nothing (the panel already shows it).
/// </summary>
/// <param name="SpellId">The spell.</param>
/// <param name="Bar">The bar it is on (0 is tab I).</param>
/// <param name="Index">Its position on the bar.</param>
public readonly record struct SpellBarCast(uint SpellId, int Bar, int Index) : IGameEvent;

/// <summary>
/// A cast left the client: the one place every cast is sent, the Magic lane's turn of <see cref="IActionApi.Cast(uint, ActionSource)"/> and its targeted overloads (GameAction 0x0048 or 0x004A), whoever asked. A cast refused
/// before the send (the stance guard, the player's rule, the mana check) publishes nothing.
/// </summary>
/// <param name="SpellId">The spell.</param>
/// <param name="Target">The target it went out with; 0 for an untargeted cast.</param>
/// <param name="Source">Who asked.</param>
public readonly record struct SpellCastSent(uint SpellId, uint Target, ActionSource Source) : IGameEvent;

/// <summary>
/// The cast in flight fizzled: ACE's WeenieError 0x028A <c>YourSpellFizzled</c> (0x0402), which <c>Player_Magic.cs</c> sends from <c>DoCastSpell_Inner</c>'s failed-cast branch before <c>FailCast</c>'s UseDone, settled the
/// cast the client sent (one cast is in flight at a time: the Magic lane), so the spell is that cast's.
/// </summary>
/// <param name="SpellId">The spell that fizzled.</param>
public readonly record struct SpellFizzled(uint SpellId) : IGameEvent;
