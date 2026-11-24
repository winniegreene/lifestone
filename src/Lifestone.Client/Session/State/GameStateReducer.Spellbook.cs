using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The spellbook's own changes (retail gap S09): GameEvent 0x01A8 MagicRemoveSpell, and the filter word and desired components the client sends (GameAction 0x0286 and 0x0224, which ACE answers with
/// nothing). Each publishes <see cref="SpellbookChanged"/>.
/// </summary>
internal sealed partial class GameStateReducer
{
    /// <summary>
    /// GameEvent 0x01A8: the spell leaves the book, as <c>ClientMagicSystem::Handle_Magic__RemoveSpell</c> (11.6096 0x00568630) asks <c>CACQualities::RemoveSpell</c> (0x005900B0) and then sends
    /// <c>CM_Magic::SendNotice_SpellRemoved</c> (0x006A45A0) whether or not the spell was known; so the change is published either way, with <see cref="SpellbookChanged.IsNew"/> saying whether the book held it.
    /// </summary>
    public void OnMagicRemoveSpell(in InboundContext context, in GameEventHeader header, in MagicRemoveSpellEvent message)
    {
        var book = _state.Self.Spellbook;
        var known = book.Forget(message.SpellId);
        Changed();
        Publish(new SpellbookChanged(SpellbookChange.Removed, message.SpellId, book.Count, known));
    }

    /// <summary>The client sent SpellbookFilter: the read model's word changes at once (<see cref="Spellbook.SetFilters"/>), as retail's player module does. Publishes when it changed.</summary>
    internal void ApplySpellbookFilters(uint filters)
    {
        var book = _state.Self.Spellbook;
        if (book.SetFilters(filters))
        {
            Changed();
            Publish(new SpellbookChanged(SpellbookChange.Filters, 0, book.Count, true));
        }
    }

    /// <summary>The client sent SetDesiredComponentLevel: the read model's table changes at once (<see cref="Spellbook.SetDesiredComponent"/>). Publishes when it changed; the event's spell id is the weenie class.</summary>
    internal void ApplyDesiredComponentLevel(uint wcid, int amount)
    {
        var book = _state.Self.Spellbook;
        if (wcid == 0 && amount == Spellbook.ClearDesiredComponentsAmount ? book.ClearDesiredComponents() : book.SetDesiredComponent(wcid, amount))
        {
            Changed();
            Publish(new SpellbookChanged(SpellbookChange.DesiredComponents, wcid, book.Count, true));
        }
    }
}
